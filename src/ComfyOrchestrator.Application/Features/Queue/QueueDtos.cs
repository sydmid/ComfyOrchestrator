using ComfyOrchestrator.Application.Abstractions.Events;

namespace ComfyOrchestrator.Application.Features.Queue;

public sealed record ReorderQueueRequest(Guid JobId, Guid? BeforeJobId, Guid? AfterJobId);

public sealed record RetryAndResumeRequest(bool RetryFailedJobs = true, Guid? TemplateId = null);

public sealed record RetryAndResumeResponse(bool Paused, int RetriedCount, IReadOnlyList<Guid> RetriedJobIds);

public sealed record JobSummaryAssetDto(
    string Role,
    int Ordinal,
    Guid AssetId,
    string? ThumbUrl);

public sealed record JobSummaryDto(
    Guid Id,
    Guid ProjectId,
    Guid? BatchId,
    Guid TemplateId,
    string? TemplateKey,
    string? TemplateName,
    string? Label,
    string? Prompt,
    long? Seed,
    string State,
    long QueueOrder,
    int AttemptCount,
    int MaxAttempts,
    bool CancelRequested,
    Guid? ParentClipId,
    string? FailureKind,
    string? LastError,
    DateTimeOffset CreatedAt,
    DateTimeOffset? StartedAt,
    DateTimeOffset? CompletedAt,
    IReadOnlyList<JobSummaryAssetDto> Assets,
    Guid? SceneBoardId = null,
    Guid? LookbookSubjectId = null,
    string? ShotCode = null,
    IReadOnlyList<string>? PresetKeys = null);

public sealed record QueueListResponse(
    bool Paused,
    string? PausedReason,
    IReadOnlyList<JobSummaryDto> Items,
    QueuePauseDetailsDto? PauseDetails = null);

public sealed record QueuePausedResponse(bool Paused);

public sealed record QueueReorderedResponse(IReadOnlyList<Guid> OrderedPendingIds);

public sealed record ClearPendingResponse(int Cancelled);
