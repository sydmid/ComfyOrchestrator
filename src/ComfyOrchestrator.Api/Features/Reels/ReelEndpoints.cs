using System.Text.Json;
using System.Text.Json.Nodes;
using ComfyOrchestrator.Api.Features.MaterialKits;
using ComfyOrchestrator.Api.Features.Queue;
using ComfyOrchestrator.Infrastructure.Persistence;
using ComfyOrchestrator.Application.Abstractions.Events;
using ComfyOrchestrator.Application.Features.Reels;
using ComfyOrchestrator.Application.Features.Templates;
using ComfyOrchestrator.Application.Options;
using ComfyOrchestrator.Infrastructure.Queue;
using ComfyOrchestrator.Domain.Catalogs;
using ComfyOrchestrator.Domain.Entities;
using ComfyOrchestrator.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ComfyOrchestrator.Api.Features.Reels;

public sealed record AutoDraftReelRequest(
    Guid MaterialKitId,
    string? Title = null,
    double TargetDurationSec = 15.0,
    double FarsiWordsPerSec = 2.6,
    string? RecipeId = null);

public sealed record AssembleReelRequest(bool PreferUpscaled = true);
public sealed record UpscaleReelClipsRequest(Guid UpscaleTemplateId);

public sealed record ReelSlotInput(
    Guid OutputClipId,
    string ShotArchetype,
    double TrimStartSec,
    double TrimEndSec,
    string? VisualCueOverride = null,
    int? SellingPointIndex = null);

public sealed record UpdateReelSlotsRequest(
    string? Title = null,
    double? TargetDurationSec = null,
    double? FarsiWordsPerSec = null,
    List<ReelSlotInput>? Slots = null);

public static class ReelEndpoints
{
    public static IEndpointRouteBuilder MapReelEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/reels");

        group.MapGet("/recipes", () => Results.Ok(ReelRecipeCatalog.All.Select(r => new
        {
            r.Id,
            r.Name,
            r.Description,
            r.TotalDurationSec,
            steps = r.Steps.Select(s => new { archetype = s.Archetype.ToString(), s.DurationSec })
        })));

