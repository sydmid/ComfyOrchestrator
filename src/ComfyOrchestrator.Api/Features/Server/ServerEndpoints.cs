using ComfyOrchestrator.Api.Common;
using ComfyOrchestrator.Application.Features.Server;

namespace ComfyOrchestrator.Api.Features.Server;

public static class ServerEndpoints
{
    public static IEndpointRouteBuilder MapServerEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api");

        group.MapGet("/healthz", () => Results.Ok(new { status = "ok" }));

        group.MapGet("/readyz", async (ServerService svc, CancellationToken ct) =>
            (await svc.CheckReadyAsync(ct)).ToHttpResult());

        group.MapGet("/server/status", async (ServerService svc, CancellationToken ct) =>
            Results.Ok(await svc.GetStatusAsync(ct)));

        group.MapPost("/server/free", async (ServerService svc, CancellationToken ct) =>
            Results.Ok(await svc.FreeMemoryAsync(ct)));

        return app;
    }
}
