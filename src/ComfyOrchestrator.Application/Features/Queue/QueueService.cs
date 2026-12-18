using System.Text.Json.Nodes;
using ComfyOrchestrator.Application.Abstractions.Events;
using ComfyOrchestrator.Application.Abstractions.Persistence;
using ComfyOrchestrator.Application.Abstractions.Queue;
using ComfyOrchestrator.Application.Common;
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

        return new QueueListResponse(
            string.Equals(pausedSetting?.Value, "true", StringComparison.OrdinalIgnoreCase),
            reasonSetting?.Value,
            items.Select(ToJobSummaryDto).ToList());
    }

    public async Task<QueuePausedResponse> PauseAsync(CancellationToken ct = default)
    {
        await UpsertSettingAsync("queue.paused", "true", ct);
        await UpsertSettingAsync("queue.pausedReason", "Paused by user", ct);
        await db.SaveChangesAsync(ct);

        await BroadcastQueueStateAsync(true, "Paused by user", ct);
        return new QueuePausedResponse(true);
    }

    public async Task<QueuePausedResponse> ResumeAsync(CancellationToken ct = default)
    {
        await UpsertSettingAsync("queue.paused", "false", ct);
        await UpsertSettingAsync("queue.pausedReason", "", ct);
        await db.SaveChangesAsync(ct);

        wakeup.Wake();
        await BroadcastQueueStateAsync(false, null, ct);
        return new QueuePausedResponse(false);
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

        await BroadcastQueueStateAsync(false, null, ct);
        return new ClearPendingResponse(pending.Count);
    }

    public static JobSummaryDto ToJobSummaryDto(Job j)
    {
        JsonObject? p = null;
        try { p = JsonNode.Parse(j.ParamsJson)?.AsObject(); } catch { /* ignore */ }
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
                a.Asset?.ThumbPath != null ? $"/api/assets/{a.AssetId}/thumb" : null)).ToList());
    }

    private async Task UpsertSettingAsync(string key, string value, CancellationToken ct)
    {
        var s = await db.Settings.FindAsync([key], ct);
        if (s is null) db.Settings.Add(new Setting { Key = key, Value = value });
        else s.Value = value;
    }

    private async Task BroadcastQueueStateAsync(bool paused, string? reason, CancellationToken ct)
    {
        var pending = await db.Jobs.CountAsync(j => j.State == JobState.Pending, ct);
        var active = await db.Jobs.CountAsync(j =>
            j.State == JobState.PreparingAssets || j.State == JobState.Submitted || j.State == JobState.Running || j.State == JobState.Ingesting, ct);
        var failed = await db.Jobs.CountAsync(j => j.State == JobState.Failed, ct);
        await bus.PublishQueueStateAsync(new QueueStateEvent(bus.NextSeq(), paused, reason, pending, active, failed), ct);
    }
}
