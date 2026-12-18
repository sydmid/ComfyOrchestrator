using ComfyOrchestrator.Api.Common;
using ComfyOrchestrator.Application.Features.Organization;

namespace ComfyOrchestrator.Api.Features.Organization;

public static class OrganizationEndpoints
{
    public static IEndpointRouteBuilder MapOrganizationEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/projects", async (OrganizationService svc, CancellationToken ct) =>
            Results.Ok(await svc.GetProjectsAsync(ct)));

        app.MapPost("/api/projects", async (CreateProjectRequest req, OrganizationService svc, CancellationToken ct) =>
        {
            var created = await svc.CreateProjectAsync(req, ct);
            return Results.Created($"/api/projects/{created.Id}", created);
        });

        app.MapGet("/api/collections", async (OrganizationService svc, Guid? projectId, CancellationToken ct) =>
            Results.Ok(await svc.GetCollectionsAsync(projectId, ct)));

        app.MapPost("/api/collections", async (CreateCollectionRequest req, OrganizationService svc, CancellationToken ct) =>
        {
            var created = await svc.CreateCollectionAsync(req, ct);
            return Results.Created($"/api/collections/{created.Id}", created);
        });

        app.MapDelete("/api/collections/{id:guid}", async (Guid id, OrganizationService svc, CancellationToken ct) =>
            (await svc.DeleteCollectionAsync(id, ct)).ToHttpResult());

        app.MapGet("/api/tags", async (OrganizationService svc, CancellationToken ct) =>
            Results.Ok(await svc.GetTagsAsync(ct)));

        app.MapPost("/api/tags", async (CreateTagRequest req, OrganizationService svc, CancellationToken ct) =>
        {
            var (tag, created) = await svc.CreateOrGetTagAsync(req, ct);
            return created
                ? Results.Created($"/api/tags/{tag.Id}", tag)
                : Results.Ok(tag);
        });

        return app;
    }
}
