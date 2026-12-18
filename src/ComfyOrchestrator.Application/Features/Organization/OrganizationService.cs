using ComfyOrchestrator.Application.Abstractions.Persistence;
using ComfyOrchestrator.Application.Common;
using ComfyOrchestrator.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace ComfyOrchestrator.Application.Features.Organization;

public sealed class OrganizationService(IStudioDbContext db, TimeProvider timeProvider)
{
    public async Task<IReadOnlyList<ProjectDto>> GetProjectsAsync(CancellationToken ct = default)
    {
        var items = await db.Projects
            .AsNoTracking()
            .Where(p => p.ArchivedAt == null)
            .OrderBy(p => p.CreatedAt)
            .ToListAsync(ct);

        return items.Select(ToProjectDto).ToList();
    }

    public async Task<ProjectDto> CreateProjectAsync(CreateProjectRequest req, CancellationToken ct = default)
    {
        var p = new Project
        {
            Id = Guid.CreateVersion7(),
            Name = req.Name.Trim(),
            Description = req.Description,
            CreatedAt = timeProvider.GetUtcNow()
        };
        db.Projects.Add(p);
        await db.SaveChangesAsync(ct);
        return ToProjectDto(p);
    }

    public async Task<IReadOnlyList<CollectionDto>> GetCollectionsAsync(Guid? projectId, CancellationToken ct = default)
    {
        var q = db.Collections.AsNoTracking();
        if (projectId.HasValue) q = q.Where(c => c.ProjectId == projectId.Value);
        var items = await q.OrderBy(c => c.SortOrder).ThenBy(c => c.Name).ToListAsync(ct);
        return items.Select(ToCollectionDto).ToList();
    }

    public async Task<CollectionDto> CreateCollectionAsync(CreateCollectionRequest req, CancellationToken ct = default)
    {
        var pid = req.ProjectId ?? StudioDefaults.DefaultProjectId;
        var col = new Collection
        {
            Id = Guid.CreateVersion7(),
            ProjectId = pid,
            Name = req.Name.Trim(),
            Description = req.Description,
            CreatedAt = timeProvider.GetUtcNow()
        };
        db.Collections.Add(col);
        await db.SaveChangesAsync(ct);
        return ToCollectionDto(col);
    }

    public async Task<Result> DeleteCollectionAsync(Guid id, CancellationToken ct = default)
    {
        var col = await db.Collections.FindAsync([id], ct);
        if (col is null) return Result.NotFound("");
        db.Collections.Remove(col);
        await db.SaveChangesAsync(ct);
        return Result.Ok();
    }

    public async Task<IReadOnlyList<TagDto>> GetTagsAsync(CancellationToken ct = default)
    {
        var items = await db.Tags.AsNoTracking().OrderBy(t => t.Name).ToListAsync(ct);
        return items.Select(ToTagDto).ToList();
    }

    public async Task<(TagDto Tag, bool Created)> CreateOrGetTagAsync(CreateTagRequest req, CancellationToken ct = default)
    {
        var name = req.Name.Trim();
        var existing = await db.Tags.FirstOrDefaultAsync(t => t.Name == name, ct);
        if (existing is not null)
            return (ToTagDto(existing), false);

        var tag = new Tag { Id = Guid.CreateVersion7(), Name = name, Color = req.Color };
        db.Tags.Add(tag);
        await db.SaveChangesAsync(ct);
        return (ToTagDto(tag), true);
    }

    private static ProjectDto ToProjectDto(Project p) =>
        new(p.Id, p.Name, p.Description, p.CreatedAt, p.ArchivedAt);

    private static CollectionDto ToCollectionDto(Collection c) =>
        new(c.Id, c.ProjectId, c.Name, c.Description, c.SortOrder, c.CreatedAt,
            c.Project is null ? null : ToProjectDto(c.Project));

    private static TagDto ToTagDto(Tag t) =>
        new(t.Id, t.Name, t.Color);
}
