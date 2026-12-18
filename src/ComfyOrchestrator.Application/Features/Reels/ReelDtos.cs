using System.Text.Json.Nodes;

namespace ComfyOrchestrator.Application.Features.Reels;

public sealed record AutoDraftReelRequest(
    Guid MaterialKitId,
    string? Title = null,
    double TargetDurationSec = 15.0,
    double FarsiWordsPerSec = 2.6,
    string? RecipeId = null);

public sealed record AssembleReelRequest(bool PreferUpscaled = true);
public sealed record UpscaleReelClipsRequest(Guid UpscaleTemplateId);

public sealed record ReelSlotInput(
    Guid OutputClipId,
    string ShotArchetype,
    double TrimStartSec,
    double TrimEndSec,
    string? VisualCueOverride = null,
    int? SellingPointIndex = null);

public sealed record UpdateReelSlotsRequest(
    string? Title = null,
    double? TargetDurationSec = null,
    double? FarsiWordsPerSec = null,
    List<ReelSlotInput>? Slots = null);

public sealed record ReelRecipeStepDto(string Archetype, double DurationSec);

public sealed record ReelRecipeDto(
    string Id,
    string Name,
    string Description,
    double TotalDurationSec,
    IReadOnlyList<ReelRecipeStepDto> Steps);

public sealed record UpsertReelRecipeRequest(
    string? Slug,
    string Name,
    string? Description,
    List<ReelRecipeStepDto> Steps,
    int? SortOrder = null,
    bool? IsActive = null);

public sealed record ReelSummaryDto(
    Guid Id,
    Guid MaterialKitId,
    string? MaterialNameEn,
    string? MaterialNameFa,
    string Title,
    double TargetDurationSec,
    double FarsiWordsPerSec,
    string Status,
    double? ActualDurationSec,
    string? ErrorMessage,
    int SlotCount,
    double PlannedDurationSec,
    string? VideoUrl,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record ReelMaterialKitDto(
    Guid Id,
    string NameEn,
    string NameFa,
    string Slug,
    string? CtaTextFa,
    List<string> SellingPoints);

public sealed record ReelSlotClipDto(
    Guid Id,
    string Prompt,
    int DurationMs,
    int Width,
    int Height,
    string Status,
    string UpscaleStatus,
    int? UpscaledWidth,
    int? UpscaledHeight,
    string VideoUrl,
    string PosterUrl);

public sealed record ReelSlotDto(
    Guid Id,
    int OrderIndex,
    Guid OutputClipId,
    string ShotArchetype,
    double TrimStartSec,
    double TrimEndSec,
    string? VisualCueOverride,
    int? SellingPointIndex,
    ReelSlotClipDto? Clip);

public sealed record ReelDetailDto(
    Guid Id,
    Guid MaterialKitId,
    ReelMaterialKitDto? MaterialKit,
    string Title,
    double TargetDurationSec,
    double FarsiWordsPerSec,
    string Status,
    double? ActualDurationSec,
    string? ErrorMessage,
    double PlannedDurationSec,
    string? VideoUrl,
    string? CueSheetUrl,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    IReadOnlyList<ReelSlotDto> Slots);

public sealed record UpscaleReelClipsResponse(
    int QueuedCount,
    int SkippedCount,
    IReadOnlyList<Guid> JobIds);

public sealed record ReelCueSheetResponse(
    JsonNode? CueSheet,
    string ElevenLabsPromptMarkdown);
