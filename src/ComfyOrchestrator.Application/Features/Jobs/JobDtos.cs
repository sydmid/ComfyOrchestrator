using System.Text.Json.Nodes;

namespace ComfyOrchestrator.Application.Features.Jobs;

public sealed record CreateJobRequest(
    Guid TemplateId,
    Dictionary<string, JsonNode?> Params,
    Dictionary<string, List<Guid>>? Assets = null,
    Guid? ProjectId = null,
    string? Label = null,
    Guid? ParentClipId = null,
    Guid? MaterialKitId = null,
    string? ShotArchetype = null,
    string? VisualCueSummary = null,
    List<string>? PresetKeys = null,
    string? CameraMetaJson = null,
    Guid? SceneBoardId = null,
    Guid? LookbookSubjectId = null,
    string? ShotCode = null);

public sealed record RetryFailedJobsRequest(
    string? BatchId = null,
    IReadOnlyList<string>? JobIds = null,
    int Limit = 50);

public sealed record RetriedJobPair(Guid OriginalJobId, Guid NewJobId);

public sealed record SkippedRetryItem(string JobId, string Reason);

public sealed record RetryFailedJobsResponse(
    int RetriedCount,
    int SkippedCount,
    IReadOnlyList<RetriedJobPair> RetriedJobs,
    IReadOnlyList<SkippedRetryItem> Skipped);

public sealed record JobDetailAssetDto(string Role, int Ordinal, Guid AssetId);

public sealed record JobDetailRunDto(
    Guid Id,
    int AttemptNo,
    string PromptId,
    string State,
    DateTimeOffset? SubmittedAt,
    DateTimeOffset? StartedAt,
    DateTimeOffset? FinishedAt,
    long? QueueWaitMs,
    long? ExecMs,
    string? ErrorType,
    string? ErrorMessage,
    string? NodeErrorsJson,
    bool FreeCalled);

public sealed record JobDetailResponse(
    Guid Id,
    Guid ProjectId,
    Guid? BatchId,
    Guid TemplateId,
    string? TemplateKey,
    string? Label,
    JsonNode? Params,
    string State,
    long QueueOrder,
    int AttemptCount,
    int MaxAttempts,
    bool CancelRequested,
    Guid? ParentClipId,
    string? FailureKind,
    string? LastError,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? StartedAt,
    DateTimeOffset? CompletedAt,
    IReadOnlyList<JobDetailAssetDto> Assets,
    IReadOnlyList<JobDetailRunDto> Runs);

public sealed record CancelJobResponse(Guid Id, string State, bool CancelRequested);

public sealed record RetryJobResponse(Guid Id, string State);
