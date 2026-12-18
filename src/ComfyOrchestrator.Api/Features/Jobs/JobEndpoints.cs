using System.Text.Json;
using System.Text.Json.Nodes;
using ComfyOrchestrator.Api.Features.Hub;
using ComfyOrchestrator.Api.Features.Queue;
using ComfyOrchestrator.Api.Features.Templates;
using ComfyOrchestrator.Api.Infrastructure.Options;
using ComfyOrchestrator.Api.Infrastructure.Persistence;
using ComfyOrchestrator.Api.Infrastructure.Storage;
using ComfyOrchestrator.Domain.Entities;
using ComfyOrchestrator.Domain.Enums;
using ComfyOrchestrator.Domain.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ComfyOrchestrator.Api.Features.Jobs;

public sealed record CreateJobRequest(
    Guid TemplateId,
    Dictionary<string, JsonNode?> Params,
    Dictionary<string, List<Guid>>? Assets = null,
    Guid? ProjectId = null,
    string? Label = null,
    Guid? ParentClipId = null,
    Guid? MaterialKitId = null,
    string? ShotArchetype = null,
    string? VisualCueSummary = null,
    List<string>? PresetKeys = null,
    string? CameraMetaJson = null,
    Guid? SceneBoardId = null,
    Guid? LookbookSubjectId = null,
    string? ShotCode = null);

public sealed record RetryFailedJobsRequest(
    string? BatchId = null,
    IReadOnlyList<string>? JobIds = null,
    int Limit = 50);

public sealed record RetriedJobPair(Guid OriginalJobId, Guid NewJobId);

public sealed record SkippedRetryItem(string JobId, string Reason);

public sealed record RetryFailedJobsResponse(
    int RetriedCount,
    int SkippedCount,
    IReadOnlyList<RetriedJobPair> RetriedJobs,
    IReadOnlyList<SkippedRetryItem> Skipped);

public static class JobEndpoints
{
    public static IEndpointRouteBuilder MapJobEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/jobs");

