using ComfyOrchestrator.Domain.Enums;

namespace ComfyOrchestrator.Domain.Entities;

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
    public string? ShotArchetype { get; set; }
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
    public string? LookbookSubjectIdsJson { get; set; }
    public string? ShotCode { get; set; }

    public JobRun? JobRun { get; set; }
    public Job? Job { get; set; }
    public Project? Project { get; set; }
    public OutputClip? ParentClip { get; set; }
    public MaterialKit? MaterialKit { get; set; }
}
