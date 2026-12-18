using ComfyOrchestrator.Api.Infrastructure.Persistence;
using ComfyOrchestrator.Api.Infrastructure.Storage;
using ComfyOrchestrator.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace ComfyOrchestrator.Api.Features.Organization;

public sealed record CreateProjectRequest(string Name, string? Description);
public sealed record CreateCollectionRequest(string Name, string? Description, Guid? ProjectId);
public sealed record CreateTagRequest(string Name, string? Color);

public static class OrganizationEndpoints
{
    public static IEndpointRouteBuilder MapOrganizationEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/projects", async (StudioDbContext db, CancellationToken ct) =>
            Results.Ok(await db.Projects.AsNoTracking().Where(p => p.ArchivedAt == null).OrderBy(p => p.CreatedAt).ToListAsync(ct)));

        app.MapPost("/api/projects", async (CreateProjectRequest req, StudioDbContext db, TimeProvider timeProvider, CancellationToken ct) =>
        {
            var p = new Project { Id = Guid.CreateVersion7(), Name = req.Name.Trim(), Description = req.Description, CreatedAt = timeProvider.GetUtcNow() };
            db.Projects.Add(p);
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/projects/{p.Id}", p);
        });

        app.MapGet("/api/collections", async (StudioDbContext db, Guid? projectId, CancellationToken ct) =>
        {
            var q = db.Collections.AsNoTracking();
            if (projectId.HasValue) q = q.Where(c => c.ProjectId == projectId.Value);
            return Results.Ok(await q.OrderBy(c => c.SortOrder).ThenBy(c => c.Name).ToListAsync(ct));
        });

        app.MapPost("/api/collections", async (CreateCollectionRequest req, StudioDbContext db, TimeProvider timeProvider, CancellationToken ct) =>
        {
            var pid = req.ProjectId ?? StorageInitializer.DefaultProjectId;
            var col = new Collection { Id = Guid.CreateVersion7(), ProjectId = pid, Name = req.Name.Trim(), Description = req.Description, CreatedAt = timeProvider.GetUtcNow() };
            db.Collections.Add(col);
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/collections/{col.Id}", col);
        });

        app.MapDelete("/api/collections/{id:guid}", async (Guid id, StudioDbContext db, CancellationToken ct) =>
        {
            var col = await db.Collections.FindAsync([id], ct);
            if (col is null) return Results.NotFound();
            db.Collections.Remove(col);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        app.MapGet("/api/tags", async (StudioDbContext db, CancellationToken ct) =>
            Results.Ok(await db.Tags.AsNoTracking().OrderBy(t => t.Name).ToListAsync(ct)));

        app.MapPost("/api/tags", async (CreateTagRequest req, StudioDbContext db, CancellationToken ct) =>
        {
            var name = req.Name.Trim();
            var existing = await db.Tags.FirstOrDefaultAsync(t => t.Name == name, ct);
            if (existing is not null) return Results.Ok(existing);
            var tag = new Tag { Id = Guid.CreateVersion7(), Name = name, Color = req.Color };
            db.Tags.Add(tag);
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/tags/{tag.Id}", tag);
        });

        return app;
    }
}