        group.MapPost("/", async (
            CreateJobRequest req,
            StudioDbContext db,
            QueueWakeupSignal wakeup,
            IStudioEventBus bus,
            IOptions<QueueOptions> queueOpts,
            TimeProvider timeProvider,
            CancellationToken ct) =>
        {
            var tpl = await db.WorkflowTemplates.AsNoTracking().FirstOrDefaultAsync(t => t.Id == req.TemplateId, ct);
            if (tpl is null) return Results.NotFound(new { error = "Template not found." });

            var projectId = req.ProjectId ?? StorageInitializer.DefaultProjectId;
            var desc = JsonSerializer.Deserialize<WorkflowTemplateDescriptor>(tpl.DescriptorJson, TemplateJsonOptions.Default)!;

            // Materialise random seed at enqueue so it's permanently reproducible
            var resolvedParams = new Dictionary<string, JsonNode?>(StringComparer.Ordinal);
            foreach (var (k, v) in req.Params)
                resolvedParams[k] = v?.DeepClone();

            if (desc.Bindings.Any(b => b.Type == "seed"))
            {
                if (!resolvedParams.TryGetValue("seed", out var seedVal) ||
                    seedVal is null ||
                    (seedVal is JsonValue jv && jv.TryGetValue<string>(out var s) && s.Equals("random", StringComparison.OrdinalIgnoreCase)))
                {
                    resolvedParams["seed"] = JsonValue.Create(Random.Shared.NextInt64(1, 9_007_199_254_740_991L));
                }
            }

            // Validate template binding eagerly (dry-run) so invalid requests fail immediately
            var mediaRefs = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
            if (req.Assets is not null)
            {
                var allIds = req.Assets.Values.SelectMany(x => x).Distinct().ToList();
                var assets = await db.Assets.AsNoTracking()
                    .Where(a => allIds.Contains(a.Id) && a.DeletedAt == null)
                    .ToDictionaryAsync(a => a.Id, ct);

                foreach (var (role, ids) in req.Assets)
                {
                    foreach (var aid in ids)
                    {
                        if (!assets.ContainsKey(aid))
                            return Results.BadRequest(new { error = $"Asset {aid} not found." });
                    }
                    mediaRefs[role] = ids.Select(id => $"{id:N}.png").ToList();
                }
            }

            try
            {
                TemplateBinder.Bind(JsonNode.Parse(tpl.WorkflowJson)!.AsObject(), desc, resolvedParams, mediaRefs);
            }
            catch (TemplateBindException ex)
            {
                return Results.BadRequest(new { error = ex.Message });
            }

            ShotArchetype? parsedArchetype = null;
            if (!string.IsNullOrWhiteSpace(req.ShotArchetype))
            {
                if (!Enum.TryParse<ShotArchetype>(req.ShotArchetype, true, out var arch))
                    return Results.BadRequest(new { error = $"Invalid ShotArchetype '{req.ShotArchetype}'." });
                parsedArchetype = arch;
            }

            var maxOrder = await db.Jobs.MaxAsync(j => (long?)j.QueueOrder, ct) ?? 0L;
            var now = timeProvider.GetUtcNow();

            var job = new Job
            {
                Id = Guid.CreateVersion7(),
                ProjectId = projectId,
                TemplateId = tpl.Id,
                ParamsJson = JsonSerializer.Serialize(resolvedParams),
                Label = req.Label ?? (resolvedParams.GetValueOrDefault("prompt")?.ToString() is string pr
                    ? (pr.Length > 48 ? pr[..48] + "…" : pr)
                    : tpl.DisplayName),
                State = JobState.Pending,
                QueueOrder = maxOrder + 1024L,
                MaxAttempts = queueOpts.Value.MaxAttempts,
                ParentClipId = req.ParentClipId,
                MaterialKitId = req.MaterialKitId,
                ShotArchetype = parsedArchetype,
                VisualCueSummary = req.VisualCueSummary,
                PresetKeysJson = req.PresetKeys is { Count: > 0 } ? JsonSerializer.Serialize(req.PresetKeys) : null,
                CameraMetaJson = string.IsNullOrWhiteSpace(req.CameraMetaJson) ? null : req.CameraMetaJson,
                SceneBoardId = req.SceneBoardId,
                LookbookSubjectId = req.LookbookSubjectId,
                ShotCode = string.IsNullOrWhiteSpace(req.ShotCode) ? null : req.ShotCode.Trim(),
                CreatedAt = now,
                UpdatedAt = now
            };

            if (req.Assets is not null)
            {
                foreach (var (role, ids) in req.Assets)
                {
                    for (var i = 0; i < ids.Count; i++)
                    {
                        job.Assets.Add(new JobAsset
                        {
                            JobId = job.Id,
                            Role = role,
                            Ordinal = i,
                            AssetId = ids[i]
                        });
                    }
                }
            }

            db.Jobs.Add(job);
            await db.SaveChangesAsync(ct);

            wakeup.Wake();
            await bus.PublishJobChangedAsync(new JobChangedEvent(
                bus.NextSeq(), job.Id, job.BatchId, job.State.ToString(), job.AttemptCount, null, null, job.QueueOrder), ct);

            return Results.Created($"/api/jobs/{job.Id}", QueueEndpoints.ToJobSummaryDto(job));
        });

        group.MapGet("/{id:guid}", async (Guid id, StudioDbContext db, CancellationToken ct) =>
        {
            var job = await db.Jobs.AsNoTracking()
                .Include(j => j.Template)
                .Include(j => j.Assets)
                .Include(j => j.Runs)
                .FirstOrDefaultAsync(j => j.Id == id, ct);

            if (job is null) return Results.NotFound();

            return Results.Ok(new
            {
                job.Id,
                job.ProjectId,
                job.BatchId,
                job.TemplateId,
                templateKey = job.Template?.Key,
                job.Label,
                @params = JsonNode.Parse(job.ParamsJson),
                state = job.State.ToString(),
                job.QueueOrder,
                job.AttemptCount,
                job.MaxAttempts,
                job.CancelRequested,
                job.ParentClipId,
                failureKind = job.FailureKind?.ToString(),
                job.LastError,
                job.CreatedAt,
                job.UpdatedAt,
                job.StartedAt,
                job.CompletedAt,
                assets = job.Assets.Select(a => new { a.Role, a.Ordinal, a.AssetId }),
                runs = job.Runs.OrderBy(r => r.AttemptNo).Select(r => new
                {
                    r.Id,
                    r.AttemptNo,
                    r.PromptId,
                    state = r.State.ToString(),
                    r.SubmittedAt,
                    r.StartedAt,
                    r.FinishedAt,
                    r.QueueWaitMs,
                    r.ExecMs,
                    r.ErrorType,
                    r.ErrorMessage,
                    r.NodeErrorsJson,
                    r.FreeCalled
                })
            });
        });

