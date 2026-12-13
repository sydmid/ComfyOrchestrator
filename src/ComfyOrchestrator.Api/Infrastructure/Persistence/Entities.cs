namespace ComfyOrchestrator.Api.Infrastructure.Persistence;

public enum MediaType
{
    Image,
    Video,
    Audio
}

public enum AssetOrigin
{
    Upload,
    ExtractedFromClip,
    Generated
}

public enum TemplateKind
{
    T2v,
    I2v,
    R2v,
    Other
}

public enum JobState
{
    Pending,
    PreparingAssets,
    Submitted,
    Running,
    Ingesting,
    Completed,
    Failed,
    Cancelled
}

public enum FailureKind
{
    Validation,
    Oom,
    Timeout,
    Lost,
    Transient,
    Ingest,
    Unknown
}

public enum JobRunState
{
    Preparing,
    Submitted,
    Running,
    Succeeded,
    Failed,
    Interrupted,
    Lost
}

public enum ClipStatus
{
    Inbox,
    Starred,
    Approved,
    Published,
    Archived
}

public enum ServerConnectionState
{
    Unknown,
    Connected,
    Degraded,
    Disconnected
}

public enum ShotArchetype
{
    HookMacro = 1,
    HeroLuxury = 2,
    PovDemo = 3,
    EdgeStrength = 4,
    SwatchGrid = 5,
    AmbientCloser = 6,
    DramaticReveal = 7,
    TortureTest = 8,
    MaterialCompare = 9,
    BeforeAfterSpace = 10,
    HandPickSwatch = 11,
    DetailInstall = 12
}

public enum MaterialCategory
{
    Glass = 1,
    StoneAndMarble = 2,
    WoodAndFluted = 3,
    WallPanel = 4,
    Flooring = 5,
    MetalAndHardware = 6,
    FabricAndAcoustic = 7,
    Other = 99
}

public enum ReelDraftStatus
{
    Draft,
    Assembling,
    Ready,
    Failed,
    Published
}

public enum ClipUpscaleStatus
{
    None = 0,
    Queued = 1,
    Running = 2,
    Ready = 3,
    Failed = 4
}

public enum PresetCategory
{
    Framing = 1,
    CameraMove = 2,
    LightingStock = 3,
    Custom = 99
}

public enum LookbookKind
{
    Character = 1,
    Location = 2,
    Prop = 3,
    LightingRig = 4
}

public enum FilmSequenceStatus
{
    Draft,
    Assembling,
    Ready,
    Failed
}

public sealed class FilmSequence
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    public Guid? SceneBoardId { get; set; }
    public string Title { get; set; } = "";
    public string OutputProfile { get; set; } = "16:9";
    public ComfyOrchestrator.Api.Features.SequenceAssembly.SequenceScaleMode ScaleMode { get; set; } =
        ComfyOrchestrator.Api.Features.SequenceAssembly.SequenceScaleMode.FitLetterbox;
    public double TargetFps { get; set; } = 24.0;
    public bool BurnInSlate { get; set; } = true;
    public bool PreferUpscaled { get; set; } = true;
    public FilmSequenceStatus Status { get; set; } = FilmSequenceStatus.Draft;
    public string? OutputMp4Path { get; set; }
    public double? ActualDurationSec { get; set; }
    public string? ErrorMessage { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public Project? Project { get; set; }
    public SceneBoard? SceneBoard { get; set; }
    public List<FilmSequenceShot> Shots { get; set; } = [];
}

public sealed class FilmSequenceShot
{
    public Guid Id { get; set; }
    public Guid FilmSequenceId { get; set; }
    public int OrderIndex { get; set; }
    public Guid OutputClipId { get; set; }
    public string? ShotCode { get; set; }
    public string? DirectorNote { get; set; }
    public double TrimStartSec { get; set; }
    public double TrimEndSec { get; set; }
    public double HoldDurationSec { get; set; } = 2.0;
    public DateTimeOffset CreatedAt { get; set; }

    public FilmSequence? FilmSequence { get; set; }
    public OutputClip? OutputClip { get; set; }
}

public sealed class SceneBoard
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    public string Title { get; set; } = "";
    public string SceneNumber { get; set; } = "";
    public string Slug { get; set; } = "";
    public string? Synopsis { get; set; }
    public string? LocationNotes { get; set; }
    public string? TimeOfDay { get; set; }
    public string? MoodPaletteNotes { get; set; }
    public string DefaultOutputProfile { get; set; } = "16:9";
    public double TargetFps { get; set; } = 24.0;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public Project? Project { get; set; }
    public List<LookbookSubject> Lookbooks { get; set; } = [];
}

