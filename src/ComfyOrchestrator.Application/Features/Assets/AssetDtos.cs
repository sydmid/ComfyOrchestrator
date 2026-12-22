using ComfyOrchestrator.Domain.Enums;

namespace ComfyOrchestrator.Application.Features.Assets;

public sealed record PatchAssetRequest(
    string? Label = null,
    List<string>? Tags = null,
    Guid? MaterialKitId = null,
    bool ClearMaterialKit = false,
    string? SuggestedArchetype = null,
    bool ClearSuggestedArchetype = false,
    bool? IsReusableMotionRef = null,
    Guid? SceneBoardId = null,
    bool ClearSceneBoard = false,
    Guid? LookbookSubjectId = null,
    bool ClearLookbookSubject = false,
    string? ShotCode = null);

public sealed record ExtractFrameRequest(Guid ClipId, int AtMs = 0);

public sealed record CaptureAssetFrameRequest(int AtMs = 0);

public sealed record UploadAssetMetadata(
    Guid? ProjectId,
    Guid? MaterialKitId,
    string? SuggestedArchetype,
    bool IsReusableMotionRef,
    Guid? SceneBoardId,
    Guid? LookbookSubjectId,
    string? ShotCode);

public sealed record AssetDto(
    Guid Id,
    Guid? ProjectId,
    string MediaType,
    string OriginalFileName,
    string Sha256,
    long SizeBytes,
    string MimeType,
    int? Width,
    int? Height,
    int? DurationMs,
    double? Fps,
    bool? HasAudio,
    int? AudioChannels,
    string Origin,
    Guid? DerivedFromClipId,
    Guid? DerivedFromAssetId,
    int? DerivedAtMs,
    string? Label,
    Guid? MaterialKitId,
    string? SuggestedArchetype,
    bool IsReusableMotionRef,
    Guid? SceneBoardId,
    Guid? LookbookSubjectId,
    string? ShotCode,
    DateTimeOffset CreatedAt,
    string ContentUrl,
    string? ThumbUrl,
    IReadOnlyList<string> Tags);

public sealed record AssetListResponse(
    IReadOnlyList<AssetDto> Items,
    Guid? NextCursor);
