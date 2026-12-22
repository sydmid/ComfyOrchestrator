using System.Text.Json;
using System.Text.Json.Nodes;
using ComfyOrchestrator.Application.Abstractions.Events;
using ComfyOrchestrator.Application.Abstractions.Media;
using ComfyOrchestrator.Application.Abstractions.Persistence;
using ComfyOrchestrator.Application.Abstractions.Storage;
using ComfyOrchestrator.Application.Features.Assets;
using ComfyOrchestrator.Application.Features.Jobs;
using ComfyOrchestrator.Application.Features.SequenceAssembly;
using ComfyOrchestrator.Application.Features.Templates;
using ComfyOrchestrator.Domain.Entities;
using ComfyOrchestrator.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace ComfyOrchestrator.Application.Features.Pipelines;

public sealed class PipelineOrchestrator(
    IStudioDbContext db,
    AssetService assetService,
    JobService jobService,
    SequenceAssemblerService sequenceAssembler,
    IMediaTool mediaTool,
    IBlobStorage blobStorage,
    IStudioEventBus bus,
    TimeProvider timeProvider,
    ILogger<PipelineOrchestrator> logger)
{
    private static readonly SemaphoreSlim CpuMediaSemaphore = new(1, 1);

    public async Task<bool> ReconcileActiveRunsAsync(CancellationToken ct = default)
    {
        var activeRuns = await db.PipelineRuns
            .Include(r => r.PipelineGraph)
            .Include(r => r.NodeRuns)
            .Where(r => r.Status == PipelineRunStatus.Queued ||
                        r.Status == PipelineRunStatus.Running ||
                        r.Status == PipelineRunStatus.Paused ||
                        (r.Status == PipelineRunStatus.Failed &&
                         r.NodeRuns.Any(nr => nr.Status == PipelineNodeStatus.Failed &&
                                              nr.JobId != null &&
                                              nr.Job != null &&
                                              nr.Job.State == JobState.Completed)))
            .OrderBy(r => r.CreatedAt)
            .ToListAsync(ct);

        if (activeRuns.Count == 0)
            return false;

        var didWork = false;
        foreach (var run in activeRuns)
        {
            try
            {
                if (await AdvanceRunAsync(run, ct))
                    didWork = true;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Pipeline orchestrator error on run {RunId}", run.Id);
                run.Status = PipelineRunStatus.Failed;
                run.ErrorSummary = ex.Message;
                run.CompletedAt = timeProvider.GetUtcNow();
                await db.SaveChangesAsync(ct);
                await EmitRunChangedAsync(run, ct);
                didWork = true;
            }
        }

        return didWork;
    }

    private async Task<bool> AdvanceRunAsync(PipelineRun run, CancellationToken ct)
    {
        var doc = PipelineDagValidator.DeserializeGraph(run.GraphSnapshotJson, out var parseErr);
        if (doc is null)
        {
            run.Status = PipelineRunStatus.Failed;
            run.ErrorSummary = parseErr ?? "Invalid graph snapshot.";
            run.CompletedAt = timeProvider.GetUtcNow();
            await db.SaveChangesAsync(ct);
            await EmitRunChangedAsync(run, ct);
            return true;
        }

        var nodesById = doc.Nodes.ToDictionary(n => n.Id, StringComparer.Ordinal);
        var nodeRunsById = run.NodeRuns.ToDictionary(n => n.NodeId, StringComparer.Ordinal);
        var changed = false;

        // 1. Reconcile any in-flight GPU job nodes (including runs paused/retried externally via QueueService)
        foreach (var nr in run.NodeRuns.Where(n => n.JobId.HasValue && n.Status is PipelineNodeStatus.Queued or PipelineNodeStatus.Running or PipelineNodeStatus.Failed))
        {
            var job = await db.Jobs.AsNoTracking().FirstOrDefaultAsync(j => j.Id == nr.JobId!.Value, ct);
            if (job is null) continue;

            if (job.State == JobState.Completed)
            {
                var clip = await db.OutputClips.AsNoTracking()
                    .Where(c => c.JobId == job.Id && c.DeletedAt == null)
                    .OrderByDescending(c => c.IngestedAt)
                    .FirstOrDefaultAsync(ct);

                nr.OutputClipId = clip?.Id;
                nr.Status = PipelineNodeStatus.Succeeded;
                nr.ProgressPct = 100;
                nr.ErrorMessage = null;
                nr.CompletedAt = timeProvider.GetUtcNow();
                nr.OutputsJson = JsonSerializer.Serialize(new
                {
                    clipId = clip?.Id,
                    sha256 = clip?.Sha256,
                    mediaType = clip?.MediaType.ToString()
                });

                // If a previously failed node succeeded after an external Queue retry, unblock downstream descendants
                if (run.Status is PipelineRunStatus.Paused or PipelineRunStatus.Failed)
                {
                    foreach (var descId in PipelineService.CollectDescendantsInclusive(doc, nr.NodeId).Where(id => id != nr.NodeId))
                    {
                        if (nodeRunsById.TryGetValue(descId, out var descNr) && descNr.Status == PipelineNodeStatus.Blocked)
                            descNr.Status = PipelineNodeStatus.Pending;
                    }
                    run.Status = PipelineRunStatus.Running;
                    run.ErrorSummary = null;
                    run.CompletedAt = null;
                }

                await db.SaveChangesAsync(ct);
                await EmitNodeChangedAsync(nr, ct);
                changed = true;
            }
            else if (job.State is JobState.Failed or JobState.Cancelled && nr.Status is PipelineNodeStatus.Queued or PipelineNodeStatus.Running)
            {
                await FailNodeAndBlockDownstreamAsync(run, doc, nr, nodeRunsById,
                    job.LastError ?? $"GPU job {job.State}.", ct);
                return true;
            }
            else if (job.State is JobState.PreparingAssets or JobState.Submitted or JobState.Running or JobState.Ingesting &&
                     nr.Status == PipelineNodeStatus.Queued)
            {
                nr.Status = PipelineNodeStatus.Running;
                nr.StartedAt ??= timeProvider.GetUtcNow();
                await db.SaveChangesAsync(ct);
                await EmitNodeChangedAsync(nr, ct);
                changed = true;
            }
        }

        // If run is paused and still has no completed retry, wait
        if (run.Status == PipelineRunStatus.Paused)
            return changed;

        // 2. Determine topological order for remaining Pending nodes
        var ctx = await BuildContextAsync(doc, ct);
        var validation = PipelineDagValidator.Validate(doc, run.PipelineGraph?.Scope ?? PipelineScope.Generic, ctx);
        var hasInFlightGpu = run.NodeRuns.Any(n => n.Status is PipelineNodeStatus.Queued or PipelineNodeStatus.Running && n.JobId.HasValue);

        foreach (var nodeId in validation.TopologicalOrder)
        {
            if (!nodeRunsById.TryGetValue(nodeId, out var nr) || nr.Status != PipelineNodeStatus.Pending)
                continue;
            if (!nodesById.TryGetValue(nodeId, out var node))
                continue;

            var incomingEdges = doc.Edges.Where(e => e.TargetNodeId == nodeId).ToList();

            // Check upstream readiness
            if (incomingEdges.Any(e => nodeRunsById.TryGetValue(e.SourceNodeId, out var up) &&
                                       up.Status is PipelineNodeStatus.Failed or PipelineNodeStatus.Blocked))
            {
                nr.Status = PipelineNodeStatus.Blocked;
                nr.ErrorMessage = "Blocked by upstream failure.";
                nr.CompletedAt = timeProvider.GetUtcNow();
                await db.SaveChangesAsync(ct);
                await EmitNodeChangedAsync(nr, ct);
                changed = true;
                continue;
            }

            if (incomingEdges.Any(e => nodeRunsById.TryGetValue(e.SourceNodeId, out var up) &&
                                       up.Status is PipelineNodeStatus.Pending or PipelineNodeStatus.Queued or PipelineNodeStatus.Running))
            {
                continue; // Wait for upstream
            }

            // Enforce max 1 in-flight GPU job per run
            if (node.Type == PipelineNodeTypes.TemplateRun && !node.Bypass && hasInFlightGpu)
                continue;

            if (run.Status == PipelineRunStatus.Queued)
            {
                run.Status = PipelineRunStatus.Running;
                await db.SaveChangesAsync(ct);
                await EmitRunChangedAsync(run, ct);
            }

            var forceRun = HasForceRunFlag(nr.OutputsJson);
            var resolvedInputs = await ResolveEffectiveInputsAsync(doc, nodesById, nodeRunsById, node, incomingEdges, ct);

            // Handle Bypassed intermediate node
            if (node.Bypass)
            {
                await ExecuteBypassNodeAsync(node, nr, incomingEdges, nodesById, nodeRunsById, ct);
                changed = true;
                continue;
            }

            // Compute deterministic input hash (follows bypassed pass-through nodes via resolvedInputs)
            var tplInfo = node.TemplateId.HasValue ? ctx.TemplatesById.GetValueOrDefault(node.TemplateId.Value) : null;
            var hasRandomSeed = tplInfo is not null &&
                                PipelineHashCalculator.IsRandomSeedNode(
                                    node,
                                    tplInfo.Descriptor.Bindings.Any(b => b.Type == "seed"),
                                    resolvedInputs.HashInputs);

            nr.InputHash = PipelineHashCalculator.ComputeNodeInputHash(
                node,
                tplInfo?.WorkflowSha256 ?? node.TemplateSha256,
                resolvedInputs.HashInputs,
                hasRandomSeed);
            nr.TemplateSha256 = tplInfo?.WorkflowSha256 ?? node.TemplateSha256;

            // Check deterministic cache for expensive nodes (template.run & media.*)
            if (!forceRun && !hasRandomSeed &&
                (node.Type == PipelineNodeTypes.TemplateRun || PipelineNodeTypes.IsMediaOp(node.Type)))
            {
                var cached = await TryFindValidCacheHitAsync(nr.InputHash, nr.Id, ct);
                if (cached is not null)
                {
                    nr.Status = PipelineNodeStatus.Cached;
                    nr.OutputAssetId = cached.OutputAssetId;
                    nr.OutputClipId = cached.OutputClipId;
                    nr.OutputsJson = cached.OutputsJson;
                    nr.ProgressPct = 100;
                    nr.CompletedAt = timeProvider.GetUtcNow();
                    await db.SaveChangesAsync(ct);
                    await EmitNodeChangedAsync(nr, ct);
                    changed = true;
                    continue;
                }
            }

            try
            {
                var startedAsync = await ExecuteNodeAsync(run, doc, node, nr, resolvedInputs, tplInfo, nodeRunsById, ct);
                changed = true;
                if (startedAsync)
                {
                    hasInFlightGpu = true;
                }
            }
            catch (Exception ex)
            {
                await FailNodeAndBlockDownstreamAsync(run, doc, nr, nodeRunsById, ex.Message, ct);
                return true;
            }
        }

        // 3. Finalize run status if no Pending / Queued / Running nodes remain
        if (!run.NodeRuns.Any(n => n.Status is PipelineNodeStatus.Pending or PipelineNodeStatus.Queued or PipelineNodeStatus.Running))
        {
            var hasFailed = run.NodeRuns.Any(n => n.Status == PipelineNodeStatus.Failed);
            run.Status = hasFailed ? PipelineRunStatus.Failed : PipelineRunStatus.Completed;
            run.CompletedAt = timeProvider.GetUtcNow();
            if (hasFailed && string.IsNullOrWhiteSpace(run.ErrorSummary))
            {
                run.ErrorSummary = run.NodeRuns.First(n => n.Status == PipelineNodeStatus.Failed).ErrorMessage ?? "One or more nodes failed.";
            }
            await db.SaveChangesAsync(ct);
            await EmitRunChangedAsync(run, ct);
            changed = true;
        }

        return changed;
    }

    private sealed record ResolvedNodeInputs(
        Dictionary<string, string> HashInputs,
        Dictionary<string, List<Guid>> AssetIdsByPort,
        Dictionary<string, List<Guid>> ClipIdsByPort,
        Dictionary<string, JsonNode?> LiteralsByPort);

    private async Task<ResolvedNodeInputs> ResolveEffectiveInputsAsync(
        PipelineGraphDocument doc,
        Dictionary<string, PipelineNodeDto> nodesById,
        Dictionary<string, PipelineNodeRun> nodeRunsById,
        PipelineNodeDto targetNode,
        List<PipelineEdgeDto> incomingEdges,
        CancellationToken ct)
    {
        var hashInputs = new Dictionary<string, string>(StringComparer.Ordinal);
        var assetIdsByPort = new Dictionary<string, List<Guid>>(StringComparer.Ordinal);
        var clipIdsByPort = new Dictionary<string, List<Guid>>(StringComparer.Ordinal);
        var literalsByPort = new Dictionary<string, JsonNode?>(StringComparer.Ordinal);

        foreach (var edge in incomingEdges.OrderBy(e => e.Id, StringComparer.Ordinal))
        {
            var effectiveNodeRun = ResolveThroughBypass(edge.SourceNodeId, doc, nodesById, nodeRunsById, []);
            if (effectiveNodeRun is null) continue;

            var isLiteralPort = edge.SourcePort is "text" or "shot_code" or "value";
            if (!isLiteralPort && effectiveNodeRun.OutputAssetId is Guid aid)
            {
                AddToList(assetIdsByPort, edge.TargetPort, aid);
                var sha = await db.Assets.AsNoTracking()
                    .Where(a => a.Id == aid)
                    .Select(a => a.Sha256)
                    .FirstOrDefaultAsync(ct) ?? aid.ToString("N");
                AppendHashInput(hashInputs, edge.TargetPort, $"asset:{sha}");
            }
            else if (!isLiteralPort && effectiveNodeRun.OutputClipId is Guid cid)
            {
                AddToList(clipIdsByPort, edge.TargetPort, cid);
                var sha = await db.OutputClips.AsNoTracking()
                    .Where(c => c.Id == cid)
                    .Select(c => c.Sha256)
                    .FirstOrDefaultAsync(ct) ?? cid.ToString("N");
                AppendHashInput(hashInputs, edge.TargetPort, $"clip:{sha}");
            }
            else
            {
                var lit = ExtractLiteralFromOutputs(effectiveNodeRun.OutputsJson, edge.SourcePort);
                if (lit is not null)
                {
                    literalsByPort[edge.TargetPort] = lit;
                    AppendHashInput(hashInputs, edge.TargetPort, $"val:{PipelineHashCalculator.CanonicalizeJson(lit)}");
                }
            }
        }

        return new ResolvedNodeInputs(hashInputs, assetIdsByPort, clipIdsByPort, literalsByPort);
    }

    private static PipelineNodeRun? ResolveThroughBypass(
        string nodeId,
        PipelineGraphDocument doc,
        Dictionary<string, PipelineNodeDto> nodesById,
        Dictionary<string, PipelineNodeRun> nodeRunsById,
        HashSet<string> visited)
    {
        if (!visited.Add(nodeId)) return null;
        if (!nodeRunsById.TryGetValue(nodeId, out var nr)) return null;
        if (!nodesById.TryGetValue(nodeId, out var node)) return nr;

        if (!node.Bypass) return nr;

        var firstIn = doc.Edges.FirstOrDefault(e => e.TargetNodeId == nodeId);
        return firstIn is null ? nr : ResolveThroughBypass(firstIn.SourceNodeId, doc, nodesById, nodeRunsById, visited);
    }

    private async Task ExecuteBypassNodeAsync(
        PipelineNodeDto node,
        PipelineNodeRun nr,
        List<PipelineEdgeDto> incomingEdges,
        Dictionary<string, PipelineNodeDto> nodesById,
        Dictionary<string, PipelineNodeRun> nodeRunsById,
        CancellationToken ct)
    {
        var now = timeProvider.GetUtcNow();
        nr.StartedAt = now;

        // Pass through first media upstream if available, else first upstream
        PipelineNodeRun? chosen = null;
        foreach (var e in incomingEdges)
        {
            if (!nodeRunsById.TryGetValue(e.SourceNodeId, out var up)) continue;
            if (up.OutputAssetId.HasValue || up.OutputClipId.HasValue)
            {
                chosen = up;
                break;
            }
            chosen ??= up;
        }

        if (chosen is not null)
        {
            nr.OutputAssetId = chosen.OutputAssetId;
            nr.OutputClipId = chosen.OutputClipId;
            nr.OutputsJson = chosen.OutputsJson;
        }

        nr.Status = PipelineNodeStatus.Bypassed;
        nr.ProgressPct = 100;
        nr.CompletedAt = now;
        await db.SaveChangesAsync(ct);
        await EmitNodeChangedAsync(nr, ct);
    }

    private async Task<PipelineNodeRun?> TryFindValidCacheHitAsync(string inputHash, Guid excludeNodeRunId, CancellationToken ct)
    {
        var candidates = await db.PipelineNodeRuns.AsNoTracking()
            .Where(n => n.Id != excludeNodeRunId &&
                        n.InputHash == inputHash &&
                        n.Status == PipelineNodeStatus.Succeeded &&
                        (n.OutputAssetId != null || n.OutputClipId != null))
            .OrderByDescending(n => n.CompletedAt)
            .Take(5)
            .ToListAsync(ct);

        foreach (var cand in candidates)
        {
            if (cand.OutputClipId is Guid cid)
            {
                var clip = await db.OutputClips.AsNoTracking()
                    .FirstOrDefaultAsync(c => c.Id == cid && c.DeletedAt == null, ct);
                if (clip is not null && await blobStorage.ExistsAsync(BlobKeys.Normalize(clip.StoragePath), ct))
                    return cand;
            }
            else if (cand.OutputAssetId is Guid aid)
            {
                var asset = await db.Assets.AsNoTracking()
                    .FirstOrDefaultAsync(a => a.Id == aid && a.DeletedAt == null, ct);
                if (asset is not null && await blobStorage.ExistsAsync(BlobKeys.Normalize(asset.StoragePath), ct))
                    return cand;
            }
        }

        return null;
    }

    /// <returns>True if an async GPU job was submitted and execution should wait for completion.</returns>
    private async Task<bool> ExecuteNodeAsync(
        PipelineRun run,
        PipelineGraphDocument doc,
        PipelineNodeDto node,
        PipelineNodeRun nr,
        ResolvedNodeInputs inputs,
        PipelineNodeTemplateInfo? tplInfo,
        Dictionary<string, PipelineNodeRun> nodeRunsById,
        CancellationToken ct)
    {
        var now = timeProvider.GetUtcNow();
        nr.StartedAt = now;
        nr.Status = PipelineNodeStatus.Running;

        switch (node.Type)
        {
            case PipelineNodeTypes.SourceAsset:
            {
                if (!PipelineDagValidator.TryGetGuidParam(node.Params, "assetId", out var assetId))
                    throw new InvalidOperationException($"SourceAsset node '{node.Id}' is missing assetId.");
                var asset = await db.Assets.AsNoTracking()
                    .FirstOrDefaultAsync(a => a.Id == assetId && a.DeletedAt == null, ct)
                    ?? throw new InvalidOperationException($"Asset '{assetId}' not found.");
                nr.OutputAssetId = asset.Id;
                nr.OutputsJson = JsonSerializer.Serialize(new { assetId = asset.Id, sha256 = asset.Sha256, mediaType = asset.MediaType.ToString() });
                break;
            }

            case PipelineNodeTypes.SourceClip:
            {
                if (!PipelineDagValidator.TryGetGuidParam(node.Params, "clipId", out var clipId))
                    throw new InvalidOperationException($"SourceClip node '{node.Id}' is missing clipId.");
                var clip = await db.OutputClips.AsNoTracking()
                    .FirstOrDefaultAsync(c => c.Id == clipId && c.DeletedAt == null, ct)
                    ?? throw new InvalidOperationException($"Clip '{clipId}' not found.");
                nr.OutputClipId = clip.Id;
                nr.OutputsJson = JsonSerializer.Serialize(new { clipId = clip.Id, sha256 = clip.Sha256, mediaType = clip.MediaType.ToString() });
                break;
            }

            case PipelineNodeTypes.SourcePrompt:
            {
                PipelineDagValidator.TryGetStringParam(node.Params, "text", out var text);
                nr.OutputsJson = JsonSerializer.Serialize(new { text });
                break;
            }

            case PipelineNodeTypes.SourceParam:
            {
                var val = node.Params.GetValueOrDefault("value");
                var obj = new JsonObject { ["value"] = val?.DeepClone() };
                nr.OutputsJson = obj.ToJsonString();
                break;
            }

            case PipelineNodeTypes.ContextLookbook:
            {
                if (!PipelineDagValidator.TryGetGuidParam(node.Params, "lookbookSubjectId", out var subjId))
                    throw new InvalidOperationException($"Lookbook node '{node.Id}' is missing lookbookSubjectId.");
                var subj = await db.LookbookSubjects.AsNoTracking()
                    .FirstOrDefaultAsync(l => l.Id == subjId, ct)
                    ?? throw new InvalidOperationException($"LookbookSubject '{subjId}' not found.");
                nr.OutputAssetId = subj.PrimaryReferenceAssetId;
                nr.OutputsJson = JsonSerializer.Serialize(new
                {
                    text = subj.PromptAnchorText,
                    image = subj.PrimaryReferenceAssetId,
                    lookbookSubjectId = subj.Id,
                    sceneBoardId = subj.SceneBoardId
                });
                break;
            }

            case PipelineNodeTypes.ContextSceneBoard:
            {
                var sbId = PipelineDagValidator.TryGetGuidParam(node.Params, "sceneBoardId", out var pId)
                    ? pId
                    : run.PipelineGraph?.SceneBoardId;
                if (!sbId.HasValue)
                    throw new InvalidOperationException($"SceneBoard node '{node.Id}' has no sceneBoardId.");
                var sb = await db.SceneBoards.AsNoTracking().FirstOrDefaultAsync(s => s.Id == sbId.Value, ct)
                    ?? throw new InvalidOperationException($"SceneBoard '{sbId}' not found.");
                PipelineDagValidator.TryGetStringParam(node.Params, "shotCode", out var shotCode);
                var promptText = PipelineDagValidator.TryGetStringParam(node.Params, "prompt", out var pText) && !string.IsNullOrWhiteSpace(pText)
                    ? pText
                    : (sb.Synopsis ?? sb.Title);
                nr.OutputsJson = JsonSerializer.Serialize(new { text = promptText, shot_code = shotCode, sceneBoardId = sb.Id });
                break;
            }

            case PipelineNodeTypes.ContextMaterialKit:
            {
                var kitId = PipelineDagValidator.TryGetGuidParam(node.Params, "materialKitId", out var pId)
                    ? pId
                    : run.PipelineGraph?.MaterialKitId;
                if (!kitId.HasValue)
                    throw new InvalidOperationException($"MaterialKit node '{node.Id}' has no materialKitId.");
                var kit = await db.MaterialKits.AsNoTracking().FirstOrDefaultAsync(k => k.Id == kitId.Value, ct)
                    ?? throw new InvalidOperationException($"MaterialKit '{kitId}' not found.");
                var refAsset = await db.Assets.AsNoTracking()
                    .Where(a => a.MaterialKitId == kit.Id && a.DeletedAt == null && a.MediaType == MediaType.Image)
                    .OrderBy(a => a.CreatedAt)
                    .FirstOrDefaultAsync(ct);
                nr.OutputAssetId = refAsset?.Id;
                nr.OutputsJson = JsonSerializer.Serialize(new
                {
                    text = !string.IsNullOrWhiteSpace(kit.HookClaimFa) ? kit.HookClaimFa : kit.NameEn,
                    image = refAsset?.Id,
                    materialKitId = kit.Id
                });
                break;
            }

            case PipelineNodeTypes.MediaFrameCapture:
            {
                await CpuMediaSemaphore.WaitAsync(ct);
                try
                {
                    var atMs = ResolveIntInput(node, inputs, "at_ms", 0);
                    AssetDto? captured;
                    if (inputs.AssetIdsByPort.TryGetValue("video", out var vAssets) && vAssets.Count > 0)
                    {
                        var res = await assetService.CaptureFrameFromAssetAsync(vAssets[0], new CaptureAssetFrameRequest(atMs), ct);
                        if (!res.IsSuccess) throw new InvalidOperationException(res.Error?.Message ?? "Frame capture failed.");
                        captured = res.Value;
                    }
                    else if (inputs.ClipIdsByPort.TryGetValue("video", out var vClips) && vClips.Count > 0)
                    {
                        var res = await assetService.CreateFromClipAsync(new ExtractFrameRequest(vClips[0], atMs), ct);
                        if (!res.IsSuccess) throw new InvalidOperationException(res.Error?.Message ?? "Frame extraction failed.");
                        captured = res.Value;
                    }
                    else
                    {
                        throw new InvalidOperationException($"FrameCapture node '{node.Id}' has no video input.");
                    }

                    nr.OutputAssetId = captured.Id;
                    nr.OutputsJson = JsonSerializer.Serialize(new { assetId = captured.Id, sha256 = captured.Sha256, mediaType = "Image" });
                }
                finally
                {
                    CpuMediaSemaphore.Release();
                }
                break;
            }

            case PipelineNodeTypes.MediaTrim:
            {
                await CpuMediaSemaphore.WaitAsync(ct);
                try
                {
                    var startMs = ResolveIntInput(node, inputs, "start_ms", 0);
                    var endMs = ResolveIntInput(node, inputs, "end_ms", 3000);
                    var (srcKey, derivedAssetId, derivedClipId) = await ResolveMediaStorageKeyAsync(inputs, "video", ct);

                    var tmpOut = blobStorage.CreateTempFilePath(".mp4");
                    try
                    {
                        await using var lease = await blobStorage.MaterializeToTempFileAsync(srcKey, ct);
                        await mediaTool.TrimVideoAsync(lease.FilePath, startMs, endMs, tmpOut, stripAudio: false, ct);
                        await using var fs = File.OpenRead(tmpOut);
                        var trimmed = await assetService.SaveStreamAsync(
                            fs,
                            $"trim_{node.Id}_{startMs}_{endMs}ms.mp4",
                            "video/mp4",
                            run.ProjectId,
                            derivedClipId.HasValue ? AssetOrigin.ExtractedFromClip : AssetOrigin.ExtractedFromAsset,
                            derivedClipId,
                            startMs,
                            ct,
                            derivedAssetId);
                        nr.OutputAssetId = trimmed.Id;
                        nr.OutputsJson = JsonSerializer.Serialize(new { assetId = trimmed.Id, sha256 = trimmed.Sha256, mediaType = "Video" });
                    }
                    finally
                    {
                        TryDelete(tmpOut);
                    }
                }
                finally
                {
                    CpuMediaSemaphore.Release();
                }
                break;
            }

            case PipelineNodeTypes.MediaAssemble:
            {
                await CpuMediaSemaphore.WaitAsync(ct);
                try
                {
                    var slots = new List<SequenceSlotInput>();
                    var tempLeases = new List<IAsyncDisposable>();
                    try
                    {
                        var order = 0;
                        if (inputs.AssetIdsByPort.TryGetValue("clips", out var assetIds))
                        {
                            foreach (var aid in assetIds)
                            {
                                var a = await db.Assets.AsNoTracking().FirstAsync(x => x.Id == aid, ct);
                                var lease = await blobStorage.MaterializeToTempFileAsync(BlobKeys.Normalize(a.StoragePath), ct);
                                tempLeases.Add(lease);
                                var durSec = (a.DurationMs ?? 2000) / 1000.0;
                                slots.Add(new SequenceSlotInput(order++, lease.FilePath, a.MediaType, durSec, 0, Math.Max(0.2, durSec), 2.0, $"asset-{order}"));
                            }
                        }
                        if (inputs.ClipIdsByPort.TryGetValue("clips", out var clipIds))
                        {
                            foreach (var cid in clipIds)
                            {
                                var c = await db.OutputClips.AsNoTracking().FirstAsync(x => x.Id == cid, ct);
                                var lease = await blobStorage.MaterializeToTempFileAsync(BlobKeys.Normalize(c.StoragePath), ct);
                                tempLeases.Add(lease);
                                var durSec = c.DurationMs > 0 ? c.DurationMs / 1000.0 : 2.0;
                                slots.Add(new SequenceSlotInput(order++, lease.FilePath, c.MediaType, durSec, 0, Math.Max(0.2, durSec), 2.0, $"clip-{order}", c.Seed, c.TemplateKey));
                            }
                        }

                        if (slots.Count == 0)
                            throw new InvalidOperationException($"Assemble node '{node.Id}' received zero input clips.");

                        var profile = SequenceOutputProfile.Resolve("16:9", 24.0);
                        var res = await sequenceAssembler.AssembleAsync(
                            new SequenceAssemblyRequest(
                                OutputRelDir: BlobKeys.Combine("pipelines", run.Id.ToString("N")),
                                OutputFileName: $"{node.Id}_assembled.mp4",
                                OutputProfile: profile,
                                ScaleMode: SequenceScaleMode.FitLetterbox,
                                BurnInSlate: false,
                                StripAudio: true),
                            slots,
                            ct);

                        await using var outLease = await blobStorage.MaterializeToTempFileAsync(res.RelMp4Path, ct);
                        await using var fs = File.OpenRead(outLease.FilePath);
                        var saved = await assetService.SaveStreamAsync(
                            fs,
                            $"pipeline_{node.Id}_assembled.mp4",
                            "video/mp4",
                            run.ProjectId,
                            AssetOrigin.Generated,
                            ct: ct);

                        nr.OutputAssetId = saved.Id;
                        nr.OutputsJson = JsonSerializer.Serialize(new { assetId = saved.Id, sha256 = saved.Sha256, mediaType = "Video" });
                    }
                    finally
                    {
                        foreach (var l in tempLeases) await l.DisposeAsync();
                    }
                }
                finally
                {
                    CpuMediaSemaphore.Release();
                }
                break;
            }

            case PipelineNodeTypes.TemplateRun:
            {
                if (!node.TemplateId.HasValue || tplInfo is null)
                    throw new InvalidOperationException($"Template node '{node.Id}' is missing template metadata.");

                // Resolve bound params strictly to declared descriptor bindings (never pass domain metadata into TemplateBinder)
                var declaredBindings = new HashSet<string>(
                    tplInfo.Descriptor.Bindings.Select(b => b.Name),
                    StringComparer.Ordinal);
                var jobParams = new Dictionary<string, JsonNode?>(StringComparer.Ordinal);
                foreach (var (k, v) in node.Params)
                {
                    if (declaredBindings.Contains(k))
                        jobParams[k] = v?.DeepClone();
                }
                foreach (var (k, v) in inputs.LiteralsByPort)
                {
                    if (declaredBindings.Contains(k))
                        jobParams[k] = v?.DeepClone();
                }

                // Resolve media assets (auto-promote upstream OutputClips to Assets!)
                var jobAssets = new Dictionary<string, List<Guid>>();
                foreach (var (port, aids) in inputs.AssetIdsByPort)
                    AddAll(jobAssets, port, aids);

                foreach (var (port, cids) in inputs.ClipIdsByPort)
                {
                    foreach (var cid in cids)
                    {
                        var promoted = await AutoPromoteClipToAssetAsync(cid, run.ProjectId, ct);
                        AddToList(jobAssets, port, promoted.Id);
                    }
                }

                // Mark mid-graph template runs as intermediate (Archived + tag pipeline-intermediate)
                var isIntermediate = IsIntermediateTemplateNode(doc, node.Id);
                var labelPrefix = isIntermediate
                    ? PipelineConstants.IntermediateJobLabelPrefix
                    : PipelineConstants.FinalJobLabelPrefix;

                // Resolve domain metadata from node params, upstream context.* nodes, or graph defaults
                var shotCode = PipelineDagValidator.TryGetStringParam(node.Params, "shotCode", out var sc) && !string.IsNullOrWhiteSpace(sc)
                    ? sc
                    : (inputs.LiteralsByPort.TryGetValue("shot_code", out var scLit) && scLit is JsonValue scJv && scJv.TryGetValue<string>(out var scStr) && !string.IsNullOrWhiteSpace(scStr)
                        ? scStr
                        : FindUpstreamContextString(doc, nodeRunsById, "shot_code"));

                Guid? lookbookId = PipelineDagValidator.TryGetGuidParam(node.Params, "lookbookSubjectId", out var lb)
                    ? lb
                    : FindUpstreamContextGuid(doc, nodesById: null, nodeRunsById, PipelineNodeTypes.ContextLookbook, "lookbookSubjectId");
                Guid? sceneBoardId = PipelineDagValidator.TryGetGuidParam(node.Params, "sceneBoardId", out var sbParam)
                    ? sbParam
                    : run.PipelineGraph?.SceneBoardId
                      ?? FindUpstreamContextGuid(doc, nodesById: null, nodeRunsById, PipelineNodeTypes.ContextSceneBoard, "sceneBoardId");
                Guid? materialKitId = PipelineDagValidator.TryGetGuidParam(node.Params, "materialKitId", out var mkParam)
                    ? mkParam
                    : run.PipelineGraph?.MaterialKitId
                      ?? FindUpstreamContextGuid(doc, nodesById: null, nodeRunsById, PipelineNodeTypes.ContextMaterialKit, "materialKitId");
                var shotArchetype = PipelineDagValidator.TryGetStringParam(node.Params, "shotArchetype", out var archParam) && !string.IsNullOrWhiteSpace(archParam)
                    ? archParam
                    : null;

                var createRes = await jobService.CreateAsync(new CreateJobRequest(
                    TemplateId: node.TemplateId.Value,
                    Params: jobParams,
                    Assets: jobAssets.Count > 0 ? jobAssets : null,
                    ProjectId: run.ProjectId,
                    Label: $"{labelPrefix}{node.Label}",
                    MaterialKitId: materialKitId,
                    ShotArchetype: shotArchetype,
                    SceneBoardId: sceneBoardId,
                    LookbookSubjectId: lookbookId,
                    ShotCode: shotCode), ct);

                if (!createRes.IsSuccess)
                    throw new InvalidOperationException($"Failed to enqueue template job: {createRes.Error?.Message ?? "Unknown error"}");

                // Attach BatchId so /queue can filter this pipeline run
                if (run.BatchId.HasValue)
                {
                    await db.Jobs.Where(j => j.Id == createRes.Value.Id)
                        .ExecuteUpdateAsync(s => s.SetProperty(j => j.BatchId, run.BatchId.Value), ct);
                }

                nr.JobId = createRes.Value.Id;
                nr.Status = PipelineNodeStatus.Queued;
                await db.SaveChangesAsync(ct);
                await EmitNodeChangedAsync(nr, ct);
                return true; // Waiting asynchronously on GpuWorker
            }

            case PipelineNodeTypes.SinkSaveAsset:
            {
                if (inputs.AssetIdsByPort.TryGetValue("media", out var aids) && aids.Count > 0)
                {
                    nr.OutputAssetId = aids[0];
                }
                else if (inputs.ClipIdsByPort.TryGetValue("media", out var cids) && cids.Count > 0)
                {
                    var promoted = await AutoPromoteClipToAssetAsync(cids[0], run.ProjectId, ct);
                    nr.OutputAssetId = promoted.Id;
                    nr.OutputClipId = cids[0];
                }
                else
                {
                    throw new InvalidOperationException($"SinkSaveAsset node '{node.Id}' has no media input.");
                }
                nr.OutputsJson = JsonSerializer.Serialize(new { assetId = nr.OutputAssetId, clipId = nr.OutputClipId });
                break;
            }

            case PipelineNodeTypes.SinkSceneTake:
            {
                var sbId = PipelineDagValidator.TryGetGuidParam(node.Params, "sceneBoardId", out var pSb)
                    ? pSb
                    : run.PipelineGraph?.SceneBoardId;
                PipelineDagValidator.TryGetStringParam(node.Params, "shotCode", out var shotCode);
                Guid? lookbookId = PipelineDagValidator.TryGetGuidParam(node.Params, "lookbookSubjectId", out var lb) ? lb : null;

                if (inputs.ClipIdsByPort.TryGetValue("media", out var cids) && cids.Count > 0)
                {
                    var clip = await db.OutputClips.FirstAsync(c => c.Id == cids[0], ct);
                    clip.SceneBoardId = sbId ?? clip.SceneBoardId;
                    if (!string.IsNullOrWhiteSpace(shotCode)) clip.ShotCode = shotCode.Trim();
                    clip.LookbookSubjectId = lookbookId ?? clip.LookbookSubjectId;
                    if (clip.Status == ClipStatus.Archived)
                    {
                        clip.Status = ClipStatus.Inbox;
                        clip.StatusChangedAt = now;
                    }
                    nr.OutputClipId = clip.Id;
                }
                else if (inputs.AssetIdsByPort.TryGetValue("media", out var aids) && aids.Count > 0)
                {
                    var asset = await db.Assets.FirstAsync(a => a.Id == aids[0], ct);
                    asset.SceneBoardId = sbId ?? asset.SceneBoardId;
                    if (!string.IsNullOrWhiteSpace(shotCode)) asset.ShotCode = shotCode.Trim();
                    asset.LookbookSubjectId = lookbookId ?? asset.LookbookSubjectId;
                    nr.OutputAssetId = asset.Id;
                }
                else
                {
                    throw new InvalidOperationException($"SinkSceneTake node '{node.Id}' has no media input.");
                }
                nr.OutputsJson = JsonSerializer.Serialize(new { sceneBoardId = sbId, shotCode, clipId = nr.OutputClipId, assetId = nr.OutputAssetId });
                break;
            }

            case PipelineNodeTypes.SinkSequenceClip:
            {
                var seqId = PipelineDagValidator.TryGetGuidParam(node.Params, "filmSequenceId", out var pSeq)
                    ? pSeq
                    : run.PipelineGraph?.FilmSequenceId;
                if (!seqId.HasValue)
                    throw new InvalidOperationException($"SinkSequenceClip node '{node.Id}' has no filmSequenceId.");
                if (!inputs.ClipIdsByPort.TryGetValue("media", out var cids) || cids.Count == 0)
                    throw new InvalidOperationException($"SinkSequenceClip node '{node.Id}' requires a clip input.");

                var clip = await db.OutputClips.FirstAsync(c => c.Id == cids[0], ct);
                if (clip.Status == ClipStatus.Archived)
                {
                    clip.Status = ClipStatus.Inbox;
                    clip.StatusChangedAt = now;
                }
                var seqExists = await db.FilmSequences.AnyAsync(s => s.Id == seqId.Value, ct);
                if (!seqExists)
                    throw new InvalidOperationException($"FilmSequence '{seqId.Value}' not found.");
                var maxIdx = await db.FilmSequenceShots.Where(s => s.FilmSequenceId == seqId.Value).MaxAsync(s => (int?)s.OrderIndex, ct) ?? -1;
                var durSec = clip.DurationMs > 0 ? clip.DurationMs / 1000.0 : 2.0;

                db.FilmSequenceShots.Add(new FilmSequenceShot
                {
                    Id = Guid.CreateVersion7(),
                    FilmSequenceId = seqId.Value,
                    OrderIndex = maxIdx + 1,
                    OutputClipId = clip.Id,
                    ShotCode = clip.ShotCode,
                    TrimStartSec = 0,
                    TrimEndSec = durSec,
                    HoldDurationSec = 2.0,
                    CreatedAt = now
                });
                nr.OutputClipId = clip.Id;
                nr.OutputsJson = JsonSerializer.Serialize(new { filmSequenceId = seqId.Value, clipId = clip.Id });
                break;
            }

            case PipelineNodeTypes.SinkReelSlot:
            {
                var reelId = PipelineDagValidator.TryGetGuidParam(node.Params, "reelDraftId", out var pReel)
                    ? pReel
                    : run.PipelineGraph?.ReelDraftId;
                if (!reelId.HasValue)
                    throw new InvalidOperationException($"SinkReelSlot node '{node.Id}' has no reelDraftId.");
                if (!inputs.ClipIdsByPort.TryGetValue("media", out var cids) || cids.Count == 0)
                    throw new InvalidOperationException($"SinkReelSlot node '{node.Id}' requires a clip input.");

                var clip = await db.OutputClips.FirstAsync(c => c.Id == cids[0], ct);
                if (clip.Status == ClipStatus.Archived)
                {
                    clip.Status = ClipStatus.Inbox;
                    clip.StatusChangedAt = now;
                }
                var reelExists = await db.ReelDrafts.AnyAsync(r => r.Id == reelId.Value, ct);
                if (!reelExists)
                    throw new InvalidOperationException($"ReelDraft '{reelId.Value}' not found.");
                var maxIdx = await db.ReelSlots.Where(s => s.ReelDraftId == reelId.Value).MaxAsync(s => (int?)s.OrderIndex, ct) ?? -1;
                var durSec = clip.DurationMs > 0 ? clip.DurationMs / 1000.0 : 3.0;
                PipelineDagValidator.TryGetStringParam(node.Params, "shotArchetype", out var arch);

                db.ReelSlots.Add(new ReelSlot
                {
                    Id = Guid.CreateVersion7(),
                    ReelDraftId = reelId.Value,
                    OrderIndex = maxIdx + 1,
                    OutputClipId = clip.Id,
                    ShotArchetype = string.IsNullOrWhiteSpace(arch) ? (clip.ShotArchetype ?? "HookMacro") : arch,
                    TrimStartSec = 0,
                    TrimEndSec = durSec
                });
                nr.OutputClipId = clip.Id;
                nr.OutputsJson = JsonSerializer.Serialize(new { reelDraftId = reelId.Value, clipId = clip.Id });
                break;
            }

            default:
                throw new InvalidOperationException($"Unsupported node type '{node.Type}'.");
        }

        nr.Status = PipelineNodeStatus.Succeeded;
        nr.ProgressPct = 100;
        nr.CompletedAt = timeProvider.GetUtcNow();
        await db.SaveChangesAsync(ct);
        await EmitNodeChangedAsync(nr, ct);
        return false;
    }

    private async Task<Asset> AutoPromoteClipToAssetAsync(Guid clipId, Guid projectId, CancellationToken ct)
    {
        var clip = await db.OutputClips.AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == clipId && c.DeletedAt == null, ct)
            ?? throw new InvalidOperationException($"Upstream clip '{clipId}' not found.");

        var ext = Path.GetExtension(clip.StoragePath);
        if (string.IsNullOrWhiteSpace(ext))
            ext = clip.MediaType == MediaType.Image ? ".png" : clip.MediaType == MediaType.Audio ? ".wav" : ".mp4";

        await using var lease = await blobStorage.MaterializeToTempFileAsync(BlobKeys.Normalize(clip.StoragePath), ct);
        await using var fs = File.OpenRead(lease.FilePath);
        var asset = await assetService.SaveStreamAsync(
            fs,
            $"clip_{clip.Id:N}{ext}",
            clip.MimeType,
            projectId,
            AssetOrigin.Generated,
            derivedFromClipId: clip.Id,
            derivedAtMs: null,
            ct: ct);

        // Propagate domain metadata if absent on the deduplicated asset
        if ((clip.SceneBoardId.HasValue && !asset.SceneBoardId.HasValue) ||
            (clip.LookbookSubjectId.HasValue && !asset.LookbookSubjectId.HasValue) ||
            (clip.MaterialKitId.HasValue && !asset.MaterialKitId.HasValue) ||
            (!string.IsNullOrWhiteSpace(clip.ShotCode) && string.IsNullOrWhiteSpace(asset.ShotCode)))
        {
            asset.SceneBoardId ??= clip.SceneBoardId;
            asset.LookbookSubjectId ??= clip.LookbookSubjectId;
            asset.MaterialKitId ??= clip.MaterialKitId;
            if (string.IsNullOrWhiteSpace(asset.ShotCode)) asset.ShotCode = clip.ShotCode;
        }

        // Ensure 'pipeline-auto' tag exists
        var tag = await db.Tags.FirstOrDefaultAsync(t => t.Name == PipelineConstants.AutoPromotedAssetTag, ct);
        if (tag is null)
        {
            tag = new Tag { Id = Guid.CreateVersion7(), Name = PipelineConstants.AutoPromotedAssetTag };
            db.Tags.Add(tag);
            await db.SaveChangesAsync(ct);
        }
        if (!await db.AssetTags.AnyAsync(at => at.AssetId == asset.Id && at.TagId == tag.Id, ct))
        {
            db.AssetTags.Add(new AssetTag { AssetId = asset.Id, TagId = tag.Id });
            await db.SaveChangesAsync(ct);
        }

        return asset;
    }

    private static bool IsIntermediateTemplateNode(PipelineGraphDocument doc, string nodeId)
    {
        var nodesById = doc.Nodes.ToDictionary(n => n.Id, StringComparer.Ordinal);
        var outgoing = doc.Edges.Where(e => e.SourceNodeId == nodeId).ToList();
        if (outgoing.Count == 0) return false;

        // If any downstream edge feeds another template.run or media.* node, mark as intermediate
        return outgoing.Any(e =>
            nodesById.TryGetValue(e.TargetNodeId, out var tgt) &&
            (tgt.Type == PipelineNodeTypes.TemplateRun || PipelineNodeTypes.IsMediaOp(tgt.Type)));
    }

    private async Task FailNodeAndBlockDownstreamAsync(
        PipelineRun run,
        PipelineGraphDocument doc,
        PipelineNodeRun failedNode,
        Dictionary<string, PipelineNodeRun> nodeRunsById,
        string errorMessage,
        CancellationToken ct)
    {
        var now = timeProvider.GetUtcNow();
        failedNode.Status = PipelineNodeStatus.Failed;
        failedNode.ErrorMessage = errorMessage;
        failedNode.CompletedAt = now;

        foreach (var descId in PipelineService.CollectDescendantsInclusive(doc, failedNode.NodeId).Where(id => id != failedNode.NodeId))
        {
            if (nodeRunsById.TryGetValue(descId, out var descNr) &&
                descNr.Status is PipelineNodeStatus.Pending or PipelineNodeStatus.Queued)
            {
                descNr.Status = PipelineNodeStatus.Blocked;
                descNr.ErrorMessage = $"Blocked by failed upstream node '{failedNode.NodeId}'.";
                descNr.CompletedAt = now;
                await EmitNodeChangedAsync(descNr, ct);
            }
        }

        var pausedSetting = await db.Settings.FindAsync(["queue.paused"], ct);
        var isQueuePaused = string.Equals(pausedSetting?.Value, "true", StringComparison.OrdinalIgnoreCase);

        run.Status = isQueuePaused ? PipelineRunStatus.Paused : PipelineRunStatus.Failed;
        run.ErrorSummary = $"Node '{failedNode.NodeId}' failed: {errorMessage}";
        run.CompletedAt = isQueuePaused ? null : now;
        await db.SaveChangesAsync(ct);

        await EmitNodeChangedAsync(failedNode, ct);
        await EmitRunChangedAsync(run, ct);
    }

    private async Task<(string StorageKey, Guid? AssetId, Guid? ClipId)> ResolveMediaStorageKeyAsync(
        ResolvedNodeInputs inputs,
        string port,
        CancellationToken ct)
    {
        if (inputs.AssetIdsByPort.TryGetValue(port, out var aids) && aids.Count > 0)
        {
            var a = await db.Assets.AsNoTracking().FirstAsync(x => x.Id == aids[0], ct);
            return (BlobKeys.Normalize(a.StoragePath), a.Id, null);
        }
        if (inputs.ClipIdsByPort.TryGetValue(port, out var cids) && cids.Count > 0)
        {
            var c = await db.OutputClips.AsNoTracking().FirstAsync(x => x.Id == cids[0], ct);
            return (BlobKeys.Normalize(c.StoragePath), null, c.Id);
        }
        throw new InvalidOperationException($"No media input resolved for port '{port}'.");
    }

    private async Task<PipelineValidationContext> BuildContextAsync(PipelineGraphDocument doc, CancellationToken ct)
    {
        var templateIds = doc.Nodes.Where(n => n.TemplateId.HasValue).Select(n => n.TemplateId!.Value).Distinct().ToList();
        var templatesById = new Dictionary<Guid, PipelineNodeTemplateInfo>();
        if (templateIds.Count > 0)
        {
            var loaded = await db.WorkflowTemplates.AsNoTracking().Where(t => templateIds.Contains(t.Id)).ToListAsync(ct);
            foreach (var t in loaded)
            {
                var desc = JsonSerializer.Deserialize<WorkflowTemplateDescriptor>(t.DescriptorJson, TemplateJsonOptions.Default)
                    ?? new WorkflowTemplateDescriptor();
                templatesById[t.Id] = new PipelineNodeTemplateInfo(t.Id, t.Key, t.Version, t.IsActive, t.WorkflowSha256, desc);
            }
        }
        return new PipelineValidationContext(
            templatesById,
            new Dictionary<Guid, MediaType>(),
            new Dictionary<Guid, MediaType>());
    }

    private static int ResolveIntInput(PipelineNodeDto node, ResolvedNodeInputs inputs, string port, int defaultValue)
    {
        if (inputs.LiteralsByPort.TryGetValue(port, out var lit) && lit is JsonValue jv)
        {
            if (jv.TryGetValue<int>(out var i)) return i;
            if (jv.TryGetValue<long>(out var l)) return (int)l;
            if (jv.TryGetValue<double>(out var d)) return (int)Math.Round(d);
            if (jv.TryGetValue<string>(out var s) && int.TryParse(s, out var ps)) return ps;
        }
        return PipelineDagValidator.TryGetIntParam(node.Params, port, out var paramVal) ? paramVal : defaultValue;
    }

    private static bool HasForceRunFlag(string outputsJson)
    {
        if (string.IsNullOrWhiteSpace(outputsJson) || outputsJson == "{}") return false;
        try
        {
            var obj = JsonNode.Parse(outputsJson) as JsonObject;
            return obj?["forceRun"]?.GetValue<bool>() == true;
        }
        catch { return false; }
    }

    private static JsonNode? ExtractLiteralFromOutputs(string outputsJson, string sourcePort)
    {
        if (string.IsNullOrWhiteSpace(outputsJson) || outputsJson == "{}") return null;
        try
        {
            var obj = JsonNode.Parse(outputsJson) as JsonObject;
            if (obj is null) return null;
            if (obj.TryGetPropertyValue(sourcePort, out var exact)) return exact?.DeepClone();
            if (obj.TryGetPropertyValue("text", out var txt)) return txt?.DeepClone();
            if (obj.TryGetPropertyValue("value", out var val)) return val?.DeepClone();
            return null;
        }
        catch { return null; }
    }

    private static void AddToList(Dictionary<string, List<Guid>> map, string key, Guid id)
    {
        if (!map.TryGetValue(key, out var list))
            map[key] = list = [];
        list.Add(id);
    }

    private static void AddAll(Dictionary<string, List<Guid>> map, string key, List<Guid> ids)
    {
        foreach (var id in ids) AddToList(map, key, id);
    }

    private static void AppendHashInput(Dictionary<string, string> map, string port, string token)
    {
        map[port] = map.TryGetValue(port, out var existing) ? $"{existing},{token}" : token;
    }

    private Task EmitRunChangedAsync(PipelineRun run, CancellationToken ct) =>
        bus.PublishPipelineRunChangedAsync(new PipelineRunChangedEvent(
            bus.NextSeq(), run.Id, run.PipelineGraphId, run.Status.ToString(), run.ErrorSummary), ct);

    private Task EmitNodeChangedAsync(PipelineNodeRun nr, CancellationToken ct)
    {
        var previewUrl = nr.OutputClipId.HasValue
            ? $"/api/clips/{nr.OutputClipId.Value}/poster"
            : nr.OutputAssetId.HasValue
                ? $"/api/assets/{nr.OutputAssetId.Value}/thumb"
                : null;
        return bus.PublishPipelineNodeChangedAsync(new PipelineNodeChangedEvent(
            bus.NextSeq(),
            nr.PipelineRunId,
            nr.NodeId,
            nr.Status.ToString(),
            nr.ProgressPct,
            nr.JobId,
            nr.OutputAssetId,
            nr.OutputClipId,
            previewUrl,
            nr.ErrorMessage), ct);
    }

    private static string? FindUpstreamContextString(
        PipelineGraphDocument doc,
        Dictionary<string, PipelineNodeRun> nodeRunsById,
        string propName)
    {
        foreach (var nr in nodeRunsById.Values.Where(n => PipelineNodeTypes.IsContext(n.NodeType)))
        {
            var node = ExtractLiteralFromOutputs(nr.OutputsJson, propName);
            if (node is JsonValue jv && jv.TryGetValue<string>(out var s) && !string.IsNullOrWhiteSpace(s))
                return s;
        }
        return null;
    }

    private static Guid? FindUpstreamContextGuid(
        PipelineGraphDocument doc,
        Dictionary<string, PipelineNodeDto>? nodesById,
        Dictionary<string, PipelineNodeRun> nodeRunsById,
        string contextType,
        string propName)
    {
        foreach (var nr in nodeRunsById.Values.Where(n => n.NodeType == contextType))
        {
            var node = ExtractLiteralFromOutputs(nr.OutputsJson, propName);
            if (node is JsonValue jv && jv.TryGetValue<string>(out var s) && Guid.TryParse(s, out var g))
                return g;
        }
        return null;
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { /* ignore */ }
    }
}