        group.MapPost("/auto-draft", async (
            AutoDraftReelRequest req,
            StudioDbContext db,
            TimeProvider timeProvider,
            CancellationToken ct) =>
        {
            var kit = await db.MaterialKits.AsNoTracking().FirstOrDefaultAsync(k => k.Id == req.MaterialKitId, ct);
            if (kit is null) return Results.NotFound(new { error = "Material kit not found." });

            var clips = await db.OutputClips.AsNoTracking()
                .Where(c => c.DeletedAt == null && c.MaterialKitId == req.MaterialKitId && c.ShotArchetype != null && c.DurationMs > 0)
                .ToListAsync(ct);

            var recipe = ReelRecipeCatalog.GetOrDefault(req.RecipeId ?? kit.PreferredRecipeId);
            var selected = new List<(ShotArchetype Arch, OutputClip Clip, double DesiredSec)>();
            var usedClipIds = new HashSet<Guid>();

            foreach (var step in recipe.Steps)
            {
                var candidates = clips
                    .Where(c => c.ShotArchetype == step.Archetype)
                    .OrderByDescending(c => StatusRank(c.Status))
                    .ThenByDescending(c => c.Id)
                    .ToList();

                var pick = candidates.FirstOrDefault(c => !usedClipIds.Contains(c.Id)) ?? candidates.FirstOrDefault();
                if (pick is not null)
                {
                    usedClipIds.Add(pick.Id);
                    selected.Add((step.Archetype, pick, step.DurationSec));
                }
            }

            if (selected.Count == 0)
            {
                // Fallback: pick any available categorized clips for the kit
                foreach (var arch in MaterialKitEndpoints.AllArchetypes)
                {
                    var best = clips
                        .Where(c => c.ShotArchetype == arch)
                        .OrderByDescending(c => StatusRank(c.Status))
                        .ThenByDescending(c => c.Id)
                        .FirstOrDefault();
                    if (best is not null)
                        selected.Add((arch, best, 2.5));
                }
            }

            if (selected.Count == 0)
                return Results.BadRequest(new { error = "No categorized clips found for this Material Kit." });

            var targetDur = Math.Clamp(req.TargetDurationSec, 2.0, 60.0);
            var wordsPerSec = Math.Clamp(req.FarsiWordsPerSec, 1.0, 5.0);
            var totalAvailSec = selected.Sum(x => x.Clip.DurationMs / 1000.0);

            var now = timeProvider.GetUtcNow();
            var reel = new ReelDraft
            {
                Id = Guid.CreateVersion7(),
                MaterialKitId = kit.Id,
                Title = string.IsNullOrWhiteSpace(req.Title) ? $"{kit.NameEn} — {recipe.Name}" : req.Title.Trim(),
                TargetDurationSec = targetDur,
                FarsiWordsPerSec = wordsPerSec,
                Status = ReelDraftStatus.Draft,
                CreatedAt = now,
                UpdatedAt = now
            };

            var durations = new double[selected.Count];
            var maxDurs = selected.Select(x => Math.Round(x.Clip.DurationMs / 1000.0, 3)).ToArray();
            var desiredSum = selected.Sum(x => x.DesiredSec);

            if (totalAvailSec <= targetDur)
            {
                for (var i = 0; i < selected.Count; i++)
                    durations[i] = maxDurs[i];
            }
            else
            {
                var scale = desiredSum > 0 ? targetDur / desiredSum : 1.0;
                for (var i = 0; i < selected.Count; i++)
                    durations[i] = Math.Min(maxDurs[i], Math.Round(selected[i].DesiredSec * scale, 3));
            }

            for (var i = 0; i < selected.Count; i++)
            {
                var (arch, clip, _) = selected[i];
                var trimEnd = Math.Max(0.1, Math.Min(maxDurs[i], Math.Round(durations[i], 3)));
                reel.Slots.Add(new ReelSlot
                {
                    Id = Guid.CreateVersion7(),
                    ReelDraftId = reel.Id,
                    OrderIndex = i,
                    OutputClipId = clip.Id,
                    ShotArchetype = arch,
                    TrimStartSec = 0,
                    TrimEndSec = trimEnd,
                    VisualCueOverride = clip.VisualCueSummary,
                    SellingPointIndex = i
                });
            }

            db.ReelDrafts.Add(reel);
            await db.SaveChangesAsync(ct);

            return Results.Created($"/api/reels/{reel.Id}", await LoadReelDetailAsync(db, reel.Id, ct));
        });

        group.MapGet("/", async (StudioDbContext db, Guid? materialKitId, CancellationToken ct) =>
        {
            var query = db.ReelDrafts.AsNoTracking()
                .Include(r => r.MaterialKit)
                .Include(r => r.Slots)
                .AsQueryable();

            if (materialKitId.HasValue)
                query = query.Where(r => r.MaterialKitId == materialKitId.Value);

            var reels = await query.OrderByDescending(r => r.CreatedAt).ToListAsync(ct);
            return Results.Ok(reels.Select(r => new
            {
                r.Id,
                r.MaterialKitId,
                materialNameEn = r.MaterialKit?.NameEn,
                materialNameFa = r.MaterialKit?.NameFa,
                r.Title,
                r.TargetDurationSec,
                r.FarsiWordsPerSec,
                status = r.Status.ToString(),
                r.ActualDurationSec,
                r.ErrorMessage,
                slotCount = r.Slots.Count,
                plannedDurationSec = Math.Round(r.Slots.Sum(s => Math.Max(0, s.TrimEndSec - s.TrimStartSec)), 3),
                videoUrl = r.Status == ReelDraftStatus.Ready ? $"/api/reels/{r.Id}/video" : null,
                r.CreatedAt,
                r.UpdatedAt
            }));
        });

