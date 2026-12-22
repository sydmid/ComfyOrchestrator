using System.Text.Json;
using System.Text.Json.Nodes;
using ComfyOrchestrator.Application.Abstractions.Events;
using ComfyOrchestrator.Application.Abstractions.Persistence;
using ComfyOrchestrator.Application.Abstractions.Queue;
using ComfyOrchestrator.Application.Abstractions.Storage;
using ComfyOrchestrator.Application.Abstractions.Taxonomies;
using ComfyOrchestrator.Application.Common;
using ComfyOrchestrator.Application.Features.Queue;
using ComfyOrchestrator.Application.Features.Templates;
using ComfyOrchestrator.Application.Options;
using ComfyOrchestrator.Domain.Entities;
using ComfyOrchestrator.Domain.Enums;
using ComfyOrchestrator.Domain.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ComfyOrchestrator.Application.Features.Jobs;

public sealed class JobService(
    IStudioDbContext db,
    IQueueWakeupSignal wakeup,
    IStudioEventBus bus,
    IOptions<QueueOptions> queueOpts,
    IBlobStorage blobStorage,
    ITaxonomyRegistry taxonomy,
    TimeProvider timeProvider)
{
    public async Task<Result<JobSummaryDto>> CreateAsync(CreateJobRequest req, CancellationToken ct = default)
    {
        var tpl = await db.WorkflowTemplates.AsNoTracking().FirstOrDefaultAsync(t => t.Id == req.TemplateId, ct);
        if (tpl is null) return Result<JobSummaryDto>.NotFound("Template not found.");

        var projectId = req.ProjectId ?? StudioDefaults.DefaultProjectId;
        var desc = JsonSerializer.Deserialize<WorkflowTemplateDescriptor>(tpl.DescriptorJson, TemplateJsonOptions.Default)!;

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
                        return Result<JobSummaryDto>.Validation($"Asset {aid} not found.");
                }
                mediaRefs[role] = ids.Select(id =>
                {
                    var asset = assets[id];
                    var ext = Path.GetExtension(asset.StoragePath);
                    if (string.IsNullOrWhiteSpace(ext))
                    {
                        ext = asset.MediaType switch
                        {
                            MediaType.Video => ".mp4",
                            MediaType.Audio => ".wav",
                            _ => ".png"
                        };
                    }
                    return $"{id:N}{ext}";
                }).ToList();
            }
        }

        try
        {
            TemplateBinder.Bind(JsonNode.Parse(tpl.WorkflowJson)!.AsObject(), desc, resolvedParams, mediaRefs);
        }
        catch (TemplateBindException ex)
        {
            return Result<JobSummaryDto>.Validation(ex.Message);
        }

        string? parsedArchetype = null;
        if (!string.IsNullOrWhiteSpace(req.ShotArchetype))
        {
            var arch = taxonomy.ResolveCode(TaxonomyGroups.ShotArchetype, req.ShotArchetype);
            if (arch is null)
                return Result<JobSummaryDto>.Validation($"Invalid ShotArchetype '{req.ShotArchetype}'.");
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

        return Result<JobSummaryDto>.Ok(QueueService.ToJobSummaryDto(job));
    }

    public async Task<Result<JobDetailResponse>> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        var job = await db.Jobs.AsNoTracking()
            .Include(j => j.Template)
            .Include(j => j.Assets)
            .Include(j => j.Runs)
            .FirstOrDefaultAsync(j => j.Id == id, ct);

        if (job is null) return Result<JobDetailResponse>.NotFound("");

        return Result<JobDetailResponse>.Ok(new JobDetailResponse(
            job.Id,
            job.ProjectId,
            job.BatchId,
            job.TemplateId,
            job.Template?.Key,
            job.Label,
            JsonNode.Parse(job.ParamsJson),
            job.State.ToString(),
            job.QueueOrder,
            job.AttemptCount,
            job.MaxAttempts,
            job.CancelRequested,
            job.ParentClipId,
            job.FailureKind?.ToString(),
            job.LastError,
            job.CreatedAt,
            job.UpdatedAt,
            job.StartedAt,
            job.CompletedAt,
            job.Assets.Select(a => new JobDetailAssetDto(a.Role, a.Ordinal, a.AssetId)).ToList(),
            job.Runs.OrderBy(r => r.AttemptNo).Select(r => new JobDetailRunDto(
                r.Id,
                r.AttemptNo,
                r.PromptId,
                r.State.ToString(),
                r.SubmittedAt,
                r.StartedAt,
                r.FinishedAt,
                r.QueueWaitMs,
                r.ExecMs,
                r.ErrorType,
                r.ErrorMessage,
                r.NodeErrorsJson,
                r.FreeCalled)).ToList()));
    }

    public async Task<Result<CancelJobResponse>> CancelAsync(Guid id, CancellationToken ct = default)
    {
        var job = await db.Jobs.FirstOrDefaultAsync(j => j.Id == id, ct);
        if (job is null) return Result<CancelJobResponse>.NotFound("");
        if (JobStateMachine.IsTerminal(job.State))
            return Result<CancelJobResponse>.Conflict($"Job is already {job.State}.");

        if (job.State == JobState.Pending)
        {
            JobStateMachine.Transition(job, JobState.Cancelled, timeProvider);
            await db.SaveChangesAsync(ct);
            await bus.PublishJobChangedAsync(new JobChangedEvent(
                bus.NextSeq(), job.Id, job.BatchId, job.State.ToString(), job.AttemptCount, null, null, job.QueueOrder), ct);
            if (job.SourceClipIdForUpscale is Guid clipId)
                await UpscaleCancellationHelper.ResetCancelledUpscaleAsync(db, bus, blobStorage, clipId, ct);
        }
        else
        {
            job.CancelRequested = true;
            job.UpdatedAt = timeProvider.GetUtcNow();
            await db.SaveChangesAsync(ct);
        }

        return Result<CancelJobResponse>.Ok(new CancelJobResponse(job.Id, job.State.ToString(), job.CancelRequested));
    }

    public async Task<Result<RetryJobResponse>> RetryAsync(Guid id, CancellationToken ct = default)
    {
        var job = await db.Jobs.FirstOrDefaultAsync(j => j.Id == id, ct);
        if (job is null) return Result<RetryJobResponse>.NotFound("");
        if (job.State != JobState.Failed && job.State != JobState.Cancelled)
            return Result<RetryJobResponse>.Conflict($"Cannot retry job in state {job.State}.");

        var maxOrder = await db.Jobs.MaxAsync(j => (long?)j.QueueOrder, ct) ?? 0L;
        RequeueJob(job, maxOrder + 1024L, timeProvider);
        await db.SaveChangesAsync(ct);

        wakeup.Wake();
        await bus.PublishJobChangedAsync(new JobChangedEvent(
            bus.NextSeq(), job.Id, job.BatchId, job.State.ToString(), job.AttemptCount, null, null, job.QueueOrder), ct);

        return Result<RetryJobResponse>.Ok(new RetryJobResponse(job.Id, job.State.ToString()));
    }

    public async Task<Result<RetryFailedJobsResponse>> RetryFailedAsync(RetryFailedJobsRequest req, CancellationToken ct = default)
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
                return Result<RetryFailedJobsResponse>.Validation("Invalid BatchId format.");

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

        return Result<RetryFailedJobsResponse>.Ok(new RetryFailedJobsResponse(retried.Count, skipped.Count, retried, skipped));
    }

    public async Task<Result> DeleteAsync(Guid id, CancellationToken ct = default)
    {
        var job = await db.Jobs.FirstOrDefaultAsync(j => j.Id == id, ct);
        if (job is null) return Result.NotFound("");
        if (JobStateMachine.IsActiveState(job.State) || job.State == JobState.Ingesting)
            return Result.Conflict("Cannot delete an active job; cancel it first.");

        var hasClips = await db.OutputClips.AnyAsync(c => c.JobId == id, ct);
        if (hasClips)
            return Result.Conflict("Cannot delete job that has output clips.");

        db.Jobs.Remove(job);
        await db.SaveChangesAsync(ct);
        return Result.Ok();
    }

    public static void RequeueJob(Job job, long queueOrder, TimeProvider timeProvider)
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
}
