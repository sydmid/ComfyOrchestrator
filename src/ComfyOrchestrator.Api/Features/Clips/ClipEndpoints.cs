using ComfyOrchestrator.Api.Common;
using ComfyOrchestrator.Application.Abstractions.Storage;
using ComfyOrchestrator.Application.Features.Clips;

namespace ComfyOrchestrator.Api.Features.Clips;

public static class ClipEndpoints
{
    public static IEndpointRouteBuilder MapClipEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/clips");

        group.MapGet("/", async (
            ClipService svc,
            string? status,
            string? mediaType,
            string? tag,
            Guid? collection,
            Guid? project,
            string? templateKey,
            Guid? materialKitId,
            Guid? sceneBoardId,
            string? shotArchetype,
            string? q,
            string? sort,
            Guid? cursor,
            int? limit,
            CancellationToken ct) =>
            Results.Ok(await svc.ListAsync(
                status, mediaType, tag, collection, project, templateKey,
                materialKitId, sceneBoardId, shotArchetype, q, sort, cursor, limit, ct)));

        group.MapGet("/paged", async (
            ClipService svc,
            string? status,
            string? mediaType,
            string? tag,
            Guid? collection,
            Guid? collectionId,
            Guid? project,
            string? templateKey,
            Guid? materialKitId,
            Guid? sceneBoardId,
            string? shotArchetype,
            string? q,
            string? cursor,
            int? limit,
            CancellationToken ct) =>
            (await svc.ListPagedAsync(
                status, mediaType, tag, collection, collectionId, project, templateKey,
                materialKitId, sceneBoardId, shotArchetype, q, cursor, limit, ct)).ToHttpResult());

        group.MapGet("/{id:guid}", async (Guid id, ClipService svc, CancellationToken ct) =>
            (await svc.GetByIdAsync(id, ct)).ToHttpResult());

        group.MapPatch("/batch", async (BatchPatchClipsRequest req, ClipService svc, CancellationToken ct) =>
            Results.Ok(await svc.BatchPatchAsync(req, ct)));

        group.MapPatch("/{id:guid}", async (Guid id, PatchClipRequest req, ClipService svc, CancellationToken ct) =>
            (await svc.PatchAsync(id, req, ct)).ToHttpResult());

        group.MapPost("/bulk", async (BulkClipsRequest req, ClipService svc, CancellationToken ct) =>
            Results.Ok(await svc.BulkUpdateAsync(req, ct)));

        group.MapDelete("/{id:guid}", async (Guid id, ClipService svc, CancellationToken ct) =>
            (await svc.DeleteAsync(id, ct)).ToHttpResult());

        group.MapGet("/{id:guid}/video", async (Guid id, ClipService svc, IBlobStorage blobStorage, HttpContext http, CancellationToken ct) =>
        {
            var res = await svc.GetMediaFileAsync(id, ct);
            return res.IsSuccess
                ? await res.Value!.ToBlobResultAsync(http, blobStorage, ct: ct)
                : res.ToHttpResult();
        });

        group.MapGet("/{id:guid}/media", async (Guid id, ClipService svc, IBlobStorage blobStorage, HttpContext http, CancellationToken ct) =>
        {
            var res = await svc.GetMediaFileAsync(id, ct);
            return res.IsSuccess
                ? await res.Value!.ToBlobResultAsync(http, blobStorage, ct: ct)
                : res.ToHttpResult();
        });

        group.MapGet("/{id:guid}/poster", async (Guid id, ClipService svc, IBlobStorage blobStorage, HttpContext http, CancellationToken ct) =>
        {
            var res = await svc.GetPosterFileAsync(id, ct);
            return res.IsSuccess
                ? await res.Value!.ToBlobResultAsync(http, blobStorage, ct: ct)
                : res.ToHttpResult();
        });

        group.MapGet("/{id:guid}/provenance", async (Guid id, ClipService svc, CancellationToken ct) =>
            (await svc.GetProvenanceAsync(id, ct)).ToHttpResult());

        group.MapPost("/{id:guid}/rerun", async (Guid id, RerunClipRequest? req, ClipService svc, CancellationToken ct) =>
            (await svc.RerunAsync(id, req, ct)).ToCreatedResult(j => $"/api/jobs/{j.Id}"));

        group.MapPost("/{id:guid}/extract-frame", async (Guid id, ClipExtractFrameRequest? req, ClipService svc, CancellationToken ct) =>
            (await svc.ExtractFrameAsync(id, req, ct)).ToCreatedResult(a => $"/api/assets/{a.Id}"));

        group.MapPost("/{id:guid}/promote-asset", async (Guid id, ClipService svc, CancellationToken ct) =>
            (await svc.PromoteAssetAsync(id, ct)).ToCreatedResult(a => $"/api/assets/{a.Id}"));

        return app;
    }
}