public sealed class LookbookSubject
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    public Guid? SceneBoardId { get; set; }
    public LookbookKind Kind { get; set; } = LookbookKind.Character;
    public string Name { get; set; } = "";
    public string Slug { get; set; } = "";
    public string PromptAnchorText { get; set; } = "";
    public string? Notes { get; set; }
    public Guid? PrimaryReferenceAssetId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public Project? Project { get; set; }
    public SceneBoard? SceneBoard { get; set; }
    public Asset? PrimaryReferenceAsset { get; set; }
}

public sealed class PromptPreset
{
    public Guid Id { get; set; }
    public Guid? ProjectId { get; set; }
    public string PackKey { get; set; } = "custom";
    public PresetCategory Category { get; set; } = PresetCategory.Custom;
    public string Key { get; set; } = "";
    public string Label { get; set; } = "";
    public string PromptFragment { get; set; } = "";
    public string? CameraMetaJson { get; set; }
    public bool IsBuiltIn { get; set; }
    public int SortOrder { get; set; }
    public DateTimeOffset CreatedAt { get; set; }

    public Project? Project { get; set; }
}

public sealed class MaterialKit
{
    public Guid Id { get; set; }
    public string NameEn { get; set; } = "";
    public string NameFa { get; set; } = "";
    public string Slug { get; set; } = "";
    public MaterialCategory Category { get; set; } = MaterialCategory.Other;
    public string? PreferredRecipeId { get; set; }
    public string SellingPointsJson { get; set; } = "[]";
    public string? HookClaimFa { get; set; }
    public string? DurabilityClaimFa { get; set; }
    public string? UseCaseClaimFa { get; set; }
    public string? LuxuryClaimFa { get; set; }
    public string? ComparisonClaimFa { get; set; }
    public string? CtaTextFa { get; set; }
    public string DefaultAspectRatio { get; set; } = "9:16";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public sealed class ReelDraft
{
    public Guid Id { get; set; }
    public Guid MaterialKitId { get; set; }
    public string Title { get; set; } = "";
    public double TargetDurationSec { get; set; } = 15.0;
    public double FarsiWordsPerSec { get; set; } = 2.6;
    public ReelDraftStatus Status { get; set; } = ReelDraftStatus.Draft;
    public string? OutputMp4Path { get; set; }
    public string? CueSheetJsonPath { get; set; }
    public string? ElevenLabsPromptPath { get; set; }
    public double? ActualDurationSec { get; set; }
    public string? ErrorMessage { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public MaterialKit? MaterialKit { get; set; }
    public List<ReelSlot> Slots { get; set; } = [];
}

public sealed class ReelSlot
{
    public Guid Id { get; set; }
    public Guid ReelDraftId { get; set; }
    public int OrderIndex { get; set; }
    public Guid OutputClipId { get; set; }
    public ShotArchetype ShotArchetype { get; set; }
    public double TrimStartSec { get; set; }
    public double TrimEndSec { get; set; }
    public string? VisualCueOverride { get; set; }
    public int? SellingPointIndex { get; set; }

    public ReelDraft? ReelDraft { get; set; }
    public OutputClip? OutputClip { get; set; }
}

public sealed class Project
{
    public Guid Id { get; set; }
    public string Name { get; set; } = "";
    public string? Description { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? ArchivedAt { get; set; }
}

public sealed class Collection
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    public string Name { get; set; } = "";
    public string? Description { get; set; }
    public int SortOrder { get; set; }
    public DateTimeOffset CreatedAt { get; set; }

    public Project? Project { get; set; }
}

public sealed class CollectionClip
{
    public Guid CollectionId { get; set; }
    public Guid ClipId { get; set; }
    public int SortOrder { get; set; }
    public DateTimeOffset AddedAt { get; set; }

    public Collection? Collection { get; set; }
    public OutputClip? Clip { get; set; }
}

public sealed class Asset
{
    public Guid Id { get; set; }
    public Guid? ProjectId { get; set; }
    public MediaType MediaType { get; set; }
    public string OriginalFileName { get; set; } = "";
    public string StoragePath { get; set; } = "";
    public string Sha256 { get; set; } = "";
    public long SizeBytes { get; set; }
    public string MimeType { get; set; } = "";
    public int? Width { get; set; }
    public int? Height { get; set; }
    public int? DurationMs { get; set; }
    public double? Fps { get; set; }
    public bool? HasAudio { get; set; }
    public int? AudioChannels { get; set; }
    public string? ProbeJson { get; set; }
    public string? ThumbPath { get; set; }
    public AssetOrigin Origin { get; set; }
    public Guid? DerivedFromClipId { get; set; }
    public int? DerivedAtMs { get; set; }
    public string? Label { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
    public Guid? MaterialKitId { get; set; }
    public ShotArchetype? SuggestedArchetype { get; set; }
    public bool IsReusableMotionRef { get; set; }
    public Guid? SceneBoardId { get; set; }
    public Guid? LookbookSubjectId { get; set; }
    public string? ShotCode { get; set; }

    public Project? Project { get; set; }
    public OutputClip? DerivedFromClip { get; set; }
    public MaterialKit? MaterialKit { get; set; }
    public SceneBoard? SceneBoard { get; set; }
    public LookbookSubject? LookbookSubject { get; set; }
}

public sealed class AssetRemoteCopy
{
    public Guid AssetId { get; set; }
    public string ServerKey { get; set; } = "";
    public string RemoteName { get; set; } = "";
    public string RemoteSubfolder { get; set; } = "";
    public string RemoteType { get; set; } = "input";
    public string Transfer { get; set; } = "Http";
    public DateTimeOffset UploadedAt { get; set; }
    public DateTimeOffset? VerifiedAt { get; set; }

    public Asset? Asset { get; set; }
}

public sealed class WorkflowTemplate
{
    public Guid Id { get; set; }
    public string Key { get; set; } = "";
    public int Version { get; set; }
    public TemplateKind Kind { get; set; }
    public string DisplayName { get; set; } = "";
    public string WorkflowJson { get; set; } = "";
    public string WorkflowSha256 { get; set; } = "";
    public string DescriptorJson { get; set; } = "";
    public int DescriptorSchemaVersion { get; set; } = 1;
    public bool IsActive { get; set; }
    public string? Notes { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class Batch
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    public string Name { get; set; } = "";
    public Guid TemplateId { get; set; }
    public string MatrixJson { get; set; } = "";
    public int JobCount { get; set; }
    public DateTimeOffset CreatedAt { get; set; }

    public Project? Project { get; set; }
    public WorkflowTemplate? Template { get; set; }
}

public sealed class Job
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    public Guid? BatchId { get; set; }
    public Guid TemplateId { get; set; }
    public string ParamsJson { get; set; } = "{}";
    public string? Label { get; set; }
    public JobState State { get; set; } = JobState.Pending;
    public long QueueOrder { get; set; }
    public int AttemptCount { get; set; }
    public int MaxAttempts { get; set; } = 3;
    public bool CancelRequested { get; set; }
    public Guid? ParentClipId { get; set; }
    public FailureKind? FailureKind { get; set; }
    public string? LastError { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public DateTimeOffset? StartedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public Guid? MaterialKitId { get; set; }
    public ShotArchetype? ShotArchetype { get; set; }
    public string? VisualCueSummary { get; set; }
    public string? UpscaledFilePath { get; set; }
    public int? UpscaledWidth { get; set; }
    public int? UpscaledHeight { get; set; }
    public ClipUpscaleStatus UpscaleStatus { get; set; } = ClipUpscaleStatus.None;
    public Guid? UpscaleJobId { get; set; }
    public Guid? SourceClipIdForUpscale { get; set; }
    public string? PresetKeysJson { get; set; }
    public string? CameraMetaJson { get; set; }
    public Guid? SceneBoardId { get; set; }
    public Guid? LookbookSubjectId { get; set; }
    public string? ShotCode { get; set; }

    public Project? Project { get; set; }
    public Batch? Batch { get; set; }
    public WorkflowTemplate? Template { get; set; }
    public OutputClip? ParentClip { get; set; }
    public MaterialKit? MaterialKit { get; set; }
    public List<JobAsset> Assets { get; set; } = [];
    public List<JobRun> Runs { get; set; } = [];
}

public sealed class JobAsset
{
    public Guid JobId { get; set; }
    public string Role { get; set; } = "";
    public int Ordinal { get; set; }
    public Guid AssetId { get; set; }

    public Job? Job { get; set; }
    public Asset? Asset { get; set; }
}

public sealed class JobRun
{
    public Guid Id { get; set; }
    public Guid JobId { get; set; }
    public int AttemptNo { get; set; }
    public string ServerKey { get; set; } = "";
    public string ClientId { get; set; } = "";
    public string PromptId { get; set; } = "";
    public JobRunState State { get; set; }
    public string ResolvedWorkflowJson { get; set; } = "";
    public DateTimeOffset? SubmittedAt { get; set; }
    public DateTimeOffset? StartedAt { get; set; }
    public DateTimeOffset? FinishedAt { get; set; }
    public long? QueueWaitMs { get; set; }
    public long? ExecMs { get; set; }
    public long? PeakVramBytes { get; set; }
    public string? NodeErrorsJson { get; set; }
    public string? ErrorType { get; set; }
    public string? ErrorMessage { get; set; }
    public string? TracebackTrunc { get; set; }
    public string? HistoryJson { get; set; }
    public string? ComfyVersion { get; set; }
    public bool FreeCalled { get; set; }

    public Job? Job { get; set; }
}

public sealed class OutputClip
{
    public Guid Id { get; set; }
    public Guid JobRunId { get; set; }
    public Guid JobId { get; set; }
    public Guid ProjectId { get; set; }
    public ClipStatus Status { get; set; } = ClipStatus.Inbox;
    public DateTimeOffset StatusChangedAt { get; set; }
    public string? Note { get; set; }
    public DateTimeOffset? PublishedAt { get; set; }
    public string? PublishedUrl { get; set; }
    public string StoragePath { get; set; } = "";
    public string PosterPath { get; set; } = "";
    public MediaType MediaType { get; set; } = MediaType.Video;
    public string MimeType { get; set; } = "video/mp4";
    public string Sha256 { get; set; } = "";
    public long SizeBytes { get; set; }
    public int DurationMs { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
    public double Fps { get; set; }
    public string VideoCodec { get; set; } = "";
    public bool HasAudio { get; set; }
    public string? AudioCodec { get; set; }
    public int? AudioChannels { get; set; }
    public string ProbeJson { get; set; } = "{}";
    public string Prompt { get; set; } = "";
    public long? Seed { get; set; }
    public string TemplateKey { get; set; } = "";
    public int TemplateVersion { get; set; }
    public string SourceFile { get; set; } = "";
    public Guid? ParentClipId { get; set; }
    public DateTimeOffset IngestedAt { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
    public Guid? MaterialKitId { get; set; }
    public ShotArchetype? ShotArchetype { get; set; }
    public string? VisualCueSummary { get; set; }
    public string? UpscaledFilePath { get; set; }
    public int? UpscaledWidth { get; set; }
    public int? UpscaledHeight { get; set; }
    public ClipUpscaleStatus UpscaleStatus { get; set; } = ClipUpscaleStatus.None;
    public Guid? UpscaleJobId { get; set; }
    public Guid? SourceClipIdForUpscale { get; set; }
    public string? PresetKeysJson { get; set; }
    public string? CameraMetaJson { get; set; }
    public Guid? SceneBoardId { get; set; }
    public Guid? LookbookSubjectId { get; set; }
    public string? ShotCode { get; set; }

    public JobRun? JobRun { get; set; }
    public Job? Job { get; set; }
    public Project? Project { get; set; }
    public OutputClip? ParentClip { get; set; }
    public MaterialKit? MaterialKit { get; set; }
}

public sealed class Tag
{
    public Guid Id { get; set; }
    public string Name { get; set; } = "";
    public string? Color { get; set; }
}

public sealed class ClipTag
{
    public Guid ClipId { get; set; }
    public Guid TagId { get; set; }

    public OutputClip? Clip { get; set; }
    public Tag? Tag { get; set; }
}

public sealed class AssetTag
{
    public Guid AssetId { get; set; }
    public Guid TagId { get; set; }

    public Asset? Asset { get; set; }
    public Tag? Tag { get; set; }
}

public sealed class Setting
{
    public string Key { get; set; } = "";
    public string Value { get; set; } = "";
}

public sealed class ConnectionEvent
{
    public Guid Id { get; set; }
    public DateTimeOffset At { get; set; }
    public ServerConnectionState State { get; set; }
    public string Detail { get; set; } = "";
    public int? LatencyMs { get; set; }
}
