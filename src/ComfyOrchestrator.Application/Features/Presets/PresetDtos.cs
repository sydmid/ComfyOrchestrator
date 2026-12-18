namespace ComfyOrchestrator.Application.Features.Presets;

public sealed record UpsertPresetRequest(
    string? PackKey,
    string? Category,
    string? Key,
    string Label,
    string PromptFragment,
    string? CameraMetaJson = null,
    int? SortOrder = null,
    Guid? ProjectId = null);

public sealed record ImportPresetsRequest(List<UpsertPresetRequest> Presets);

public sealed record PresetDto(
    Guid Id,
    Guid? ProjectId,
    string PackKey,
    string Category,
    string Key,
    string Label,
    string PromptFragment,
    string? CameraMetaJson,
    bool IsBuiltIn,
    int SortOrder,
    DateTimeOffset CreatedAt);

public sealed record PresetExportDto(
    int PackVersion,
    IReadOnlyList<PresetDto> Presets);

public sealed record ImportPresetsResultDto(
    int CreatedCount,
    int UpdatedCount);
