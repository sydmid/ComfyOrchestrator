using System.Text.Json.Nodes;

namespace ComfyOrchestrator.Application.Features.Clips;

public sealed record PatchClipRequest(
    string? Status = null,
    string? Note = null,
    string? PublishedUrl = null,
    List<string>? Tags = null,
    Guid? MaterialKitId = null,
    bool ClearMaterialKit = false,
    string? ShotArchetype = null,
    bool ClearShotArchetype = false,
    string? VisualCueSummary = null,
    Guid? SceneBoardId = null,
    bool ClearSceneBoard = false,
    Guid? LookbookSubjectId = null,
    bool ClearLookbookSubject = false,
    string? ShotCode = null);

public sealed record BulkClipsRequest(
    List<Guid> Ids,
    string? Status = null,
    string? AddTag = null,
    Guid? CollectionId = null);

public sealed record BatchPatchClipsRequest(
    List<Guid> Ids,
    string? Status = null,
    Guid? SceneBoardId = null,
    bool ClearSceneBoard = false,
    string? ShotCode = null,
    string? AutoNumberPrefix = null,
    int AutoNumberStart = 10,
    int AutoNumberStep = 10,
    string? AddTag = null,
    Guid? CollectionId = null);

public sealed record RerunClipRequest(
    string? Seed = "new",
    Dictionary<string, JsonNode?>? Overrides = null);

public sealed record ClipExtractFrameRequest(int AtMs = 0);

public sealed record ClipDto(
    Guid Id,
    Guid JobId,
    Guid JobRunId,
    Guid ProjectId,
    string Status,
    string MediaType,
    string MimeType,
    DateTimeOffset StatusChangedAt,
    string? Note,
    DateTimeOffset? PublishedAt,
    string? PublishedUrl,
    long SizeBytes,
    int DurationMs,
    int Width,
    int Height,
    double Fps,
    string VideoCodec,
    bool HasAudio,
    string? AudioCodec,
    int? AudioChannels,
    string Prompt,
    long? Seed,
    string TemplateKey,
    int TemplateVersion,
    Guid? ParentClipId,
    Guid? MaterialKitId,
    string? ShotArchetype,
    string? VisualCueSummary,
    Guid? SceneBoardId,
    Guid? LookbookSubjectId,
    string? ShotCode,
    string[] PresetKeys,
    string? CameraMetaJson,
    string UpscaleStatus,
    int? UpscaledWidth,
    int? UpscaledHeight,
    DateTimeOffset IngestedAt,
    string VideoUrl,
    string MediaUrl,
    string PosterUrl,
    IReadOnlyList<string> Tags,
    IReadOnlyList<Guid>? LookbookSubjectIds = null);

public sealed record ClipPageResponse(
    IReadOnlyList<ClipDto> Items,
    string? NextCursor,
    bool HasMore);

public sealed record ClipListResponse(
    IReadOnlyList<ClipDto> Items,
    Guid? NextCursor,
    IReadOnlyDictionary<string, int> StatusCounts);

public sealed record ClipChildDto(
    Guid Id,
    long? Seed,
    string PosterUrl,
    DateTimeOffset IngestedAt);

public sealed record ClipDetailResponse(
    ClipDto Clip,
    IReadOnlyList<ClipChildDto> Children);

public sealed record BulkClipsResponse(int Updated);

public sealed record ProvenanceInputAssetDto(
    string Role,
    int Ordinal,
    Guid AssetId,
    string? OriginalFileName,
    string? ThumbUrl);

public sealed record ProvenanceMetricsDto(
    string PromptId,
    long? QueueWaitMs,
    long? ExecMs,
    string? ComfyVersion);

public sealed record ClipProvenanceResponse(
    Guid ClipId,
    string TemplateKey,
    int TemplateVersion,
    string Prompt,
    long? Seed,
    string SourceFile,
    string Sha256,
    long SizeBytes,
    int Width,
    int Height,
    int DurationMs,
    double Fps,
    string VideoCodec,
    bool HasAudio,
    string? AudioCodec,
    int? AudioChannels,
    Guid? ParentClipId,
    DateTimeOffset IngestedAt,
    JsonNode? Params,
    IReadOnlyList<ProvenanceInputAssetDto>? InputAssets,
    ProvenanceMetricsDto? Metrics,
    JsonNode? ResolvedWorkflow);
