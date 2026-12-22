namespace ComfyOrchestrator.Domain.Enums;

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
    ExtractedFromAsset,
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

public enum SequenceScaleMode
{
    FillCrop,
    FitLetterbox
}

public enum PipelineScope
{
    Generic,
    Film,
    Reels
}

public enum PipelineRunMode
{
    Full,
    FromNode,
    ToNode
}

public enum PipelineRunStatus
{
    Queued,
    Running,
    Paused,
    Completed,
    Failed,
    Cancelled
}

public enum PipelineNodeStatus
{
    Pending,
    Queued,
    Running,
    Cached,
    Succeeded,
    Failed,
    Blocked,
    Skipped,
    Bypassed
}
