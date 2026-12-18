namespace ComfyOrchestrator.Application.Features.FilmSequences;

public sealed record CreateFilmSequenceRequest(
    string Title,
    Guid? SceneBoardId = null,
    Guid? ProjectId = null,
    string? OutputProfile = "16:9",
    string? ScaleMode = "FitLetterbox",
    double? TargetFps = null,
    bool BurnInSlate = true,
    bool PreferUpscaled = true,
    List<Guid>? ClipIds = null);

public sealed record FilmSequenceShotInput(
    Guid OutputClipId,
    string? ShotCode = null,
    string? DirectorNote = null,
    double TrimStartSec = 0.0,
    double TrimEndSec = 2.0,
    double HoldDurationSec = 2.0);

public sealed record UpdateFilmSequenceRequest(
    string? Title = null,
    Guid? SceneBoardId = null,
    bool ClearSceneBoard = false,
    string? OutputProfile = null,
    string? ScaleMode = null,
    double? TargetFps = null,
    bool? BurnInSlate = null,
    bool? PreferUpscaled = null,
    List<FilmSequenceShotInput>? Shots = null);

public sealed record UpscaleSequenceShotsRequest(Guid UpscaleTemplateId);
public sealed record AssembleFilmSequenceRequest(bool? PreferUpscaled = null, bool? BurnInSlate = null);

public sealed record FilmSequenceProfileDto(
    string Id,
    string DisplayName,
    int Width,
    int Height,
    double Fps);

public sealed record FilmSequenceSummaryDto(
    Guid Id,
    Guid ProjectId,
    Guid? SceneBoardId,
    string? SceneTitle,
    string? SceneNumber,
    string Title,
    string OutputProfile,
    string ScaleMode,
    double TargetFps,
    bool BurnInSlate,
    bool PreferUpscaled,
    string Status,
    double? ActualDurationSec,
    string? ErrorMessage,
    int ShotCount,
    double PlannedDurationSec,
    string? VideoUrl,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record FilmSequenceSceneBoardDto(Guid Id, string SceneNumber, string Title);

public sealed record FilmSequenceShotClipDto(
    Guid Id,
    string MediaType,
    string Prompt,
    long? Seed,
    int DurationMs,
    int Width,
    int Height,
    string Status,
    string UpscaleStatus,
    int? UpscaledWidth,
    int? UpscaledHeight,
    string VideoUrl,
    string MediaUrl,
    string PosterUrl);

public sealed record FilmSequenceShotDto(
    Guid Id,
    int OrderIndex,
    Guid OutputClipId,
    string? ShotCode,
    string? DirectorNote,
    double TrimStartSec,
    double TrimEndSec,
    double HoldDurationSec,
    FilmSequenceShotClipDto? Clip);

public sealed record FilmSequenceDetailDto(
    Guid Id,
    Guid ProjectId,
    Guid? SceneBoardId,
    FilmSequenceSceneBoardDto? SceneBoard,
    string Title,
    string OutputProfile,
    string ScaleMode,
    double TargetFps,
    bool BurnInSlate,
    bool PreferUpscaled,
    string Status,
    double? ActualDurationSec,
    string? ErrorMessage,
    double PlannedDurationSec,
    string? VideoUrl,
    string OtioUrl,
    string EdlUrl,
    string ShotListUrl,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    IReadOnlyList<FilmSequenceShotDto> Shots);

public sealed record UpscaleSequenceShotsResponse(
    int QueuedCount,
    int SkippedCount,
    IReadOnlyList<Guid> JobIds);

public sealed record ExportDownloadResult(
    byte[] Bytes,
    string ContentType,
    string FileDownloadName);