        group.MapGet("/{id:guid}", async (Guid id, StudioDbContext db, CancellationToken ct) =>
        {
            var detail = await LoadReelDetailAsync(db, id, ct);
            return detail is null ? Results.NotFound() : Results.Ok(detail);
        });

        group.MapPut("/{id:guid}/slots", async (
            Guid id,
            UpdateReelSlotsRequest req,
            StudioDbContext db,
            IOptions<StorageOptions> storage,
            TimeProvider timeProvider,
            CancellationToken ct) =>
        {
            var reel = await db.ReelDrafts.Include(r => r.Slots).FirstOrDefaultAsync(r => r.Id == id, ct);
            if (reel is null) return Results.NotFound();

            if (!string.IsNullOrWhiteSpace(req.Title))
                reel.Title = req.Title.Trim();
            if (req.TargetDurationSec.HasValue)
                reel.TargetDurationSec = Math.Clamp(req.TargetDurationSec.Value, 2.0, 60.0);
            if (req.FarsiWordsPerSec.HasValue)
                reel.FarsiWordsPerSec = Math.Clamp(req.FarsiWordsPerSec.Value, 1.0, 5.0);

            if (req.Slots is not null)
            {
                if (req.Slots.Count == 0)
                    return Results.BadRequest(new { error = "Slots cannot be empty." });

                var clipIds = req.Slots.Select(s => s.OutputClipId).Distinct().ToList();
                var clips = await db.OutputClips.AsNoTracking()
                    .Where(c => clipIds.Contains(c.Id) && c.DeletedAt == null)
                    .ToDictionaryAsync(c => c.Id, ct);

                for (var i = 0; i < req.Slots.Count; i++)
                {
                    var s = req.Slots[i];
                    if (!clips.TryGetValue(s.OutputClipId, out var clip))
                        return Results.BadRequest(new { error = $"Clip {s.OutputClipId} not found." });

                    var maxSec = clip.DurationMs / 1000.0;
                    if (s.TrimStartSec < 0 || s.TrimEndSec <= s.TrimStartSec || (maxSec > 0 && s.TrimEndSec > maxSec + 0.05))
                        return Results.BadRequest(new { error = $"Invalid trim range on slot {i} ({s.TrimStartSec:0.###}..{s.TrimEndSec:0.###}s, clip duration {maxSec:0.###}s)." });
                }

                db.ReelSlots.RemoveRange(reel.Slots);
                reel.Slots.Clear();

                for (var i = 0; i < req.Slots.Count; i++)
                {
                    var s = req.Slots[i];
                    if (!Enum.TryParse<ShotArchetype>(s.ShotArchetype, true, out var arch))
                        return Results.BadRequest(new { error = $"Invalid ShotArchetype '{s.ShotArchetype}' on slot {i}." });

                    var slot = new ReelSlot
                    {
                        Id = Guid.CreateVersion7(),
                        ReelDraftId = reel.Id,
                        OrderIndex = i,
                        OutputClipId = s.OutputClipId,
                        ShotArchetype = arch,
                        TrimStartSec = Math.Round(s.TrimStartSec, 3),
                        TrimEndSec = Math.Round(s.TrimEndSec, 3),
                        VisualCueOverride = s.VisualCueOverride,
                        SellingPointIndex = s.SellingPointIndex
                    };
                    db.ReelSlots.Add(slot);
                }

                reel.Status = ReelDraftStatus.Draft;
                reel.ErrorMessage = null;
                var mediaRoot = Path.GetFullPath(storage.Value.MediaRoot);
                foreach (var rel in new[] { reel.OutputMp4Path, reel.CueSheetJsonPath, reel.ElevenLabsPromptPath })
                {
                    if (!string.IsNullOrWhiteSpace(rel))
                    {
                        try { var abs = Path.Combine(mediaRoot, rel); if (File.Exists(abs)) File.Delete(abs); } catch { /* ignore */ }
                    }
                }
                reel.OutputMp4Path = null;
                reel.CueSheetJsonPath = null;
                reel.ElevenLabsPromptPath = null;
                reel.ActualDurationSec = null;
            }

            reel.UpdatedAt = timeProvider.GetUtcNow();
            await db.SaveChangesAsync(ct);

            return Results.Ok(await LoadReelDetailAsync(db, id, ct));
        });

