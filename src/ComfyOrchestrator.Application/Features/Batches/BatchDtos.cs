using System.Text.Json.Nodes;

namespace ComfyOrchestrator.Application.Features.Batches;

public sealed record BatchPreviewJobDto(
    string? Label,
    Dictionary<string, JsonNode?> Params,
    Dictionary<string, List<Guid>> Assets);

public sealed record BatchPreviewResponse(
    int Count,
    int CappedAt,
    IReadOnlyList<BatchPreviewJobDto> Jobs,
    IReadOnlyList<string> Warnings);

public sealed record CreateBatchResponse(
    Guid Id,
    string Name,
    int JobCount,
    DateTimeOffset CreatedAt,
    IReadOnlyList<Guid> JobIds);

public sealed record BatchDetailResponse(
    Guid Id,
    string Name,
    Guid ProjectId,
    Guid TemplateId,
    int JobCount,
    DateTimeOffset CreatedAt,
    IReadOnlyDictionary<string, int> Counts);

public sealed record CancelBatchResponse(
    int Cancelled,
    int TotalAffected);
