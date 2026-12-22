using ComfyOrchestrator.Api.Common;
using ComfyOrchestrator.Application.Abstractions.Storage;
using ComfyOrchestrator.Application.Features.Reels;

namespace ComfyOrchestrator.Api.Features.Reels;

public static class ReelEndpoints
{
    public static IEndpointRouteBuilder MapReelEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/reels");

        group.MapGet("/recipes", async (ReelService svc, CancellationToken ct) =>
            Results.Ok(await svc.GetRecipesAsync(ct)));

        group.MapPost("/recipes", async (UpsertReelRecipeRequest req, ReelService svc, CancellationToken ct) =>
            (await svc.CreateRecipeAsync(req, ct)).ToCreatedResult(r => $"/api/reels/recipes/{r.Id}"));

        group.MapPut("/recipes/{slug}", async (string slug, UpsertReelRecipeRequest req, ReelService svc, CancellationToken ct) =>
            (await svc.UpdateRecipeAsync(slug, req, ct)).ToHttpResult());

        group.MapDelete("/recipes/{slug}", async (string slug, ReelService svc, CancellationToken ct) =>
            (await svc.DeleteRecipeAsync(slug, ct)).ToHttpResult());

        group.MapPost("/auto-draft", async (AutoDraftReelRequest req, ReelService svc, CancellationToken ct) =>
            (await svc.AutoDraftAsync(req, ct)).ToCreatedResult(r => $"/api/reels/{r.Id}"));

        group.MapGet("/", async (ReelService svc, Guid? materialKitId, CancellationToken ct) =>
            Results.Ok(await svc.ListAsync(materialKitId, ct)));

        group.MapGet("/{id:guid}", async (Guid id, ReelService svc, CancellationToken ct) =>
            (await svc.GetByIdAsync(id, ct)).ToHttpResult());

        group.MapPut("/{id:guid}/slots", async (Guid id, UpdateReelSlotsRequest req, ReelService svc, CancellationToken ct) =>
            (await svc.UpdateSlotsAsync(id, req, ct)).ToHttpResult());

        group.MapDelete("/{id:guid}", async (Guid id, ReelService svc, CancellationToken ct) =>
            (await svc.DeleteAsync(id, ct)).ToHttpResult());

        group.MapPost("/{id:guid}/upscale-clips", async (Guid id, UpscaleReelClipsRequest req, ReelService svc, CancellationToken ct) =>
            (await svc.UpscaleClipsAsync(id, req, ct)).ToHttpResult());

        group.MapPost("/{id:guid}/assemble", async (Guid id, AssembleReelRequest? req, ReelService svc, CancellationToken ct) =>
            (await svc.AssembleAsync(id, req, ct)).ToHttpResult());

        group.MapGet("/{id:guid}/video", async (Guid id, ReelService svc, IBlobStorage blobStorage, HttpContext http, CancellationToken ct) =>
        {
            var res = await svc.GetVideoFileAsync(id, ct);
            return res.IsSuccess
                ? await res.Value.File.ToBlobResultAsync(http, blobStorage, fileDownloadName: res.Value.DownloadName, ct: ct)
                : res.ToHttpResult();
        });

        group.MapGet("/{id:guid}/cue-sheet", async (Guid id, ReelService svc, CancellationToken ct) =>
            (await svc.GetCueSheetAsync(id, ct)).ToHttpResult());

        return app;
    }
}