        group.MapDelete("/{id:guid}", async (
            Guid id,
            StudioDbContext db,
            IOptions<StorageOptions> storage,
            CancellationToken ct) =>
        {
            var reel = await db.ReelDrafts.FirstOrDefaultAsync(r => r.Id == id, ct);
            if (reel is null) return Results.NotFound();

            db.ReelDrafts.Remove(reel);
            await db.SaveChangesAsync(ct);

            var dir = Path.Combine(Path.GetFullPath(storage.Value.MediaRoot), "reels", id.ToString("N"));
            if (Directory.Exists(dir))
            {
                try { Directory.Delete(dir, recursive: true); } catch { /* ignore */ }
            }

            return Results.NoContent();
        });

        group.MapPost("/{id:guid}/upscale-clips", async (
            Guid id,
            UpscaleReelClipsRequest req,
            StudioDbContext db,
            QueueWakeupSignal wakeup,
            IStudioEventBus bus,
            IOptions<QueueOptions> queueOpts,
            TimeProvider timeProvider,
            CancellationToken ct) =>
        {
            var reel = await db.ReelDrafts
                .Include(r => r.Slots)
                    .ThenInclude(s => s.OutputClip)
                .FirstOrDefaultAsync(r => r.Id == id, ct);
            if (reel is null) return Results.NotFound(new { error = "Reel draft not found." });

            var tpl = await db.WorkflowTemplates.AsNoTracking().FirstOrDefaultAsync(t => t.Id == req.UpscaleTemplateId, ct);
            if (tpl is null) return Results.NotFound(new { error = "Upscale workflow template not found." });

            var desc = JsonSerializer.Deserialize<WorkflowTemplateDescriptor>(tpl.DescriptorJson, TemplateJsonOptions.Default)!;
            var mediaBinding = desc.Bindings.FirstOrDefault(b => b.Type == "media");
            var hasPromptBinding = desc.Bindings.Any(b => b.Name == "prompt");
            var hasSeedBinding = desc.Bindings.Any(b => b.Type == "seed");
            var hasVideoPathBinding = desc.Bindings.Any(b => b.Name == "video_path");

            var uniqueClips = reel.Slots
                .Where(s => s.OutputClip is not null && s.OutputClip.DeletedAt == null)
                .Select(s => s.OutputClip!)
                .DistinctBy(c => c.Id)
                .ToList();

            var maxOrder = await db.Jobs.MaxAsync(j => (long?)j.QueueOrder, ct) ?? 0L;
            var now = timeProvider.GetUtcNow();
            var jobIds = new List<Guid>();
            var skippedCount = 0;
            var pendingAssetsBySha = new Dictionary<string, Asset>(StringComparer.OrdinalIgnoreCase);

            foreach (var clip in uniqueClips)
            {
                if (clip.UpscaleStatus is ClipUpscaleStatus.Ready or ClipUpscaleStatus.Queued or ClipUpscaleStatus.Running)
                {
                    skippedCount++;
                    continue;
                }

                Asset? boundAsset = null;
                if (mediaBinding is not null)
                {
                    if (!pendingAssetsBySha.TryGetValue(clip.Sha256, out boundAsset))
                    {
                        boundAsset = await db.Assets.IgnoreQueryFilters().FirstOrDefaultAsync(a => a.Sha256 == clip.Sha256, ct);
                        if (boundAsset is not null && boundAsset.DeletedAt is not null)
                        {
                            boundAsset.DeletedAt = null;
                            boundAsset.MaterialKitId ??= clip.MaterialKitId;
                            boundAsset.SuggestedArchetype ??= clip.ShotArchetype;
                            pendingAssetsBySha[clip.Sha256] = boundAsset;
                        }
                    }
                    if (boundAsset is null)
                    {
                        boundAsset = new Asset
                        {
                            Id = Guid.CreateVersion7(),
                            ProjectId = clip.ProjectId,
                            MediaType = MediaType.Video,
                            OriginalFileName = clip.SourceFile,
                            StoragePath = clip.StoragePath,
                            Sha256 = clip.Sha256,
                            SizeBytes = clip.SizeBytes,
                            MimeType = "video/mp4",
                            Width = clip.Width,
                            Height = clip.Height,
                            DurationMs = clip.DurationMs,
                            Fps = clip.Fps,
                            HasAudio = clip.HasAudio,
                            ThumbPath = clip.PosterPath,
                            Origin = AssetOrigin.Generated,
                            DerivedFromClipId = clip.Id,
                            Label = $"Upscale source {clip.Id:N}",
                            MaterialKitId = clip.MaterialKitId,
                            SuggestedArchetype = clip.ShotArchetype,
                            CreatedAt = now
                        };
                        db.Assets.Add(boundAsset);
                        pendingAssetsBySha[clip.Sha256] = boundAsset;
                    }
                }

                var resolvedParams = new Dictionary<string, JsonNode?>(StringComparer.Ordinal);
                if (hasPromptBinding) resolvedParams["prompt"] = JsonValue.Create(clip.Prompt);
                if (hasSeedBinding) resolvedParams["seed"] = JsonValue.Create(clip.Seed ?? 42L);
                if (hasVideoPathBinding) resolvedParams["video_path"] = JsonValue.Create(clip.StoragePath);

                var mediaRefs = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
                if (mediaBinding is not null && boundAsset is not null)
                    mediaRefs[mediaBinding.Name] = [$"{boundAsset.Id:N}.mp4"];

                try
                {
                    TemplateBinder.Bind(JsonNode.Parse(tpl.WorkflowJson)!.AsObject(), desc, resolvedParams, mediaRefs);
                }
                catch (TemplateBindException ex)
                {
                    return Results.BadRequest(new { error = $"Upscale template bind failed: {ex.Message}" });
                }

                maxOrder += 1024L;
                var job = new Job
                {
                    Id = Guid.CreateVersion7(),
                    ProjectId = clip.ProjectId,
                    TemplateId = tpl.Id,
                    ParamsJson = JsonSerializer.Serialize(resolvedParams),
                    Label = $"Upscale · {clip.ShotArchetype?.ToString() ?? clip.Id.ToString("N")[..8]}",
                    State = JobState.Pending,
                    QueueOrder = maxOrder,
                    MaxAttempts = queueOpts.Value.MaxAttempts,
                    MaterialKitId = clip.MaterialKitId,
                    ShotArchetype = clip.ShotArchetype,
                    VisualCueSummary = clip.VisualCueSummary,
                    SourceClipIdForUpscale = clip.Id,
                    CreatedAt = now,
                    UpdatedAt = now
                };
                if (mediaBinding is not null && boundAsset is not null)
                    job.Assets.Add(new JobAsset { JobId = job.Id, Role = mediaBinding.Name, Ordinal = 0, AssetId = boundAsset.Id });

                db.Jobs.Add(job);
                clip.UpscaleStatus = ClipUpscaleStatus.Queued;
                clip.UpscaleJobId = job.Id;
                jobIds.Add(job.Id);
            }

            await db.SaveChangesAsync(ct);
            if (jobIds.Count > 0)
                wakeup.Wake();

            foreach (var jid in jobIds)
            {
                await bus.PublishJobChangedAsync(new JobChangedEvent(
                    bus.NextSeq(), jid, null, JobState.Pending.ToString(), 0, null, null, maxOrder), ct);
            }

            return Results.Ok(new
            {
                queuedCount = jobIds.Count,
                skippedCount,
                jobIds
            });
        });

