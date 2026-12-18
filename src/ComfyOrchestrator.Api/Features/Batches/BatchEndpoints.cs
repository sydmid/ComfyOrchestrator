using ComfyOrchestrator.Api.Common;
using ComfyOrchestrator.Application.Features.Batches;
using ComfyOrchestrator.Domain.Services;

namespace ComfyOrchestrator.Api.Features.Batches;

public static class BatchEndpoints
{
    public static IEndpointRouteBuilder MapBatchEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/batches");

        group.MapPost("/preview", async (BatchMatrixRequest req, BatchService svc, CancellationToken ct) =>
            (await svc.PreviewAsync(req, ct)).ToHttpResult());

        group.MapPost("/", async (BatchMatrixRequest req, BatchService svc, CancellationToken ct) =>
            (await svc.CreateAsync(req, ct)).ToCreatedResult(b => $"/api/batches/{b.Id}"));

        group.MapGet("/{id:guid}", async (Guid id, BatchService svc, CancellationToken ct) =>
            (await svc.GetByIdAsync(id, ct)).ToHttpResult());

        group.MapPost("/{id:guid}/cancel", async (Guid id, BatchService svc, CancellationToken ct) =>
            Results.Ok(await svc.CancelAsync(id, ct)));

        return app;
    }
}
