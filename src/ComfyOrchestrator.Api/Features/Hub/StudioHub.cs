using Microsoft.AspNetCore.SignalR;

namespace ComfyOrchestrator.Api.Features.Hub;

public sealed record ServerStatusEvent(
    long Seq,
    string State,
    int? LatencyMs,
    long? VramTotal,
    long? VramFree,
    string? ComfyVersion,
    string Mode,
    DateTimeOffset Ts);

public sealed record QueueStateEvent(
    long Seq,
    bool Paused,
    string? Reason,
    int Pending,
    int Active,
    int FailedRecent);

public sealed record JobChangedEvent(
    long Seq,
    Guid JobId,
    Guid? BatchId,
    string State,
    int Attempt,
    string? FailureKind,
    string? Error,
    long QueueOrder);

public sealed record JobProgressEvent(
    long Seq,
    Guid JobId,
    Guid RunId,
    string? Node,
    int Step,
    int MaxStep,
    double OverallPct,
    double? EtaSec);

public sealed record QueueReorderedEvent(long Seq, IReadOnlyList<Guid> OrderedPendingIds);
public sealed record ClipReadyEvent(long Seq, Guid ClipId, Guid JobId, string PosterUrl);
public sealed record StudioAlertEvent(long Seq, string Level, string Code, string Message);
public sealed record ReelAssembledEvent(long Seq, Guid ReelId, Guid MaterialKitId, string Status, double? ActualDurationSec, string? VideoUrl);
public sealed record ReelAssemblyFailedEvent(long Seq, Guid ReelId, Guid MaterialKitId, string Error);
public sealed record ClipUpscaledEvent(long Seq, Guid ClipId, string UpscaleStatus, int? UpscaledWidth, int? UpscaledHeight, string? Error);
public sealed record FilmSequenceAssembledEvent(long Seq, Guid SequenceId, string Status, double? ActualDurationSec, string? VideoUrl);
public sealed record FilmSequenceAssemblyFailedEvent(long Seq, Guid SequenceId, string Error);

public interface IStudioEventBus
{
    long NextSeq();
    Task PublishServerStatusAsync(ServerStatusEvent ev, CancellationToken ct = default);
    Task PublishQueueStateAsync(QueueStateEvent ev, CancellationToken ct = default);
    Task PublishJobChangedAsync(JobChangedEvent ev, CancellationToken ct = default);
    Task PublishJobProgressAsync(JobProgressEvent ev, CancellationToken ct = default);
    Task PublishQueueReorderedAsync(QueueReorderedEvent ev, CancellationToken ct = default);
    Task PublishClipReadyAsync(ClipReadyEvent ev, CancellationToken ct = default);
    Task PublishAlertAsync(StudioAlertEvent ev, CancellationToken ct = default);
    Task PublishReelAssembledAsync(ReelAssembledEvent ev, CancellationToken ct = default);
    Task PublishReelAssemblyFailedAsync(ReelAssemblyFailedEvent ev, CancellationToken ct = default);
    Task PublishClipUpscaledAsync(ClipUpscaledEvent ev, CancellationToken ct = default);
    Task PublishFilmSequenceAssembledAsync(FilmSequenceAssembledEvent ev, CancellationToken ct = default);
    Task PublishFilmSequenceAssemblyFailedAsync(FilmSequenceAssemblyFailedEvent ev, CancellationToken ct = default);
}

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
}

public sealed class StudioHub(Server.ServerStatusMonitor statusMonitor) : Microsoft.AspNetCore.SignalR.Hub
{
    public object RequestSnapshot() => new
    {
        server = statusMonitor.Current
    };
}
