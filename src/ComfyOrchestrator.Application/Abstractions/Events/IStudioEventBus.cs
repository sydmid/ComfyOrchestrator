namespace ComfyOrchestrator.Application.Abstractions.Events;

public sealed record ServerStatusEvent(
    long Seq,
    string State,
    int? LatencyMs,
    long? VramTotal,
    long? VramFree,
    string? ComfyVersion,
    string Mode,
    DateTimeOffset Ts);

public sealed record QueuePauseDetailsDto(
    Guid? FailedJobId,
    Guid? TemplateId,
    string? TemplateKey,
    Guid? SceneBoardId,
    string? ShotCode,
    string? FailureKind,
    string? LastError,
    int ConsecutiveFailures,
    DateTimeOffset PausedAtUtc);

public sealed record QueueStateEvent(
    long Seq,
    bool Paused,
    string? Reason,
    int Pending,
    int Active,
    int FailedRecent,
    QueuePauseDetailsDto? PauseDetails = null);

public sealed record JobChangedEvent(
    long Seq,
    Guid JobId,
    Guid? BatchId,
    string State,
    int Attempt,
    string? FailureKind,
    string? Error,
    long QueueOrder,
    Guid? SceneBoardId = null,
    string? ShotCode = null,
    string? Label = null);

public sealed record JobProgressEvent(
    long Seq,
    Guid JobId,
    Guid RunId,
    string? Node,
    int Step,
    int MaxStep,
    double OverallPct,
    double? EtaSec,
    Guid? SceneBoardId = null,
    string? ShotCode = null);

public sealed record QueueReorderedEvent(long Seq, IReadOnlyList<Guid> OrderedPendingIds);
public sealed record ClipReadyEvent(
    long Seq,
    Guid ClipId,
    Guid JobId,
    string PosterUrl,
    Guid? SceneBoardId = null,
    string? ShotCode = null,
    string? MediaType = null);
public sealed record StudioAlertEvent(long Seq, string Level, string Code, string Message);
public sealed record ReelAssembledEvent(long Seq, Guid ReelId, Guid MaterialKitId, string Status, double? ActualDurationSec, string? VideoUrl);
public sealed record ReelAssemblyFailedEvent(long Seq, Guid ReelId, Guid MaterialKitId, string Error);
public sealed record ClipUpscaledEvent(long Seq, Guid ClipId, string UpscaleStatus, int? UpscaledWidth, int? UpscaledHeight, string? Error);
public sealed record FilmSequenceAssembledEvent(long Seq, Guid SequenceId, string Status, double? ActualDurationSec, string? VideoUrl);
public sealed record FilmSequenceAssemblyFailedEvent(long Seq, Guid SequenceId, string Error);
public sealed record PipelineRunChangedEvent(long Seq, Guid RunId, Guid PipelineGraphId, string Status, string? ErrorSummary);
public sealed record PipelineNodeChangedEvent(
    long Seq,
    Guid RunId,
    string NodeId,
    string Status,
    double? ProgressPct,
    Guid? JobId,
    Guid? OutputAssetId,
    Guid? OutputClipId,
    string? PreviewUrl,
    string? Error);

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
    Task PublishPipelineRunChangedAsync(PipelineRunChangedEvent ev, CancellationToken ct = default);
    Task PublishPipelineNodeChangedAsync(PipelineNodeChangedEvent ev, CancellationToken ct = default);
}