        group.MapPost("/{id:guid}/cancel", async (
            Guid id,
            StudioDbContext db,
            TimeProvider timeProvider,
            IStudioEventBus bus,
            IOptions<StorageOptions> storageOptions,
            CancellationToken ct) =>
        {
            var job = await db.Jobs.FirstOrDefaultAsync(j => j.Id == id, ct);
            if (job is null) return Results.NotFound();
            if (JobStateMachine.IsTerminal(job.State))
                return Results.Conflict(new { error = $"Job is already {job.State}." });

            if (job.State == JobState.Pending)
            {
                JobStateMachine.Transition(job, JobState.Cancelled, timeProvider);
                await db.SaveChangesAsync(ct);
                await bus.PublishJobChangedAsync(new JobChangedEvent(
                    bus.NextSeq(), job.Id, job.BatchId, job.State.ToString(), job.AttemptCount, null, null, job.QueueOrder), ct);
                if (job.SourceClipIdForUpscale is Guid clipId)
                    await ResetCancelledUpscaleAsync(db, bus, Path.GetFullPath(storageOptions.Value.MediaRoot), clipId, ct);
            }
            else
            {
                job.CancelRequested = true;
                job.UpdatedAt = timeProvider.GetUtcNow();
                await db.SaveChangesAsync(ct);
            }

            return Results.Ok(new { id = job.Id, state = job.State.ToString(), cancelRequested = job.CancelRequested });
        });

        group.MapPost("/{id:guid}/retry", async (Guid id, StudioDbContext db, QueueWakeupSignal wakeup, TimeProvider timeProvider, IStudioEventBus bus, CancellationToken ct) =>
        {
            var job = await db.Jobs.FirstOrDefaultAsync(j => j.Id == id, ct);
            if (job is null) return Results.NotFound();
            if (job.State != JobState.Failed && job.State != JobState.Cancelled)
                return Results.Conflict(new { error = $"Cannot retry job in state {job.State}." });

            var maxOrder = await db.Jobs.MaxAsync(j => (long?)j.QueueOrder, ct) ?? 0L;
            RequeueJob(job, maxOrder + 1024L, timeProvider);
            await db.SaveChangesAsync(ct);

            wakeup.Wake();
            await bus.PublishJobChangedAsync(new JobChangedEvent(
                bus.NextSeq(), job.Id, job.BatchId, job.State.ToString(), job.AttemptCount, null, null, job.QueueOrder), ct);

            return Results.Ok(new { id = job.Id, state = job.State.ToString() });
        });

