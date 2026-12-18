using ComfyOrchestrator.Domain.Enums;

namespace ComfyOrchestrator.Domain.Entities;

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
