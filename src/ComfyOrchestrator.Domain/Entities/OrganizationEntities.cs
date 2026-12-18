using ComfyOrchestrator.Domain.Enums;

namespace ComfyOrchestrator.Domain.Entities;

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
