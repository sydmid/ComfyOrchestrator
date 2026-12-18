namespace ComfyOrchestrator.Application.Features.Organization;

public sealed record CreateProjectRequest(string Name, string? Description);
public sealed record CreateCollectionRequest(string Name, string? Description, Guid? ProjectId);
public sealed record CreateTagRequest(string Name, string? Color);

public sealed record ProjectDto(
    Guid Id,
    string Name,
    string? Description,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ArchivedAt);

public sealed record CollectionDto(
    Guid Id,
    Guid ProjectId,
    string Name,
    string? Description,
    int SortOrder,
    DateTimeOffset CreatedAt,
    ProjectDto? Project);

public sealed record TagDto(
    Guid Id,
    string Name,
    string? Color);
