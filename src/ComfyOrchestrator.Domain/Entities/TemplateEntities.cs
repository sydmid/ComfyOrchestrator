using ComfyOrchestrator.Domain.Enums;

namespace ComfyOrchestrator.Domain.Entities;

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
