using System.Text.Json;
using System.Text.Json.Nodes;
using ComfyOrchestrator.Application.Abstractions.Events;
using ComfyOrchestrator.Application.Abstractions.Persistence;
using ComfyOrchestrator.Application.Abstractions.Queue;
using ComfyOrchestrator.Application.Common;
using ComfyOrchestrator.Application.Features.Jobs;
using ComfyOrchestrator.Domain.Entities;
using ComfyOrchestrator.Domain.Enums;
using ComfyOrchestrator.Domain.Services;
using Microsoft.EntityFrameworkCore;

namespace ComfyOrchestrator.Application.Features.Queue;

public sealed class QueueService(
    IStudioDbContext db,
    IQueueWakeupSignal wakeup,
    IStudioEventBus bus,
    TimeProvider timeProvider)
{
    private static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);

    public async Task<QueueListResponse> GetQueueAsync(
        string? state,
        Guid? batchId,
        int? limit,
        CancellationToken ct = default)
    {
        var take = Math.Clamp(limit ?? 200, 1, 500);
        var q = db.Jobs.AsNoTracking()
            .Include(j => j.Template)
            .Include(j => j.Assets).ThenInclude(ja => ja.Asset)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(state) && Enum.TryParse<JobState>(state, true, out var st))
            q = q.Where(j => j.State == st);

        if (batchId.HasValue)
            q = q.Where(j => j.BatchId == batchId.Value);

        var items = await q
            .OrderBy(j => j.State == JobState.Completed || j.State == JobState.Cancelled || j.State == JobState.Failed ? 1 : 0)
            .ThenBy(j => j.QueueOrder)
            .ThenByDescending(j => j.CreatedAt)
            .Take(take)
            .ToListAsync(ct);

        var pausedSetting = await db.Settings.FindAsync(["queue.paused"], ct);
        var reasonSetting = await db.Settings.FindAsync(["queue.pausedReason"], ct);
        var metaSetting = await db.Settings.FindAsync(["queue.pausedMetaJson"], ct);
        var isPaused = string.Equals(pausedSetting?.Value, "true", StringComparison.OrdinalIgnoreCase);

        QueuePauseDetailsDto? pauseDetails = null;
        if (isPaused && !string.IsNullOrWhiteSpace(metaSetting?.Value))
        {
            try { pauseDetails = JsonSerializer.Deserialize<QueuePauseDetailsDto>(metaSetting.Value, WebJson); }
            catch { /* ignore malformed metadata */ }
        }

        return new QueueListResponse(
            isPaused,
            reasonSetting?.Value,
            items.Select(ToJobSummaryDto).ToList(),
            pauseDetails);
    }

    public async Task<QueuePausedResponse> PauseAsync(CancellationToken ct = default)
    {
        await UpsertSettingAsync("queue.paused", "true", ct);
        await UpsertSettingAsync("queue.pausedReason", "Paused by user", ct);
        await UpsertSettingAsync("queue.pausedMetaJson", "", ct);
        await db.SaveChangesAsync(ct);

        await BroadcastQueueStateAsync(true, "Paused by user", null, ct);
        return new QueuePausedResponse(true);
    }

    public async Task<QueuePausedResponse> ResumeAsync(CancellationToken ct = default)
    {
        await UpsertSettingAsync("queue.paused", "false", ct);
        await UpsertSettingAsync("queue.pausedReason", "", ct);
        await UpsertSettingAsync("queue.pausedMetaJson", "", ct);
        await db.SaveChangesAsync(ct);

        wakeup.RequestFailureCounterReset();
        wakeup.Wake();
        await BroadcastQueueStateAsync(false, null, null, ct);
        return new QueuePausedResponse(false);
    }

    public async Task<RetryAndResumeResponse> RetryAndResumeAsync(RetryAndResumeRequest? req, CancellationToken ct = default)
    {
        var retriedIds = new List<Guid>();
        if (req?.RetryFailedJobs ?? true)
        {
            var failedQuery = db.Jobs.Include(j => j.Template).Where(j => j.State == JobState.Failed);
            if (req?.TemplateId is Guid tplId)
                failedQuery = failedQuery.Where(j => j.TemplateId == tplId);

            var failedJobs = await failedQuery.OrderBy(j => j.QueueOrder).Take(100).ToListAsync(ct);
            if (failedJobs.Count > 0)
            {
                var inactiveKeys = failedJobs
                    .Where(j => j.Template is { IsActive: false })
                    .Select(j => j.Template!.Key)
                    .Distinct(StringComparer.Ordinal)
                    .ToList();

                var activeReplacements = inactiveKeys.Count > 0
                    ? await db.WorkflowTemplates.AsNoTracking()
                        .Where(t => t.IsActive && inactiveKeys.Contains(t.Key))
                        .ToDictionaryAsync(t => t.Key, t => t.Id, ct)
                    : new Dictionary<string, Guid>();

                var maxOrder = await db.Jobs.MaxAsync(j => (long?)j.QueueOrder, ct) ?? 0L;
                foreach (var job in failedJobs)
                {
                    if (job.Template is { IsActive: false } oldTpl && activeReplacements.TryGetValue(oldTpl.Key, out var newTplId))
                        job.TemplateId = newTplId;

                    maxOrder += 1024L;
                    JobService.RequeueJob(job, maxOrder, timeProvider);
                    retriedIds.Add(job.Id);
                }
            }
        }

        await UpsertSettingAsync("queue.paused", "false", ct);
        await UpsertSettingAsync("queue.pausedReason", "", ct);
        await UpsertSettingAsync("queue.pausedMetaJson", "", ct);
        await db.SaveChangesAsync(ct);

        wakeup.RequestFailureCounterReset();
        wakeup.Wake();

        foreach (var jid in retriedIds)
        {
            var j = await db.Jobs.AsNoTracking().FirstOrDefaultAsync(x => x.Id == jid, ct);
            if (j is not null)
            {
                await bus.PublishJobChangedAsync(new JobChangedEvent(
                    bus.NextSeq(), j.Id, j.BatchId, j.State.ToString(), j.AttemptCount,
                    null, null, j.QueueOrder, j.SceneBoardId, j.ShotCode, j.Label), ct);
            }
        }

        await BroadcastQueueStateAsync(false, null, null, ct);
        return new RetryAndResumeResponse(false, retriedIds.Count, retriedIds);
    }

    public async Task<Result<QueueReorderedResponse>> ReorderAsync(ReorderQueueRequest req, CancellationToken ct = default)
    {
        var job = await db.Jobs.FirstOrDefaultAsync(j => j.Id == req.JobId && j.State == JobState.Pending, ct);
        if (job is null) return Result<QueueReorderedResponse>.NotFound("Pending job not found.");

        var pending = await db.Jobs
            .Where(j => j.State == JobState.Pending && j.Id != req.JobId)
            .OrderBy(j => j.QueueOrder)
            .ToListAsync(ct);

        int insertIdx = pending.Count;
        if (req.BeforeJobId.HasValue)
        {
            var idx = pending.FindIndex(j => j.Id == req.BeforeJobId.Value);
            if (idx >= 0) insertIdx = idx;
        }
        else if (req.AfterJobId.HasValue)
        {
            var idx = pending.FindIndex(j => j.Id == req.AfterJobId.Value);
            if (idx >= 0) insertIdx = idx + 1;
        }

        long prevOrder = insertIdx > 0 ? pending[insertIdx - 1].QueueOrder : 0;
        long nextOrder = insertIdx < pending.Count ? pending[insertIdx].QueueOrder : prevOrder + 2048;

        if (nextOrder - prevOrder < 2)
        {
            pending.Insert(insertIdx, job);
            for (var i = 0; i < pending.Count; i++)
                pending[i].QueueOrder = (i + 1L) * 1024L;
        }
        else
        {
            job.QueueOrder = prevOrder + (nextOrder - prevOrder) / 2;
            pending.Insert(insertIdx, job);
        }

        await db.SaveChangesAsync(ct);

        var orderedIds = pending.Select(p => p.Id).ToList();
        await bus.PublishQueueReorderedAsync(new QueueReorderedEvent(bus.NextSeq(), orderedIds), ct);
        return Result<QueueReorderedResponse>.Ok(new QueueReorderedResponse(orderedIds));
    }

    public async Task<ClearPendingResponse> ClearPendingAsync(CancellationToken ct = default)
    {
        var pending = await db.Jobs.Where(j => j.State == JobState.Pending).ToListAsync(ct);
        foreach (var j in pending)
            JobStateMachine.Transition(j, JobState.Cancelled, timeProvider);
        await db.SaveChangesAsync(ct);

        await BroadcastQueueStateAsync(false, null, null, ct);
        return new ClearPendingResponse(pending.Count);
    }

    public static JobSummaryDto ToJobSummaryDto(Job j)
    {
        JsonObject? p = null;
        try { p = JsonNode.Parse(j.ParamsJson)?.AsObject(); } catch { /* ignore */ }
        string[]? presetKeys = null;
        if (!string.IsNullOrWhiteSpace(j.PresetKeysJson))
        {
            try { presetKeys = JsonSerializer.Deserialize<string[]>(j.PresetKeysJson, WebJson); } catch { /* ignore */ }
        }
        return new JobSummaryDto(
            j.Id,
            j.ProjectId,
            j.BatchId,
            j.TemplateId,
            j.Template?.Key,
            j.Template?.DisplayName,
            j.Label,
            p?["prompt"]?.GetValue<string>(),
            p?["seed"]?.GetValue<long?>(),
            j.State.ToString(),
            j.QueueOrder,
            j.AttemptCount,
            j.MaxAttempts,
            j.CancelRequested,
            j.ParentClipId,
            j.FailureKind?.ToString(),
            j.LastError,
            j.CreatedAt,
            j.StartedAt,
            j.CompletedAt,
            j.Assets.Select(a => new JobSummaryAssetDto(
                a.Role,
                a.Ordinal,
                a.AssetId,
                a.Asset?.ThumbPath != null ? $"/api/assets/{a.AssetId}/thumb" : null)).ToList(),
            j.SceneBoardId,
            j.LookbookSubjectId,
            j.ShotCode,
            presetKeys);
    }

    private async Task UpsertSettingAsync(string key, string value, CancellationToken ct)
    {
        var s = await db.Settings.FindAsync([key], ct);
        if (s is null) db.Settings.Add(new Setting { Key = key, Value = value });
        else s.Value = value;
    }

    private async Task BroadcastQueueStateAsync(bool paused, string? reason, QueuePauseDetailsDto? pauseDetails, CancellationToken ct)
    {
        var pending = await db.Jobs.CountAsync(j => j.State == JobState.Pending, ct);
        var active = await db.Jobs.CountAsync(j =>
            j.State == JobState.PreparingAssets || j.State == JobState.Submitted || j.State == JobState.Running || j.State == JobState.Ingesting, ct);
        var failed = await db.Jobs.CountAsync(j => j.State == JobState.Failed, ct);
        await bus.PublishQueueStateAsync(new QueueStateEvent(bus.NextSeq(), paused, reason, pending, active, failed, pauseDetails), ct);
    }
}
