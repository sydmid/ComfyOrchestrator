using ComfyOrchestrator.Application.Features.Assets;
using ComfyOrchestrator.Application.Features.Clips;

namespace ComfyOrchestrator.Application.Features.SceneBoards;

public sealed record UpsertSceneBoardRequest(
    string Title,
    string? SceneNumber = null,
    string? Slug = null,
    string? Synopsis = null,
    string? LocationNotes = null,
    string? TimeOfDay = null,
    string? MoodPaletteNotes = null,
    string? DefaultOutputProfile = "16:9",
    double? TargetFps = 24.0,
    Guid? ProjectId = null);

public sealed record UpsertLookbookSubjectRequest(
    string? Kind,
    string Name,
    string? Slug = null,
    string PromptAnchorText = "",
    string? Notes = null,
    Guid? PrimaryReferenceAssetId = null);

public sealed record SceneBeatInput(
    string? ShotCode,
    string Prompt,
    List<Guid>? LookbookSubjectIds = null,
    List<string>? PresetKeys = null,
    int? SeedsPerBeat = null,
    Guid? ReferenceAssetId = null);

public sealed record EnqueueSceneExplorationRequest(
    Guid WorkflowTemplateId,
    Guid? I2vTemplateId = null,
    Guid? LookbookSubjectId = null,
    string? ShotCode = null,
    List<string>? Prompts = null,
    List<string>? PresetKeys = null,
    int SeedsPerPrompt = 1,
    string? AspectRatio = null,
    bool UseLookbookReference = true,
    List<SceneBeatInput>? Beats = null,
    bool AutoIncrementShotCodes = false,
    int StartShotNumber = 10,
    int ShotStep = 10);

public sealed record ImportExternalTakeMetadata(
    string? ShotCode = null,
    string? Status = "Approved",
    string? Prompt = null,
    string? Note = null,
    Guid? LookbookSubjectId = null);

public sealed record SceneBoardDto(
    Guid Id,
    Guid ProjectId,
    string Title,
    string SceneNumber,
    string Slug,
    string? Synopsis,
    string? LocationNotes,
    string? TimeOfDay,
    string? MoodPaletteNotes,
    string DefaultOutputProfile,
    double TargetFps,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    int TotalClips,
    int ImageCount,
    int VideoCount,
    int AssetCount,
    int LookbookCount);

public sealed record LookbookSubjectDto(
    Guid Id,
    Guid ProjectId,
    Guid? SceneBoardId,
    string Kind,
    string Name,
    string Slug,
    string PromptAnchorText,
    string? Notes,
    Guid? PrimaryReferenceAssetId,
    string? PrimaryReferenceThumbUrl,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record SceneBoardDetailResponse(
    SceneBoardDto Board,
    IReadOnlyList<LookbookSubjectDto> Lookbooks,
    IReadOnlyList<AssetDto> Assets,
    IReadOnlyList<ClipDto> Clips);

public sealed record EnqueueSceneExplorationResponse(
    int EnqueuedCount,
    int I2vCount,
    int T2vCount,
    IReadOnlyList<Guid> JobIds);
