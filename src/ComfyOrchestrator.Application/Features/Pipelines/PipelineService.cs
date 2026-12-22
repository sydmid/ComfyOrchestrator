using System.Text.Json;
using System.Text.Json.Nodes;
using ComfyOrchestrator.Application.Abstractions.Events;
using ComfyOrchestrator.Application.Abstractions.Persistence;
using ComfyOrchestrator.Application.Abstractions.Queue;
using ComfyOrchestrator.Application.Common;
using ComfyOrchestrator.Application.Features.Jobs;
using ComfyOrchestrator.Application.Features.Queue;
using ComfyOrchestrator.Application.Features.Templates;
using ComfyOrchestrator.Domain.Entities;
using ComfyOrchestrator.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace ComfyOrchestrator.Application.Features.Pipelines;

public sealed class PipelineService(
    IStudioDbContext db,
    IPipelineWakeupSignal pipelineWakeup,
    QueueService queueService,
    JobService jobService,
    IStudioEventBus bus,
    TimeProvider timeProvider)
{
    public IReadOnlyList<PipelineStarterDto> GetStarters(string? scope = null)
        => PipelineStarterCatalog.GetStarters(scope);

    public async Task<IReadOnlyList<PipelineSummaryDto>> ListAsync(
        string? scope = null,
        Guid? sceneBoardId = null,
        Guid? materialKitId = null,
        CancellationToken ct = default)
    {
        var q = db.PipelineGraphs.AsNoTracking().Where(g => g.DeletedAt == null);

        if (!string.IsNullOrWhiteSpace(scope) && Enum.TryParse<PipelineScope>(scope, true, out var parsedScope))
            q = q.Where(g => g.Scope == parsedScope);

        if (sceneBoardId.HasValue)
            q = q.Where(g => g.SceneBoardId == sceneBoardId.Value);

        if (materialKitId.HasValue)
            q = q.Where(g => g.MaterialKitId == materialKitId.Value);

        var items = await q.OrderByDescending(g => g.UpdatedAt).ToListAsync(ct);
        return items.Select(ToSummaryDto).ToList();
    }

    public async Task<Result<PipelineDetailDto>> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        var graph = await db.PipelineGraphs.AsNoTracking()
            .FirstOrDefaultAsync(g => g.Id == id && g.DeletedAt == null, ct);
        if (graph is null) return Result<PipelineDetailDto>.NotFound("Pipeline graph not found.");
        return Result<PipelineDetailDto>.Ok(ToDetailDto(graph));
    }

    public async Task<Result<PipelineDetailDto>> CreateAsync(CreatePipelineRequest req, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(req.Name))
            return Result<PipelineDetailDto>.Validation("Pipeline name is required.");

        if (!Enum.TryParse<PipelineScope>(req.Scope, true, out var scope))
            return Result<PipelineDetailDto>.Validation($"Invalid pipeline scope '{req.Scope}'. Expected Generic, Film, or Reels.");

        var doc = req.Graph ?? new PipelineGraphDocument();
        if (doc.SchemaVersion != PipelineConstants.CurrentSchemaVersion)
            return Result<PipelineDetailDto>.Validation(
                $"Unsupported graph schemaVersion '{doc.SchemaVersion}'. Expected {PipelineConstants.CurrentSchemaVersion}.");

        var now = timeProvider.GetUtcNow();
        var entity = new PipelineGraph
        {
            Id = Guid.CreateVersion7(),
            ProjectId = req.ProjectId ?? StudioDefaults.DefaultProjectId,
            Name = req.Name.Trim(),
            Description = string.IsNullOrWhiteSpace(req.Description) ? null : req.Description.Trim(),
            Scope = scope,
            SceneBoardId = req.SceneBoardId,
            MaterialKitId = req.MaterialKitId,
            ReelDraftId = req.ReelDraftId,
            FilmSequenceId = req.FilmSequenceId,
            IsStarterPreset = req.IsStarterPreset,
            SchemaVersion = doc.SchemaVersion,
            GraphJson = JsonSerializer.Serialize(doc, PipelineJsonOptions.Default),
            CreatedAt = now,
            UpdatedAt = now
        };

        db.PipelineGraphs.Add(entity);
        await db.SaveChangesAsync(ct);

        return Result<PipelineDetailDto>.Ok(ToDetailDto(entity));
    }

    public async Task<Result<PipelineDetailDto>> UpdateAsync(Guid id, UpdatePipelineRequest req, CancellationToken ct = default)
    {
        var entity = await db.PipelineGraphs.FirstOrDefaultAsync(g => g.Id == id && g.DeletedAt == null, ct);
        if (entity is null) return Result<PipelineDetailDto>.NotFound("Pipeline graph not found.");

        if (string.IsNullOrWhiteSpace(req.Name))
            return Result<PipelineDetailDto>.Validation("Pipeline name is required.");

        if (!string.IsNullOrWhiteSpace(req.Scope))
        {
            if (!Enum.TryParse<PipelineScope>(req.Scope, true, out var parsedScope))
                return Result<PipelineDetailDto>.Validation($"Invalid pipeline scope '{req.Scope}'.");
            entity.Scope = parsedScope;
        }

        if (req.Graph is not null)
        {
            if (req.Graph.SchemaVersion != PipelineConstants.CurrentSchemaVersion)
                return Result<PipelineDetailDto>.Validation(
                    $"Unsupported graph schemaVersion '{req.Graph.SchemaVersion}'. Expected {PipelineConstants.CurrentSchemaVersion}.");

            entity.SchemaVersion = req.Graph.SchemaVersion;
            entity.GraphJson = JsonSerializer.Serialize(req.Graph, PipelineJsonOptions.Default);
        }

        entity.Name = req.Name.Trim();
        entity.Description = string.IsNullOrWhiteSpace(req.Description) ? null : req.Description.Trim();
        if (req.SceneBoardId.HasValue) entity.SceneBoardId = req.SceneBoardId;
        if (req.MaterialKitId.HasValue) entity.MaterialKitId = req.MaterialKitId;
        if (req.ReelDraftId.HasValue) entity.ReelDraftId = req.ReelDraftId;
        if (req.FilmSequenceId.HasValue) entity.FilmSequenceId = req.FilmSequenceId;
        entity.UpdatedAt = timeProvider.GetUtcNow();

        await db.SaveChangesAsync(ct);
        return Result<PipelineDetailDto>.Ok(ToDetailDto(entity));
    }

    public async Task<Result> DeleteAsync(Guid id, CancellationToken ct = default)
    {
        var entity = await db.PipelineGraphs.FirstOrDefaultAsync(g => g.Id == id && g.DeletedAt == null, ct);
        if (entity is null) return Result.NotFound("Pipeline graph not found.");

        entity.DeletedAt = timeProvider.GetUtcNow();
        entity.UpdatedAt = entity.DeletedAt.Value;
        await db.SaveChangesAsync(ct);
        return Result.Ok();
    }

    public async Task<Result<PipelineExportDto>> ExportAsync(Guid id, CancellationToken ct = default)
    {
        var entity = await db.PipelineGraphs.AsNoTracking()
            .FirstOrDefaultAsync(g => g.Id == id && g.DeletedAt == null, ct);
        if (entity is null) return Result<PipelineExportDto>.NotFound("Pipeline graph not found.");

        var doc = PipelineDagValidator.DeserializeGraph(entity.GraphJson, out _) ?? new PipelineGraphDocument();
        return Result<PipelineExportDto>.Ok(new PipelineExportDto(
            Format: "comfy-orchestrator-pipeline",
            SchemaVersion: entity.SchemaVersion,
            Name: entity.Name,
            Description: entity.Description,
            Scope: entity.Scope.ToString(),
            ExportedAt: timeProvider.GetUtcNow(),
            Graph: doc));
    }

    public Task<Result<PipelineDetailDto>> ImportAsync(ImportPipelineRequest req, CancellationToken ct = default)
        => CreateAsync(new CreatePipelineRequest(
            Name: req.Name,
            Description: req.Description,
            Scope: req.Scope,
            ProjectId: req.ProjectId,
            SceneBoardId: req.SceneBoardId,
            MaterialKitId: req.MaterialKitId,
            Graph: req.Graph), ct);

    public async Task<Result<PipelineValidationResponse>> ValidateAsync(
        Guid id,
        PipelineGraphDocument? graphOverride = null,
        CancellationToken ct = default)
    {
        var entity = await db.PipelineGraphs.AsNoTracking()
            .FirstOrDefaultAsync(g => g.Id == id && g.DeletedAt == null, ct);
        if (entity is null) return Result<PipelineValidationResponse>.NotFound("Pipeline graph not found.");

        var doc = graphOverride ?? PipelineDagValidator.DeserializeGraph(entity.GraphJson, out _);
        if (doc is null)
            return Result<PipelineValidationResponse>.Validation("Invalid pipeline graph JSON.");

        var ctx = await BuildValidationContextAsync(doc, ct);
        var result = PipelineDagValidator.Validate(doc, entity.Scope, ctx);
        return Result<PipelineValidationResponse>.Ok(result);
    }

    public async Task<Result<PipelineRunDetailDto>> StartRunAsync(
        Guid id,
        StartPipelineRunRequest? req,
        CancellationToken ct = default)
    {
        req ??= new StartPipelineRunRequest();
        var graph = await db.PipelineGraphs.AsNoTracking()
            .FirstOrDefaultAsync(g => g.Id == id && g.DeletedAt == null, ct);
        if (graph is null) return Result<PipelineRunDetailDto>.NotFound("Pipeline graph not found.");

        if (!Enum.TryParse<PipelineRunMode>(req.Mode, true, out var mode))
            return Result<PipelineRunDetailDto>.Validation($"Invalid run mode '{req.Mode}'. Expected Full, FromNode, or ToNode.");

        var doc = PipelineDagValidator.DeserializeGraph(graph.GraphJson, out var parseErr);
        if (doc is null)
            return Result<PipelineRunDetailDto>.Validation(parseErr ?? "Invalid pipeline graph JSON.");

        var ctx = await BuildValidationContextAsync(doc, ct);
        var validation = PipelineDagValidator.Validate(doc, graph.Scope, ctx);
        if (!validation.IsValid)
        {
            var msg = string.Join(" | ", validation.Errors.Select(e => $"{e.Code}: {e.Message}"));
            return Result<PipelineRunDetailDto>.Validation(msg);
        }

        if (mode != PipelineRunMode.Full)
        {
            if (string.IsNullOrWhiteSpace(req.TargetNodeId) || !doc.Nodes.Any(n => n.Id == req.TargetNodeId))
                return Result<PipelineRunDetailDto>.Validation($"targetNodeId '{req.TargetNodeId}' must reference an existing node for mode '{mode}'.");
        }

        var now = timeProvider.GetUtcNow();
        var runId = Guid.CreateVersion7();

        // Create a Batch when the graph contains at least one template.run node so /queue can filter by batchId
        Guid? batchId = null;
        var firstTemplateNode = doc.Nodes.FirstOrDefault(n => n.Type == PipelineNodeTypes.TemplateRun && n.TemplateId.HasValue);
        if (firstTemplateNode is not null)
        {
            var batch = new Batch
            {
                Id = Guid.CreateVersion7(),
                ProjectId = graph.ProjectId,
                Name = $"Pipeline · {graph.Name}",
                TemplateId = firstTemplateNode.TemplateId!.Value,
                MatrixJson = JsonSerializer.Serialize(new { pipelineGraphId = graph.Id, pipelineRunId = runId, mode = mode.ToString() }),
                JobCount = doc.Nodes.Count(n => n.Type == PipelineNodeTypes.TemplateRun && !n.Bypass),
                CreatedAt = now
            };
            db.Batches.Add(batch);
            batchId = batch.Id;
        }

        var run = new PipelineRun
        {
            Id = runId,
            PipelineGraphId = graph.Id,
            ProjectId = graph.ProjectId,
            BatchId = batchId,
            Mode = mode,
            TargetNodeId = req.TargetNodeId,
            Status = PipelineRunStatus.Queued,
            GraphSnapshotJson = JsonSerializer.Serialize(doc, PipelineJsonOptions.Default),
            StartedAt = now,
            CreatedAt = now
        };

        HashSet<string>? activeSet = null;
        HashSet<string>? forceSet = null;

        if (mode == PipelineRunMode.ToNode && req.TargetNodeId is not null)
        {
            activeSet = CollectAncestorsInclusive(doc, req.TargetNodeId);
        }
        else if (mode == PipelineRunMode.FromNode && req.TargetNodeId is not null)
        {
            forceSet = CollectDescendantsInclusive(doc, req.TargetNodeId);
        }

        var nodesById = doc.Nodes.ToDictionary(n => n.Id, StringComparer.Ordinal);
        foreach (var nodeId in validation.TopologicalOrder)
        {
            var node = nodesById[nodeId];
            ctx.TemplatesById.TryGetValue(node.TemplateId ?? Guid.Empty, out var tplInfo);

            var skipped = activeSet is not null && !activeSet.Contains(nodeId);
            var forceRun = req.BypassCache || (forceSet is not null && forceSet.Contains(nodeId));

            run.NodeRuns.Add(new PipelineNodeRun
            {
                Id = Guid.CreateVersion7(),
                PipelineRunId = run.Id,
                NodeId = node.Id,
                NodeType = node.Type,
                TemplateId = node.TemplateId,
                TemplateSha256 = tplInfo?.WorkflowSha256 ?? node.TemplateSha256,
                InputHash = "",
                Status = skipped ? PipelineNodeStatus.Skipped : PipelineNodeStatus.Pending,
                OutputsJson = forceRun ? JsonSerializer.Serialize(new { forceRun = true }) : "{}",
                ProgressPct = skipped ? 0 : 0
            });
        }

        db.PipelineRuns.Add(run);
        await db.SaveChangesAsync(ct);

        await bus.PublishPipelineRunChangedAsync(new PipelineRunChangedEvent(
            bus.NextSeq(), run.Id, run.PipelineGraphId, run.Status.ToString(), null), ct);

        pipelineWakeup.Wake();
        return Result<PipelineRunDetailDto>.Ok(ToRunDetailDto(run));
    }

    public async Task<Result<IReadOnlyList<PipelineRunSummaryDto>>> ListRunsAsync(Guid graphId, CancellationToken ct = default)
    {
        var exists = await db.PipelineGraphs.AnyAsync(g => g.Id == graphId && g.DeletedAt == null, ct);
        if (!exists) return Result<IReadOnlyList<PipelineRunSummaryDto>>.NotFound("Pipeline graph not found.");

        var runs = await db.PipelineRuns.AsNoTracking()
            .Where(r => r.PipelineGraphId == graphId)
            .OrderByDescending(r => r.CreatedAt)
            .Take(50)
            .ToListAsync(ct);

        return Result<IReadOnlyList<PipelineRunSummaryDto>>.Ok(runs.Select(ToRunSummaryDto).ToList());
    }

    public async Task<Result<PipelineRunDetailDto>> GetRunByIdAsync(Guid runId, CancellationToken ct = default)
    {
        var run = await db.PipelineRuns.AsNoTracking()
            .Include(r => r.NodeRuns)
            .FirstOrDefaultAsync(r => r.Id == runId, ct);
        if (run is null) return Result<PipelineRunDetailDto>.NotFound("Pipeline run not found.");
        return Result<PipelineRunDetailDto>.Ok(ToRunDetailDto(run));
    }

    public async Task<Result<PipelineRunDetailDto>> CancelRunAsync(Guid runId, CancellationToken ct = default)
    {
        var run = await db.PipelineRuns
            .Include(r => r.NodeRuns)
            .FirstOrDefaultAsync(r => r.Id == runId, ct);
        if (run is null) return Result<PipelineRunDetailDto>.NotFound("Pipeline run not found.");

        var now = timeProvider.GetUtcNow();
        run.Status = PipelineRunStatus.Cancelled;
        run.CompletedAt = now;

        foreach (var nr in run.NodeRuns)
        {
            if (nr.Status is PipelineNodeStatus.Queued or PipelineNodeStatus.Running && nr.JobId.HasValue)
            {
                await jobService.CancelAsync(nr.JobId.Value, ct);
                nr.Status = PipelineNodeStatus.Skipped;
                nr.CompletedAt = now;
            }
            else if (nr.Status == PipelineNodeStatus.Pending)
            {
                nr.Status = PipelineNodeStatus.Skipped;
                nr.CompletedAt = now;
            }
        }

        await db.SaveChangesAsync(ct);

        await bus.PublishPipelineRunChangedAsync(new PipelineRunChangedEvent(
            bus.NextSeq(), run.Id, run.PipelineGraphId, run.Status.ToString(), run.ErrorSummary), ct);

        return Result<PipelineRunDetailDto>.Ok(ToRunDetailDto(run));
    }

    public async Task<Result<PipelineRunDetailDto>> ResumeFromNodeAsync(
        Guid runId,
        string nodeId,
        ResumePipelineRunRequest? req,
        CancellationToken ct = default)
    {
        req ??= new ResumePipelineRunRequest();
        var run = await db.PipelineRuns
            .Include(r => r.NodeRuns)
            .FirstOrDefaultAsync(r => r.Id == runId, ct);
        if (run is null) return Result<PipelineRunDetailDto>.NotFound("Pipeline run not found.");

        var doc = PipelineDagValidator.DeserializeGraph(run.GraphSnapshotJson, out var parseErr);
        if (doc is null) return Result<PipelineRunDetailDto>.Validation(parseErr ?? "Invalid run graph snapshot.");

        if (!doc.Nodes.Any(n => n.Id == nodeId))
            return Result<PipelineRunDetailDto>.NotFound($"Node '{nodeId}' not found in pipeline run.");

        var resetSet = CollectDescendantsInclusive(doc, nodeId);
        foreach (var nr in run.NodeRuns.Where(n => resetSet.Contains(n.NodeId)))
        {
            nr.Status = PipelineNodeStatus.Pending;
            nr.JobId = null;
            nr.OutputAssetId = null;
            nr.OutputClipId = null;
            nr.ErrorMessage = null;
            nr.ProgressPct = 0;
            nr.StartedAt = null;
            nr.CompletedAt = null;
            nr.OutputsJson = req.BypassCacheFromNode
                ? JsonSerializer.Serialize(new { forceRun = true })
                : "{}";
        }

        run.Status = PipelineRunStatus.Running;
        run.ErrorSummary = null;
        run.CompletedAt = null;
        await db.SaveChangesAsync(ct);

        if (req.RetryFailedQueueJobs)
        {
            var pausedSetting = await db.Settings.FindAsync(["queue.paused"], ct);
            if (string.Equals(pausedSetting?.Value, "true", StringComparison.OrdinalIgnoreCase))
            {
                await queueService.ResumeAsync(ct);
            }
        }

        await bus.PublishPipelineRunChangedAsync(new PipelineRunChangedEvent(
            bus.NextSeq(), run.Id, run.PipelineGraphId, run.Status.ToString(), null), ct);

        pipelineWakeup.Wake();
        return Result<PipelineRunDetailDto>.Ok(ToRunDetailDto(run));
    }

    public async Task<PipelineValidationContext> BuildValidationContextAsync(
        PipelineGraphDocument doc,
        CancellationToken ct)
    {
        var templateIds = doc.Nodes
            .Where(n => n.TemplateId.HasValue)
            .Select(n => n.TemplateId!.Value)
            .Distinct()
            .ToList();

        var templatesById = new Dictionary<Guid, PipelineNodeTemplateInfo>();
        if (templateIds.Count > 0)
        {
            var loaded = await db.WorkflowTemplates.AsNoTracking()
                .Where(t => templateIds.Contains(t.Id))
                .ToListAsync(ct);

            var keys = loaded.Select(t => t.Key).Distinct(StringComparer.Ordinal).ToList();
            var activeByKey = await db.WorkflowTemplates.AsNoTracking()
                .Where(t => keys.Contains(t.Key) && t.IsActive)
                .ToDictionaryAsync(t => t.Key, t => (t.Id, t.Version), StringComparer.Ordinal, ct);

            foreach (var t in loaded)
            {
                var desc = JsonSerializer.Deserialize<WorkflowTemplateDescriptor>(t.DescriptorJson, TemplateJsonOptions.Default)
                    ?? new WorkflowTemplateDescriptor();
                activeByKey.TryGetValue(t.Key, out var activeInfo);
                templatesById[t.Id] = new PipelineNodeTemplateInfo(
                    t.Id,
                    t.Key,
                    t.Version,
                    t.IsActive,
                    t.WorkflowSha256,
                    desc,
                    activeInfo.Id == Guid.Empty ? null : activeInfo.Id,
                    activeInfo.Id == Guid.Empty ? null : activeInfo.Version);
            }
        }

        var assetIds = doc.Nodes
            .Where(n => n.Type == PipelineNodeTypes.SourceAsset)
            .Select(n => PipelineDagValidator.TryGetGuidParam(n.Params, "assetId", out var id) ? id : Guid.Empty)
            .Where(id => id != Guid.Empty)
            .Distinct()
            .ToList();

        var assetMediaTypes = assetIds.Count > 0
            ? await db.Assets.AsNoTracking()
                .Where(a => assetIds.Contains(a.Id) && a.DeletedAt == null)
                .ToDictionaryAsync(a => a.Id, a => a.MediaType, ct)
            : new Dictionary<Guid, MediaType>();

        var clipIds = doc.Nodes
            .Where(n => n.Type == PipelineNodeTypes.SourceClip)
            .Select(n => PipelineDagValidator.TryGetGuidParam(n.Params, "clipId", out var id) ? id : Guid.Empty)
            .Where(id => id != Guid.Empty)
            .Distinct()
            .ToList();

        var clipMediaTypes = clipIds.Count > 0
            ? await db.OutputClips.AsNoTracking()
                .Where(c => clipIds.Contains(c.Id) && c.DeletedAt == null)
                .ToDictionaryAsync(c => c.Id, c => c.MediaType, ct)
            : new Dictionary<Guid, MediaType>();

        return new PipelineValidationContext(templatesById, assetMediaTypes, clipMediaTypes);
    }

    public static HashSet<string> CollectAncestorsInclusive(PipelineGraphDocument doc, string targetNodeId)
    {
        var result = new HashSet<string>(StringComparer.Ordinal);
        var stack = new Stack<string>();
        stack.Push(targetNodeId);

        while (stack.Count > 0)
        {
            var cur = stack.Pop();
            if (!result.Add(cur)) continue;
            foreach (var e in doc.Edges.Where(e => e.TargetNodeId == cur))
                stack.Push(e.SourceNodeId);
        }
        return result;
    }

    public static HashSet<string> CollectDescendantsInclusive(PipelineGraphDocument doc, string startNodeId)
    {
        var result = new HashSet<string>(StringComparer.Ordinal);
        var stack = new Stack<string>();
        stack.Push(startNodeId);

        while (stack.Count > 0)
        {
            var cur = stack.Pop();
            if (!result.Add(cur)) continue;
            foreach (var e in doc.Edges.Where(e => e.SourceNodeId == cur))
                stack.Push(e.TargetNodeId);
        }
        return result;
    }

    private static PipelineSummaryDto ToSummaryDto(PipelineGraph g)
    {
        var doc = PipelineDagValidator.DeserializeGraph(g.GraphJson, out _);
        return new PipelineSummaryDto(
            g.Id,
            g.ProjectId,
            g.Name,
            g.Description,
            g.Scope.ToString(),
            g.SceneBoardId,
            g.MaterialKitId,
            g.ReelDraftId,
            g.FilmSequenceId,
            g.IsStarterPreset,
            g.SchemaVersion,
            doc?.Nodes.Count ?? 0,
            doc?.Edges.Count ?? 0,
            g.CreatedAt,
            g.UpdatedAt);
    }

    private static PipelineDetailDto ToDetailDto(PipelineGraph g)
    {
        var doc = PipelineDagValidator.DeserializeGraph(g.GraphJson, out _) ?? new PipelineGraphDocument();
        return new PipelineDetailDto(
            g.Id,
            g.ProjectId,
            g.Name,
            g.Description,
            g.Scope.ToString(),
            g.SceneBoardId,
            g.MaterialKitId,
            g.ReelDraftId,
            g.FilmSequenceId,
            g.IsStarterPreset,
            g.SchemaVersion,
            doc,
            g.CreatedAt,
            g.UpdatedAt);
    }

    private static PipelineRunSummaryDto ToRunSummaryDto(PipelineRun r) => new(
        r.Id,
        r.PipelineGraphId,
        r.ProjectId,
        r.BatchId,
        r.Mode.ToString(),
        r.TargetNodeId,
        r.Status.ToString(),
        r.ErrorSummary,
        r.StartedAt,
        r.CompletedAt,
        r.CreatedAt);

    internal static PipelineRunDetailDto ToRunDetailDto(PipelineRun r)
    {
        var doc = PipelineDagValidator.DeserializeGraph(r.GraphSnapshotJson, out _) ?? new PipelineGraphDocument();
        var nodeDtos = r.NodeRuns.Select(n =>
        {
            string? previewUrl = n.OutputClipId.HasValue
                ? $"/api/clips/{n.OutputClipId.Value}/poster"
                : n.OutputAssetId.HasValue
                    ? $"/api/assets/{n.OutputAssetId.Value}/thumb"
                    : null;

            return new PipelineNodeRunDto(
                n.Id,
                n.NodeId,
                n.NodeType,
                n.TemplateId,
                n.TemplateSha256,
                n.InputHash,
                n.Status.ToString(),
                n.JobId,
                n.OutputAssetId,
                n.OutputClipId,
                previewUrl,
                n.ProgressPct,
                n.ErrorMessage,
                n.StartedAt,
                n.CompletedAt);
        }).ToList();

        return new PipelineRunDetailDto(
            r.Id,
            r.PipelineGraphId,
            r.ProjectId,
            r.BatchId,
            r.Mode.ToString(),
            r.TargetNodeId,
            r.Status.ToString(),
            doc,
            r.ErrorSummary,
            r.StartedAt,
            r.CompletedAt,
            r.CreatedAt,
            nodeDtos);
    }
}
