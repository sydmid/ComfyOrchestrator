using ComfyOrchestrator.Api.Infrastructure.Persistence;
using ComfyOrchestrator.Comfy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ComfyOrchestrator.Api.Features.Server;

public static class ServerEndpoints
{
    public static IEndpointRouteBuilder MapServerEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api");

        group.MapGet("/healthz", () => Results.Ok(new { status = "ok" }));

        group.MapGet("/readyz", async (StudioDbContext db, IOptions<Infrastructure.Options.StorageOptions> storage, CancellationToken ct) =>
        {
            var canConnect = await db.Database.CanConnectAsync(ct);
            var rootExists = Directory.Exists(storage.Value.MediaRoot);
            return canConnect && rootExists
                ? Results.Ok(new { status = "ready", db = true, storage = true })
                : Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
        });

        group.MapGet("/server/status", async (
            ServerStatusMonitor monitor,
            StudioDbContext db,
            IOptionsMonitor<ComfyUiOptions> comfyOpts,
            CancellationToken ct) =>
        {
            var snap = monitor.Current;
            var pausedSetting = await db.Settings.FindAsync(["queue.paused"], ct);
            var reasonSetting = await db.Settings.FindAsync(["queue.pausedReason"], ct);
            var paused = string.Equals(pausedSetting?.Value, "true", StringComparison.OrdinalIgnoreCase);

            return Results.Ok(new
            {
                state = snap.State.ToString(),
                latencyMs = snap.LatencyMs,
                vramTotal = snap.VramTotal,
                vramFree = snap.VramFree,
                comfyVersion = snap.ComfyVersion,
                mode = snap.Mode,
                lastSeenAt = snap.LastSeenAt,
                lastError = snap.LastError,
                capabilities = comfyOpts.CurrentValue.Capabilities,
                queuePaused = paused,
                queuePausedReason = reasonSetting?.Value
            });
        });

        group.MapPost("/server/free", async (IComfyUiClient comfy, CancellationToken ct) =>
        {
            await comfy.FreeAsync(unloadModels: true, freeMemory: true, ct);
            return Results.Ok(new { freed = true });
        });

        return app;
    }
}
