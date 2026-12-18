using System.Diagnostics;
using ComfyOrchestrator.Api.Features.Hub;
using ComfyOrchestrator.Api.Infrastructure.Persistence;
using ComfyOrchestrator.Comfy;
using ComfyOrchestrator.Domain.Entities;
using ComfyOrchestrator.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ComfyOrchestrator.Api.Features.Server;

public sealed record ServerStatusSnapshot(
    ServerConnectionState State,
    int? LatencyMs,
    long? VramTotal,
    long? VramFree,
    string? ComfyVersion,
    string Mode,
    DateTimeOffset? LastSeenAt,
    string? LastError);

public sealed class ServerStatusMonitor(IOptionsMonitor<ComfyUiOptions> comfyOptions)
{
    private readonly object _lock = new();
    private ServerStatusSnapshot _current = new(
        ServerConnectionState.Unknown,
        null,
        null,
        null,
        null,
        DetectMode(comfyOptions.CurrentValue.BaseUrl),
        null,
        null);

    public ServerStatusSnapshot Current
    {
        get { lock (_lock) return _current; }
    }

    public bool Update(ServerStatusSnapshot next)
    {
        lock (_lock)
        {
            var changed = _current.State != next.State;
            _current = next;
            return changed;
        }
    }

    public static string DetectMode(string baseUrl)
    {
        if (Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri) &&
            (uri.IsLoopback || uri.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase) || uri.Host == "127.0.0.1"))
        {
            return uri.Port == 8189 ? "MockLocal" : "CoLocated";
        }
        return "RemoteLan";
    }
}

public sealed class HeartbeatService(
    IComfyUiClient comfyClient,
    ServerStatusMonitor monitor,
    IStudioEventBus eventBus,
    IServiceScopeFactory scopeFactory,
    IOptionsMonitor<ComfyUiOptions> comfyOptions,
    TimeProvider timeProvider,
    ILogger<HeartbeatService> logger) : BackgroundService
{
    private int _consecutiveFailures;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await ProbeOnceAsync(stoppingToken);

        while (!stoppingToken.IsCancellationRequested)
        {
            var interval = TimeSpan.FromSeconds(Math.Max(1, comfyOptions.CurrentValue.HeartbeatSeconds));
            try
            {
                await Task.Delay(interval, timeProvider, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }

            await ProbeOnceAsync(stoppingToken);
        }
    }

    public async Task ProbeOnceAsync(CancellationToken ct = default)
    {
        var opts = comfyOptions.CurrentValue;
        var mode = ServerStatusMonitor.DetectMode(opts.BaseUrl);
        var now = timeProvider.GetUtcNow();
        var sw = Stopwatch.StartNew();

        try
        {
            var stats = await comfyClient.GetSystemStatsAsync(ct);
            sw.Stop();
            var latency = (int)sw.ElapsedMilliseconds;
            Interlocked.Exchange(ref _consecutiveFailures, 0);

            var primaryGpu = stats.Devices.FirstOrDefault();
            var vramTotal = primaryGpu?.VramTotal;
            var vramFree = primaryGpu?.VramFree;

            var nextState = ServerConnectionState.Connected;
            if (latency > 2000 || (vramTotal > 0 && vramFree.HasValue && (double)vramFree.Value / vramTotal.Value < 0.05))
                nextState = ServerConnectionState.Degraded;

            var prev = monitor.Current.State;
            var snapshot = new ServerStatusSnapshot(
                nextState,
                latency,
                vramTotal,
                vramFree,
                stats.ComfyUiVersion,
                mode,
                now,
                null);

            var stateChanged = monitor.Update(snapshot);
            if (stateChanged)
                await RecordConnectionEventAsync(nextState, $"Transition from {prev} to {nextState}", latency, now, ct);

            await eventBus.PublishServerStatusAsync(new ServerStatusEvent(
                eventBus.NextSeq(),
                nextState.ToString(),
                latency,
                vramTotal,
                vramFree,
                stats.ComfyUiVersion,
                mode,
                now), ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            sw.Stop();
            var fails = Interlocked.Increment(ref _consecutiveFailures);
            var prev = monitor.Current;
            var nextState = fails >= 2 || prev.State == ServerConnectionState.Unknown
                ? ServerConnectionState.Disconnected
                : ServerConnectionState.Degraded;

            var snapshot = new ServerStatusSnapshot(
                nextState,
                null,
                prev.VramTotal,
                prev.VramFree,
                prev.ComfyVersion,
                mode,
                prev.LastSeenAt,
                ex.Message);

            var stateChanged = monitor.Update(snapshot);
            if (stateChanged)
            {
                logger.LogWarning(ex, "ComfyUI server state changed to {State}", nextState);
                await RecordConnectionEventAsync(nextState, ex.Message, null, now, ct);
            }

            await eventBus.PublishServerStatusAsync(new ServerStatusEvent(
                eventBus.NextSeq(),
                nextState.ToString(),
                null,
                prev.VramTotal,
                prev.VramFree,
                prev.ComfyVersion,
                mode,
                now), ct);
        }
    }

    private async Task RecordConnectionEventAsync(
        ServerConnectionState state,
        string detail,
        int? latencyMs,
        DateTimeOffset at,
        CancellationToken ct)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<StudioDbContext>();
            db.ConnectionEvents.Add(new ConnectionEvent
            {
                Id = Guid.CreateVersion7(),
                At = at,
                State = state,
                Detail = detail.Length > 500 ? detail[..500] : detail,
                LatencyMs = latencyMs
            });
            await db.SaveChangesAsync(ct);

            // Ring-trim to last 1000 events
            var count = await db.ConnectionEvents.CountAsync(ct);
            if (count > 1000)
            {
                var toDelete = await db.ConnectionEvents
                    .OrderBy(e => e.At)
                    .Take(count - 1000)
                    .ToListAsync(ct);
                db.ConnectionEvents.RemoveRange(toDelete);
                await db.SaveChangesAsync(ct);
            }
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "Failed to persist ConnectionEvent");
        }
    }
}