        group.MapPost("/{id:guid}/assemble", async (
            Guid id,
            AssembleReelRequest? req,
            StudioDbContext db,
            ReelAssemblerService assembler,
            ReelCueSheetGenerator cueGen,
            IStudioEventBus bus,
            TimeProvider timeProvider,
            CancellationToken ct) =>
        {
            var reel = await db.ReelDrafts
                .Include(r => r.MaterialKit)
                .Include(r => r.Slots)
                    .ThenInclude(s => s.OutputClip)
                .FirstOrDefaultAsync(r => r.Id == id, ct);
            if (reel is null) return Results.NotFound();
            if (reel.MaterialKit is null) return Results.BadRequest(new { error = "Material kit missing." });
            if (reel.Status == ReelDraftStatus.Assembling)
                return Results.Conflict(new { error = "Reel assembly is already in progress." });

            var orderedSlots = reel.Slots.OrderBy(s => s.OrderIndex).ToList();
            reel.Status = ReelDraftStatus.Assembling;
            reel.ErrorMessage = null;
            reel.UpdatedAt = timeProvider.GetUtcNow();
            await db.SaveChangesAsync(ct);

            try
            {
                var preferUpscaled = req?.PreferUpscaled ?? true;
                var assembly = await assembler.AssembleSilentReelAsync(reel, orderedSlots, preferUpscaled, ct);
                var cue = await cueGen.GenerateAsync(reel, reel.MaterialKit, orderedSlots, ct);

                reel.Status = ReelDraftStatus.Ready;
                reel.OutputMp4Path = assembly.RelMp4Path;
                reel.CueSheetJsonPath = cue.RelCueSheetJsonPath;
                reel.ElevenLabsPromptPath = cue.RelElevenLabsPromptPath;
                reel.ActualDurationSec = assembly.ActualDurationSec;
                reel.ErrorMessage = null;
                reel.UpdatedAt = timeProvider.GetUtcNow();
                await db.SaveChangesAsync(ct);

                var videoUrl = $"/api/reels/{reel.Id}/video";
                await bus.PublishReelAssembledAsync(new ReelAssembledEvent(
                    bus.NextSeq(), reel.Id, reel.MaterialKitId, reel.Status.ToString(), reel.ActualDurationSec, videoUrl), ct);

                return Results.Ok(await LoadReelDetailAsync(db, reel.Id, ct));
            }
            catch (Exception ex)
            {
                reel.Status = ReelDraftStatus.Failed;
                reel.ErrorMessage = ex.Message;
                reel.UpdatedAt = timeProvider.GetUtcNow();
                await db.SaveChangesAsync(ct);

                await bus.PublishReelAssemblyFailedAsync(new ReelAssemblyFailedEvent(
                    bus.NextSeq(), reel.Id, reel.MaterialKitId, ex.Message), ct);

                return Results.Problem(detail: ex.Message, statusCode: StatusCodes.Status400BadRequest, title: "Reel assembly failed");
            }
        });

