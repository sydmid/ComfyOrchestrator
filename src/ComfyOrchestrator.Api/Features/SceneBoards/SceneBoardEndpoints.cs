using ComfyOrchestrator.Api.Common;
using ComfyOrchestrator.Application.Features.SceneBoards;

namespace ComfyOrchestrator.Api.Features.SceneBoards;

public static class SceneBoardEndpoints
{
    public static IEndpointRouteBuilder MapSceneBoardEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/scene-boards");

        group.MapGet("/", async (SceneBoardService svc, CancellationToken ct) =>
            Results.Ok(await svc.ListAsync(ct)));

        group.MapPost("/", async (UpsertSceneBoardRequest req, SceneBoardService svc, CancellationToken ct) =>
            (await svc.CreateAsync(req, ct)).ToCreatedResult(b => $"/api/scene-boards/{b.Id}"));

        group.MapGet("/{id:guid}", async (Guid id, SceneBoardService svc, CancellationToken ct) =>
            (await svc.GetByIdAsync(id, ct)).ToHttpResult());

        group.MapPut("/{id:guid}", async (Guid id, UpsertSceneBoardRequest req, SceneBoardService svc, CancellationToken ct) =>
            (await svc.UpdateAsync(id, req, ct)).ToHttpResult());

        group.MapDelete("/{id:guid}", async (Guid id, SceneBoardService svc, CancellationToken ct) =>
            (await svc.DeleteAsync(id, ct)).ToHttpResult());

        // Lookbook Subjects
        group.MapGet("/lookbooks", async (SceneBoardService svc, Guid? sceneBoardId, CancellationToken ct) =>
            Results.Ok(await svc.ListLookbooksAsync(sceneBoardId, ct)));

        group.MapPost("/{id:guid}/lookbooks", async (Guid id, UpsertLookbookSubjectRequest req, SceneBoardService svc, CancellationToken ct) =>
            (await svc.CreateLookbookAsync(id, req, ct)).ToCreatedResult(l => $"/api/scene-boards/lookbooks/{l.Id}"));

        group.MapPut("/lookbooks/{subjectId:guid}", async (Guid subjectId, UpsertLookbookSubjectRequest req, SceneBoardService svc, CancellationToken ct) =>
            (await svc.UpdateLookbookAsync(subjectId, req, ct)).ToHttpResult());

        group.MapDelete("/lookbooks/{subjectId:guid}", async (Guid subjectId, SceneBoardService svc, CancellationToken ct) =>
            (await svc.DeleteLookbookAsync(subjectId, ct)).ToHttpResult());

        // Enqueue Scene Exploration (T2I/T2V/I2V with Lookbook Reference Auto-Binding)
        group.MapPost("/{id:guid}/enqueue-exploration", async (Guid id, EnqueueSceneExplorationRequest req, SceneBoardService svc, CancellationToken ct) =>
            (await svc.EnqueueExplorationAsync(id, req, ct)).ToHttpResult());

        return app;
    }
}
