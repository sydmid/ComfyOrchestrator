using System.Text.Json.Nodes;

namespace ComfyOrchestrator.Application.Features.Templates;

public sealed record ImportTemplateRequest(
    string WorkflowJson,
    string DescriptorJson,
    bool Activate = true,
    string? Notes = null);

public sealed record DryRunTemplateRequest(
    Dictionary<string, JsonNode?> Parameters,
    Dictionary<string, List<Guid>>? Assets = null);

public sealed record SetTemplateActiveRequest(bool IsActive);

public sealed record SetTemplateActiveResponse(Guid Id, bool IsActive, DateTimeOffset UpdatedAtUtc);

public sealed record ValidateTemplateResponse(
    bool IsValid,
    IReadOnlyList<string> Errors,
    IReadOnlyList<string> Warnings);

public sealed record TemplateDto(
    Guid Id,
    string Key,
    int Version,
    string Kind,
    string DisplayName,
    bool IsActive,
    string? Notes,
    DateTimeOffset CreatedAt,
    WorkflowTemplateDescriptor? Descriptor,
    IReadOnlyList<string>? Warnings);

public sealed record TemplateDetailDto(
    Guid Id,
    string Key,
    int Version,
    string Kind,
    string DisplayName,
    bool IsActive,
    string? Notes,
    DateTimeOffset CreatedAt,
    string WorkflowSha256,
    JsonNode? Workflow,
    WorkflowTemplateDescriptor? Descriptor);

public sealed record DryRunWriteDto(string Address, JsonNode? OldValue, JsonNode? NewValue);

public sealed record DryRunTemplateResponse(
    JsonObject Workflow,
    IReadOnlyList<DryRunWriteDto> Writes,
    IReadOnlyDictionary<string, JsonNode?> ResolvedParams);

public sealed record CheckServerTemplateResponse(
    bool Compatible,
    IReadOnlyList<string> RequiredClasses,
    IReadOnlyList<string> MissingClasses,
    bool IsMockTemplate = false,
    string ServerMode = "Unknown",
    IReadOnlyList<string>? MissingInputs = null,
    IReadOnlyList<string>? MissingModels = null);

public sealed record ServerCatalogResponse(
    bool IsMockServer,
    string ServerMode,
    IReadOnlyList<string> Unets,
    IReadOnlyList<string> Clips,
    IReadOnlyList<string> ClipTypes,
    IReadOnlyList<string> Vaes,
    IReadOnlyList<string> Checkpoints,
    IReadOnlyList<string> Loras,
    IReadOnlyList<string> Samplers,
    IReadOnlyList<string> Schedulers,
    IReadOnlyList<string> DetectedPipelines);

public sealed record SmokeTestTemplateRequest(
    string? Prompt = null,
    int MaxSteps = 4);

public sealed record SmokeTestTemplateResponse(
    Guid JobId,
    string Label,
    long QueueOrder,
    IReadOnlyDictionary<string, JsonNode?> ClampedParameters);
