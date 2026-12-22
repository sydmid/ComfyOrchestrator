using ComfyOrchestrator.Domain.Enums;

namespace ComfyOrchestrator.Domain.Entities;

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
    public Guid? DerivedFromAssetId { get; set; }
    public int? DerivedAtMs { get; set; }
    public string? Label { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
    public Guid? MaterialKitId { get; set; }
    public string? SuggestedArchetype { get; set; }
    public bool IsReusableMotionRef { get; set; }
    public Guid? SceneBoardId { get; set; }
    public Guid? LookbookSubjectId { get; set; }
    public string? ShotCode { get; set; }

    public Project? Project { get; set; }
    public OutputClip? DerivedFromClip { get; set; }
    public Asset? DerivedFromAsset { get; set; }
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
