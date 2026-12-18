using System.Text.Json.Nodes;
using ComfyOrchestrator.Infrastructure.Persistence;
using ComfyOrchestrator.Infrastructure.Queue;
using ComfyOrchestrator.Application.Abstractions.Events;
using ComfyOrchestrator.Domain.Entities;
using ComfyOrchestrator.Domain.Enums;
using ComfyOrchestrator.Domain.Services;
using Microsoft.EntityFrameworkCore;

namespace ComfyOrchestrator.Api.Features.Queue;

public sealed record ReorderQueueRequest(Guid JobId, Guid? BeforeJobId, Guid? AfterJobId);

public static class QueueEndpoints
{
    public static IEndpointRouteBuilder MapQueueEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/queue");

        group.MapGet("/", async (
            StudioDbContext db,
            string? state,
            Guid? batchId,
            int? limit,
            CancellationToken ct) =>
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

            return Results.Ok(new
            {
                paused = string.Equals(pausedSetting?.Value, "true", StringComparison.OrdinalIgnoreCase),
                pausedReason = reasonSetting?.Value,
                items = items.Select(ToJobSummaryDto)
            });
        });

        group.MapPost("/pause", async (StudioDbContext db, IStudioEventBus bus, CancellationToken ct) =>
        {
            await UpsertSettingAsync(db, "queue.paused", "true", ct);
            await UpsertSettingAsync(db, "queue.pausedReason", "Paused by user", ct);
            await db.SaveChangesAsync(ct);

            await BroadcastQueueStateAsync(db, bus, true, "Paused by user", ct);
            return Results.Ok(new { paused = true });
        });

        group.MapPost("/resume", async (StudioDbContext db, QueueWakeupSignal wakeup, IStudioEventBus bus, CancellationToken ct) =>
        {
            await UpsertSettingAsync(db, "queue.paused", "false", ct);
            await UpsertSettingAsync(db, "queue.pausedReason", "", ct);
            await db.SaveChangesAsync(ct);

            wakeup.Wake();
            await BroadcastQueueStateAsync(db, bus, false, null, ct);
            return Results.Ok(new { paused = false });
        });

        group.MapPost("/reorder", async (ReorderQueueRequest req, StudioDbContext db, IStudioEventBus bus, CancellationToken ct) =>
        {
            var job = await db.Jobs.FirstOrDefaultAsync(j => j.Id == req.JobId && j.State == JobState.Pending, ct);
            if (job is null) return Results.NotFound(new { error = "Pending job not found." });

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
                // Rebalance gap keys cleanly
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
            return Results.Ok(new { orderedPendingIds = orderedIds });
        });

        group.MapPost("/clear-pending", async (StudioDbContext db, TimeProvider timeProvider, IStudioEventBus bus, CancellationToken ct) =>
        {
            var pending = await db.Jobs.Where(j => j.State == JobState.Pending).ToListAsync(ct);
            foreach (var j in pending)
                JobStateMachine.Transition(j, JobState.Cancelled, timeProvider);
            await db.SaveChangesAsync(ct);

            await BroadcastQueueStateAsync(db, bus, false, null, ct);
            return Results.Ok(new { cancelled = pending.Count });
        });

        return app;
    }

    internal static object ToJobSummaryDto(Job j)
    {
        JsonObject? p = null;
        try { p = JsonNode.Parse(j.ParamsJson)?.AsObject(); } catch { /* ignore */ }
        return new
        {
            j.Id,
            j.ProjectId,
            j.BatchId,
            j.TemplateId,
            templateKey = j.Template?.Key,
            templateName = j.Template?.DisplayName,
            j.Label,
            prompt = p?["prompt"]?.GetValue<string>(),
            seed = p?["seed"]?.GetValue<long?>(),
            state = j.State.ToString(),
            j.QueueOrder,
            j.AttemptCount,
            j.MaxAttempts,
            j.CancelRequested,
            j.ParentClipId,
            failureKind = j.FailureKind?.ToString(),
            j.LastError,
            j.CreatedAt,
            j.StartedAt,
            j.CompletedAt,
            assets = j.Assets.Select(a => new { a.Role, a.Ordinal, a.AssetId, thumbUrl = a.Asset?.ThumbPath != null ? $"/api/assets/{a.AssetId}/thumb" : null })
        };
    }

    private static async Task UpsertSettingAsync(StudioDbContext db, string key, string value, CancellationToken ct)
    {
        var s = await db.Settings.FindAsync([key], ct);
        if (s is null) db.Settings.Add(new Setting { Key = key, Value = value });
        else s.Value = value;
    }

    private static async Task BroadcastQueueStateAsync(StudioDbContext db, IStudioEventBus bus, bool paused, string? reason, CancellationToken ct)
    {
        var pending = await db.Jobs.CountAsync(j => j.State == JobState.Pending, ct);
        var active = await db.Jobs.CountAsync(j =>
            j.State == JobState.PreparingAssets || j.State == JobState.Submitted || j.State == JobState.Running || j.State == JobState.Ingesting, ct);
        var failed = await db.Jobs.CountAsync(j => j.State == JobState.Failed, ct);
        await bus.PublishQueueStateAsync(new QueueStateEvent(bus.NextSeq(), paused, reason, pending, active, failed), ct);
    }
}
