using System.Text.Json;
using ComfyOrchestrator.Application.Abstractions.Comfy;
using ComfyOrchestrator.Application.Abstractions.Events;
using ComfyOrchestrator.Application.Abstractions.Persistence;
using ComfyOrchestrator.Application.Abstractions.Server;
using ComfyOrchestrator.Application.Abstractions.Storage;
using ComfyOrchestrator.Application.Common;

namespace ComfyOrchestrator.Application.Features.Server;

public sealed class ServerService(
    IStudioDbContext db,
    IServerStatusMonitor monitor,
    IComfyGateway comfy,
    IBlobStorage blobStorage)
{
    private static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);

    public async Task<Result<ReadyzDto>> CheckReadyAsync(CancellationToken ct = default)
    {
        var canConnect = await db.Database.CanConnectAsync(ct);
        var storageReady = await blobStorage.CheckHealthAsync(ct);
        return canConnect && storageReady
            ? Result<ReadyzDto>.Ok(new ReadyzDto("ready", true, true))
            : Result<ReadyzDto>.Unavailable("Service not ready.");
    }

    public async Task<ServerStatusResponseDto> GetStatusAsync(CancellationToken ct = default)
    {
        var snap = monitor.Current;
        var pausedSetting = await db.Settings.FindAsync(["queue.paused"], ct);
        var reasonSetting = await db.Settings.FindAsync(["queue.pausedReason"], ct);
        var metaSetting = await db.Settings.FindAsync(["queue.pausedMetaJson"], ct);
        var paused = string.Equals(pausedSetting?.Value, "true", StringComparison.OrdinalIgnoreCase);

        QueuePauseDetailsDto? pauseDetails = null;
        if (paused && !string.IsNullOrWhiteSpace(metaSetting?.Value))
        {
            try { pauseDetails = JsonSerializer.Deserialize<QueuePauseDetailsDto>(metaSetting.Value, WebJson); }
            catch { /* ignore malformed metadata */ }
        }

        return new ServerStatusResponseDto(
            State: snap.State.ToString(),
            LatencyMs: snap.LatencyMs,
            VramTotal: snap.VramTotal,
            VramFree: snap.VramFree,
            ComfyVersion: snap.ComfyVersion,
            Mode: snap.Mode,
            LastSeenAt: snap.LastSeenAt,
            LastError: snap.LastError,
            Capabilities: comfy.Capabilities,
            QueuePaused: paused,
            QueuePausedReason: reasonSetting?.Value,
            QueuePauseDetails: pauseDetails);
    }

    public async Task<FreeServerResponseDto> FreeMemoryAsync(CancellationToken ct = default)
    {
        await comfy.FreeAsync(unloadModels: true, freeMemory: true, ct);
        return new FreeServerResponseDto(true);
    }
}
