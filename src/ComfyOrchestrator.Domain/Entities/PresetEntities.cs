using ComfyOrchestrator.Domain.Enums;

namespace ComfyOrchestrator.Domain.Entities;

public sealed class PromptPreset
{
    public Guid Id { get; set; }
    public Guid? ProjectId { get; set; }
    public string PackKey { get; set; } = "custom";
    public string Category { get; set; } = "Custom";
    public string Key { get; set; } = "";
    public string Label { get; set; } = "";
    public string PromptFragment { get; set; } = "";
    public string? CameraMetaJson { get; set; }
    public bool IsBuiltIn { get; set; }
    public int SortOrder { get; set; }
    public DateTimeOffset CreatedAt { get; set; }

    public Project? Project { get; set; }
}
