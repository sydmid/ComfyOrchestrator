using ComfyOrchestrator.Application.Abstractions.Events;
using ComfyOrchestrator.Application.Abstractions.Server;
using Microsoft.AspNetCore.SignalR;

namespace ComfyOrchestrator.Api.Features.Hub;

public sealed class StudioHubNotifier(IHubContext<StudioHub> hub) : IStudioEventBus
{
    private long _seq;

    public long NextSeq() => Interlocked.Increment(ref _seq);

    public Task PublishServerStatusAsync(ServerStatusEvent ev, CancellationToken ct = default)
        => hub.Clients.All.SendAsync("ServerStatus", ev, ct);

    public Task PublishQueueStateAsync(QueueStateEvent ev, CancellationToken ct = default)
        => hub.Clients.All.SendAsync("QueueState", ev, ct);

    public Task PublishJobChangedAsync(JobChangedEvent ev, CancellationToken ct = default)
        => hub.Clients.All.SendAsync("JobChanged", ev, ct);

    public Task PublishJobProgressAsync(JobProgressEvent ev, CancellationToken ct = default)
        => hub.Clients.All.SendAsync("JobProgress", ev, ct);

    public Task PublishQueueReorderedAsync(QueueReorderedEvent ev, CancellationToken ct = default)
        => hub.Clients.All.SendAsync("QueueReordered", ev, ct);

    public Task PublishClipReadyAsync(ClipReadyEvent ev, CancellationToken ct = default)
        => hub.Clients.All.SendAsync("ClipReady", ev, ct);

    public Task PublishAlertAsync(StudioAlertEvent ev, CancellationToken ct = default)
        => hub.Clients.All.SendAsync("Alert", ev, ct);

    public Task PublishReelAssembledAsync(ReelAssembledEvent ev, CancellationToken ct = default)
        => hub.Clients.All.SendAsync("ReelAssembled", ev, ct);

    public Task PublishReelAssemblyFailedAsync(ReelAssemblyFailedEvent ev, CancellationToken ct = default)
        => hub.Clients.All.SendAsync("ReelAssemblyFailed", ev, ct);

    public Task PublishClipUpscaledAsync(ClipUpscaledEvent ev, CancellationToken ct = default)
        => hub.Clients.All.SendAsync("ClipUpscaled", ev, ct);

    public Task PublishFilmSequenceAssembledAsync(FilmSequenceAssembledEvent ev, CancellationToken ct = default)
        => hub.Clients.All.SendAsync("FilmSequenceAssembled", ev, ct);

    public Task PublishFilmSequenceAssemblyFailedAsync(FilmSequenceAssemblyFailedEvent ev, CancellationToken ct = default)
        => hub.Clients.All.SendAsync("FilmSequenceAssemblyFailed", ev, ct);

    public Task PublishPipelineRunChangedAsync(PipelineRunChangedEvent ev, CancellationToken ct = default)
        => hub.Clients.All.SendAsync("PipelineRunChanged", ev, ct);

    public Task PublishPipelineNodeChangedAsync(PipelineNodeChangedEvent ev, CancellationToken ct = default)
        => hub.Clients.All.SendAsync("PipelineNodeChanged", ev, ct);
}

public sealed class StudioHub(IServerStatusMonitor statusMonitor) : Microsoft.AspNetCore.SignalR.Hub
{
    public object RequestSnapshot() => new
    {
        server = statusMonitor.Current
    };
}
