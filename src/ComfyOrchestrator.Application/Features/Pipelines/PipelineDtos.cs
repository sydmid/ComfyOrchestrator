using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace ComfyOrchestrator.Application.Features.Pipelines;

public static class PipelineJsonOptions
{
    public static readonly JsonSerializerOptions Default = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };
}

// Canonical GraphJson v1 Contract
public sealed class PipelineGraphDocument
{
    public int SchemaVersion { get; set; } = PipelineConstants.CurrentSchemaVersion;
    public PipelineViewportDto Viewport { get; set; } = new();
    public List<PipelineNodeDto> Nodes { get; set; } = [];
    public List<PipelineEdgeDto> Edges { get; set; } = [];
}

public sealed class PipelineViewportDto
{
    public double X { get; set; }
    public double Y { get; set; }
    public double Zoom { get; set; } = 1.0;
}

public sealed class PipelineNodePositionDto
{
    public double X { get; set; }
    public double Y { get; set; }
}

public sealed class PipelineNodeDto
{
    public string Id { get; set; } = "";
    public string Type { get; set; } = "";
    public string Label { get; set; } = "";
    public PipelineNodePositionDto Position { get; set; } = new();
    public bool Bypass { get; set; }
    public Guid? TemplateId { get; set; }
    public string? TemplateKey { get; set; }
    public string? TemplateSha256 { get; set; }
    public Dictionary<string, JsonNode?> Params { get; set; } = new(StringComparer.Ordinal);
}

public sealed class PipelineEdgeDto
{
    public string Id { get; set; } = "";
    public string SourceNodeId { get; set; } = "";
    public string SourcePort { get; set; } = "";
    public string TargetNodeId { get; set; } = "";
    public string TargetPort { get; set; } = "";
}

// Validation DTOs
public sealed record PipelineDiagnosticDto(
    string Code,
    string Severity, // error | warning
    string Message,
    string? NodeId = null,
    string? EdgeId = null,
    string? PortName = null,
    Guid? SuggestedTemplateId = null);

public sealed record PipelineValidationResponse(
    bool IsValid,
    IReadOnlyList<string> TopologicalOrder,
    IReadOnlyList<string> CyclicNodeIds,
    IReadOnlyList<PipelineDiagnosticDto> Errors,
    IReadOnlyList<PipelineDiagnosticDto> Warnings);

// CRUD DTOs
public sealed record CreatePipelineRequest(
    string Name,
    string? Description = null,
    string Scope = "Generic",
    Guid? ProjectId = null,
    Guid? SceneBoardId = null,
    Guid? MaterialKitId = null,
    Guid? ReelDraftId = null,
    Guid? FilmSequenceId = null,
    bool IsStarterPreset = false,
    PipelineGraphDocument? Graph = null);

public sealed record UpdatePipelineRequest(
    string Name,
    string? Description = null,
    string? Scope = null,
    Guid? SceneBoardId = null,
    Guid? MaterialKitId = null,
    Guid? ReelDraftId = null,
    Guid? FilmSequenceId = null,
    PipelineGraphDocument? Graph = null);

public sealed record PipelineSummaryDto(
    Guid Id,
    Guid ProjectId,
    string Name,
    string? Description,
    string Scope,
    Guid? SceneBoardId,
    Guid? MaterialKitId,
    Guid? ReelDraftId,
    Guid? FilmSequenceId,
    bool IsStarterPreset,
    int SchemaVersion,
    int NodeCount,
    int EdgeCount,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record PipelineDetailDto(
    Guid Id,
    Guid ProjectId,
    string Name,
    string? Description,
    string Scope,
    Guid? SceneBoardId,
    Guid? MaterialKitId,
    Guid? ReelDraftId,
    Guid? FilmSequenceId,
    bool IsStarterPreset,
    int SchemaVersion,
    PipelineGraphDocument Graph,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record ImportPipelineRequest(
    string Name,
    string? Description = null,
    string Scope = "Generic",
    Guid? ProjectId = null,
    Guid? SceneBoardId = null,
    Guid? MaterialKitId = null,
    PipelineGraphDocument? Graph = null);

public sealed record PipelineExportDto(
    string Format,
    int SchemaVersion,
    string Name,
    string? Description,
    string Scope,
    DateTimeOffset ExportedAt,
    PipelineGraphDocument Graph);

public sealed record PipelineStarterDto(
    string Key,
    string Name,
    string Description,
    string Scope,
    PipelineGraphDocument Graph);

// Run DTOs
public sealed record StartPipelineRunRequest(
    string Mode = "Full", // Full | FromNode | ToNode
    string? TargetNodeId = null,
    bool BypassCache = false);

public sealed record ResumePipelineRunRequest(
    bool RetryFailedQueueJobs = true,
    bool BypassCacheFromNode = true);

public sealed record PipelineNodeRunDto(
    Guid Id,
    string NodeId,
    string NodeType,
    Guid? TemplateId,
    string? TemplateSha256,
    string InputHash,
    string Status,
    Guid? JobId,
    Guid? OutputAssetId,
    Guid? OutputClipId,
    string? PreviewUrl,
    double ProgressPct,
    string? ErrorMessage,
    DateTimeOffset? StartedAt,
    DateTimeOffset? CompletedAt);

public sealed record PipelineRunSummaryDto(
    Guid Id,
    Guid PipelineGraphId,
    Guid ProjectId,
    Guid? BatchId,
    string Mode,
    string? TargetNodeId,
    string Status,
    string? ErrorSummary,
    DateTimeOffset StartedAt,
    DateTimeOffset? CompletedAt,
    DateTimeOffset CreatedAt);

public sealed record PipelineRunDetailDto(
    Guid Id,
    Guid PipelineGraphId,
    Guid ProjectId,
    Guid? BatchId,
    string Mode,
    string? TargetNodeId,
    string Status,
    PipelineGraphDocument GraphSnapshot,
    string? ErrorSummary,
    DateTimeOffset StartedAt,
    DateTimeOffset? CompletedAt,
    DateTimeOffset CreatedAt,
    IReadOnlyList<PipelineNodeRunDto> NodeRuns);