        group.MapGet("/{id:guid}/video", async (
            Guid id,
            StudioDbContext db,
            IOptions<StorageOptions> storage,
            CancellationToken ct) =>
        {
            var reel = await db.ReelDrafts.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id, ct);
            if (reel is null || string.IsNullOrWhiteSpace(reel.OutputMp4Path))
                return Results.NotFound();

            var abs = Path.Combine(Path.GetFullPath(storage.Value.MediaRoot), reel.OutputMp4Path);
            if (!File.Exists(abs)) return Results.NotFound();

            return Results.File(abs, "video/mp4", fileDownloadName: $"{reel.Id:N}_silent_reel.mp4", enableRangeProcessing: true);
        });

        group.MapGet("/{id:guid}/cue-sheet", async (
            Guid id,
            StudioDbContext db,
            IOptions<StorageOptions> storage,
            CancellationToken ct) =>
        {
            var reel = await db.ReelDrafts.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id, ct);
            if (reel is null || string.IsNullOrWhiteSpace(reel.CueSheetJsonPath) || string.IsNullOrWhiteSpace(reel.ElevenLabsPromptPath))
                return Results.NotFound();

            var root = Path.GetFullPath(storage.Value.MediaRoot);
            var jsonAbs = Path.Combine(root, reel.CueSheetJsonPath);
            var mdAbs = Path.Combine(root, reel.ElevenLabsPromptPath);
            if (!File.Exists(jsonAbs) || !File.Exists(mdAbs))
                return Results.NotFound();

            var jsonNode = System.Text.Json.Nodes.JsonNode.Parse(await File.ReadAllTextAsync(jsonAbs, ct));
            var mdText = await File.ReadAllTextAsync(mdAbs, ct);

            return Results.Ok(new
            {
                cueSheet = jsonNode,
                elevenLabsPromptMarkdown = mdText
            });
        });

        return app;
    }

    private static async Task<object?> LoadReelDetailAsync(StudioDbContext db, Guid id, CancellationToken ct)
    {
        var r = await db.ReelDrafts.AsNoTracking()
            .Include(x => x.MaterialKit)
            .Include(x => x.Slots)
                .ThenInclude(s => s.OutputClip)
            .FirstOrDefaultAsync(x => x.Id == id, ct);
        if (r is null) return null;

        var orderedSlots = r.Slots.OrderBy(s => s.OrderIndex).ToList();
        return new
        {
            r.Id,
            r.MaterialKitId,
            materialKit = r.MaterialKit is null ? null : new
            {
                r.MaterialKit.Id,
                r.MaterialKit.NameEn,
                r.MaterialKit.NameFa,
                r.MaterialKit.Slug,
                r.MaterialKit.CtaTextFa,
                sellingPoints = System.Text.Json.JsonSerializer.Deserialize<List<string>>(r.MaterialKit.SellingPointsJson) ?? []
            },
            r.Title,
            r.TargetDurationSec,
            r.FarsiWordsPerSec,
            status = r.Status.ToString(),
            r.ActualDurationSec,
            r.ErrorMessage,
            plannedDurationSec = Math.Round(orderedSlots.Sum(s => Math.Max(0, s.TrimEndSec - s.TrimStartSec)), 3),
            videoUrl = r.Status == ReelDraftStatus.Ready ? $"/api/reels/{r.Id}/video" : null,
            cueSheetUrl = r.Status == ReelDraftStatus.Ready ? $"/api/reels/{r.Id}/cue-sheet" : null,
            r.CreatedAt,
            r.UpdatedAt,
            slots = orderedSlots.Select(s => new
            {
                s.Id,
                s.OrderIndex,
                s.OutputClipId,
                shotArchetype = s.ShotArchetype.ToString(),
                s.TrimStartSec,
                s.TrimEndSec,
                s.VisualCueOverride,
                s.SellingPointIndex,
                clip = s.OutputClip is null ? null : new
                {
                    s.OutputClip.Id,
                    s.OutputClip.Prompt,
                    s.OutputClip.DurationMs,
                    s.OutputClip.Width,
                    s.OutputClip.Height,
                    status = s.OutputClip.Status.ToString(),
                    upscaleStatus = s.OutputClip.UpscaleStatus.ToString(),
                    s.OutputClip.UpscaledWidth,
                    s.OutputClip.UpscaledHeight,
                    videoUrl = $"/api/clips/{s.OutputClip.Id}/video",
                    posterUrl = $"/api/clips/{s.OutputClip.Id}/poster"
                }
            })
        };
    }

    private static int StatusRank(ClipStatus status) => status switch
    {
        ClipStatus.Approved => 3,
        ClipStatus.Starred => 2,
        ClipStatus.Inbox => 1,
        _ => 0
    };
}
