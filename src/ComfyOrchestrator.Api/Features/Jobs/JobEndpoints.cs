using ComfyOrchestrator.Api.Common;
using ComfyOrchestrator.Application.Features.Jobs;

namespace ComfyOrchestrator.Api.Features.Jobs;

public static class JobEndpoints
{
    public static IEndpointRouteBuilder MapJobEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/jobs");

        group.MapPost("/", async (CreateJobRequest req, JobService svc, CancellationToken ct) =>
            (await svc.CreateAsync(req, ct)).ToCreatedResult(j => $"/api/jobs/{j.Id}"));

        group.MapGet("/{id:guid}", async (Guid id, JobService svc, CancellationToken ct) =>
            (await svc.GetByIdAsync(id, ct)).ToHttpResult());

        group.MapPost("/{id:guid}/cancel", async (Guid id, JobService svc, CancellationToken ct) =>
            (await svc.CancelAsync(id, ct)).ToHttpResult());

        group.MapPost("/{id:guid}/retry", async (Guid id, JobService svc, CancellationToken ct) =>
            (await svc.RetryAsync(id, ct)).ToHttpResult());

        group.MapPost("/retry-failed", async (RetryFailedJobsRequest req, JobService svc, CancellationToken ct) =>
            (await svc.RetryFailedAsync(req, ct)).ToHttpResult());

        group.MapDelete("/{id:guid}", async (Guid id, JobService svc, CancellationToken ct) =>
            (await svc.DeleteAsync(id, ct)).ToHttpResult());

        return app;
    }
}