        group.MapPost("/retry-failed", async (
            RetryFailedJobsRequest req,
            StudioDbContext db,
            QueueWakeupSignal wakeup,
            TimeProvider timeProvider,
            IStudioEventBus bus,
            CancellationToken ct) =>
        {
            var limit = Math.Clamp(req.Limit, 1, 100);
            var retried = new List<RetriedJobPair>();
            var skipped = new List<SkippedRetryItem>();

            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var maxOrder = await db.Jobs.MaxAsync(j => (long?)j.QueueOrder, ct) ?? 0L;

            if (req.JobIds is { Count: > 0 })
            {
                var distinctIds = req.JobIds
                    .Where(s => !string.IsNullOrWhiteSpace(s))
                    .Select(s => s.Trim())
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();

                var parsedMap = new Dictionary<string, Guid>(StringComparer.OrdinalIgnoreCase);
                foreach (var rawId in distinctIds)
                {
                    if (Guid.TryParse(rawId, out var g))
                        parsedMap[rawId] = g;
                    else
                        skipped.Add(new SkippedRetryItem(rawId, "Invalid job ID format."));
                }

                var guidList = parsedMap.Values.Distinct().ToList();
                var jobsById = await db.Jobs
                    .Where(j => guidList.Contains(j.Id))
                    .ToDictionaryAsync(j => j.Id, ct);

                foreach (var rawId in distinctIds)
                {
                    if (!parsedMap.TryGetValue(rawId, out var gid)) continue;
                    if (!jobsById.TryGetValue(gid, out var job))
                    {
                        skipped.Add(new SkippedRetryItem(rawId, "Job not found."));
                        continue;
                    }
                    if (job.State != JobState.Failed)
                    {
                        skipped.Add(new SkippedRetryItem(rawId, $"Job is in state {job.State}, not Failed."));
                        continue;
                    }

                    maxOrder += 1024L;
                    RequeueJob(job, maxOrder, timeProvider);
                    retried.Add(new RetriedJobPair(job.Id, job.Id));
                }
            }
            else if (!string.IsNullOrWhiteSpace(req.BatchId))
            {
                if (!Guid.TryParse(req.BatchId.Trim(), out var batchGuid))
                    return Results.BadRequest(new { error = "Invalid BatchId format." });

                var batchJobs = await db.Jobs
                    .Where(j => j.State == JobState.Failed && j.BatchId == batchGuid)
                    .OrderBy(j => j.QueueOrder)
                    .ThenBy(j => j.CreatedAt)
                    .Take(limit)
                    .ToListAsync(ct);

                foreach (var job in batchJobs)
                {
                    maxOrder += 1024L;
                    RequeueJob(job, maxOrder, timeProvider);
                    retried.Add(new RetriedJobPair(job.Id, job.Id));
                }
            }
            else
            {
                var recentFailed = await db.Jobs
                    .Where(j => j.State == JobState.Failed)
                    .OrderByDescending(j => j.CompletedAt ?? j.UpdatedAt)
                    .ThenByDescending(j => j.CreatedAt)
                    .Take(limit)
                    .ToListAsync(ct);

                foreach (var job in recentFailed)
                {
                    maxOrder += 1024L;
                    RequeueJob(job, maxOrder, timeProvider);
                    retried.Add(new RetriedJobPair(job.Id, job.Id));
                }
            }

            if (retried.Count > 0)
                await db.SaveChangesAsync(ct);

            await tx.CommitAsync(ct);

            if (retried.Count > 0)
            {
                await bus.PublishQueueReorderedAsync(new QueueReorderedEvent(bus.NextSeq(), []), ct);
                wakeup.Wake();
            }

            return Results.Ok(new RetryFailedJobsResponse(retried.Count, skipped.Count, retried, skipped));
        });

        group.MapDelete("/{id:guid}", async (Guid id, StudioDbContext db, CancellationToken ct) =>
        {
            var job = await db.Jobs.FirstOrDefaultAsync(j => j.Id == id, ct);
            if (job is null) return Results.NotFound();
            if (JobStateMachine.IsActiveState(job.State) || job.State == JobState.Ingesting)
                return Results.Conflict(new { error = "Cannot delete an active job; cancel it first." });

            var hasClips = await db.OutputClips.AnyAsync(c => c.JobId == id, ct);
            if (hasClips)
                return Results.Conflict(new { error = "Cannot delete job that has output clips." });

            db.Jobs.Remove(job);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        return app;
    }

    internal static void RequeueJob(Job job, long queueOrder, TimeProvider timeProvider)
    {
        if (job.State == JobState.Cancelled)
        {
            job.State = JobState.Pending;
            job.UpdatedAt = timeProvider.GetUtcNow();
            job.CompletedAt = null;
            job.CancelRequested = false;
        }
        else
        {
            JobStateMachine.Transition(job, JobState.Pending, timeProvider);
        }

        job.MaxAttempts = Math.Max(job.MaxAttempts, job.AttemptCount + 1);
        job.QueueOrder = queueOrder;
    }

    internal static async Task ResetCancelledUpscaleAsync(
        StudioDbContext db,
        IStudioEventBus bus,
        string mediaRoot,
        Guid clipId,
        CancellationToken ct)
    {
        var clip = await db.OutputClips.FirstOrDefaultAsync(c => c.Id == clipId, ct);
        if (clip is null) return;

        var hasValidUpscaled = !string.IsNullOrWhiteSpace(clip.UpscaledFilePath)
            && File.Exists(Path.Combine(mediaRoot, clip.UpscaledFilePath));
        clip.UpscaleStatus = hasValidUpscaled ? ClipUpscaleStatus.Ready : ClipUpscaleStatus.None;
        clip.UpscaleJobId = null;
        await db.SaveChangesAsync(ct);

        await bus.PublishClipUpscaledAsync(new ClipUpscaledEvent(
            bus.NextSeq(),
            clip.Id,
            clip.UpscaleStatus.ToString(),
            hasValidUpscaled ? clip.UpscaledWidth : null,
            hasValidUpscaled ? clip.UpscaledHeight : null,
            null), ct);
    }
}
