using ComfyOrchestrator.Api.Common;
using ComfyOrchestrator.Application.Features.Queue;

namespace ComfyOrchestrator.Api.Features.Queue;

public static class QueueEndpoints
{
    public static IEndpointRouteBuilder MapQueueEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/queue");

        group.MapGet("/", async (QueueService svc, string? state, Guid? batchId, int? limit, CancellationToken ct) =>
            Results.Ok(await svc.GetQueueAsync(state, batchId, limit, ct)));

        group.MapPost("/pause", async (QueueService svc, CancellationToken ct) =>
            Results.Ok(await svc.PauseAsync(ct)));

        group.MapPost("/resume", async (QueueService svc, CancellationToken ct) =>
            Results.Ok(await svc.ResumeAsync(ct)));

        group.MapPost("/retry-and-resume", async (RetryAndResumeRequest? req, QueueService svc, CancellationToken ct) =>
            Results.Ok(await svc.RetryAndResumeAsync(req, ct)));

        group.MapPost("/reorder", async (ReorderQueueRequest req, QueueService svc, CancellationToken ct) =>
            (await svc.ReorderAsync(req, ct)).ToHttpResult());

        group.MapPost("/clear-pending", async (QueueService svc, CancellationToken ct) =>
            Results.Ok(await svc.ClearPendingAsync(ct)));

        return app;
    }
}
