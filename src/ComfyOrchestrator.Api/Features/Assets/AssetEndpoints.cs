using ComfyOrchestrator.Api.Common;
using ComfyOrchestrator.Application.Abstractions.Storage;
using ComfyOrchestrator.Application.Abstractions.Taxonomies;
using ComfyOrchestrator.Application.Features.Assets;
using ComfyOrchestrator.Domain.Entities;
using Microsoft.AspNetCore.Http.Features;

namespace ComfyOrchestrator.Api.Features.Assets;

public static class AssetEndpoints
{
    public static IEndpointRouteBuilder MapAssetEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/assets");

        group.MapPost("/", async (
            HttpRequest req,
            AssetService svc,
            ITaxonomyRegistry taxonomy,
            CancellationToken ct) =>
        {
            var maxFeature = req.HttpContext.Features.Get<IHttpMaxRequestBodySizeFeature>();
            if (maxFeature is { IsReadOnly: false })
                maxFeature.MaxRequestBodySize = 512L * 1024 * 1024; // 512 MB for Phase-2 video refs

            if (!req.HasFormContentType)
                return Results.BadRequest(new { error = "Expected multipart/form-data." });

            var form = await req.ReadFormAsync(ct);
            var files = form.Files;
            if (files.Count == 0)
                return Results.BadRequest(new { error = "No file uploaded." });

            Guid? projectId = Guid.TryParse(form["projectId"].FirstOrDefault(), out var pid) ? pid : null;
            Guid? materialKitId = Guid.TryParse(form["materialKitId"].FirstOrDefault(), out var mkid) ? mkid : null;
            var suggestedArchetype = taxonomy.ResolveCode(TaxonomyGroups.ShotArchetype, form["suggestedArchetype"].FirstOrDefault());
            var isReusableMotionRef = string.Equals(form["isReusableMotionRef"].FirstOrDefault(), "true", StringComparison.OrdinalIgnoreCase);
            Guid? sceneBoardId = Guid.TryParse(form["sceneBoardId"].FirstOrDefault(), out var sbid) ? sbid : null;
            Guid? lookbookSubjectId = Guid.TryParse(form["lookbookSubjectId"].FirstOrDefault(), out var lbid) ? lbid : null;
            var shotCode = form["shotCode"].FirstOrDefault();
            if (string.IsNullOrWhiteSpace(shotCode)) shotCode = null;

            var meta = new UploadAssetMetadata(
                projectId,
                materialKitId,
                suggestedArchetype,
                isReusableMotionRef,
                sceneBoardId,
                lookbookSubjectId,
                shotCode);

            var created = new List<AssetDto>();
            foreach (var file in files)
            {
                await using var stream = file.OpenReadStream();
                var dto = await svc.SaveUploadedAssetAsync(
                    stream,
                    file.FileName,
                    file.ContentType ?? "application/octet-stream",
                    meta,
                    ct);
                created.Add(dto);
            }

            return created.Count == 1
                ? Results.Created($"/api/assets/{created[0].Id}", created[0])
                : Results.Ok(created);
        }).DisableAntiforgery();

        group.MapGet("/", async (
            AssetService svc,
            string? mediaType,
            Guid? materialKitId,
            Guid? sceneBoardId,
            string? q,
            string? tag,
            Guid? cursor,
            int? limit,
            CancellationToken ct) =>
            Results.Ok(await svc.ListAsync(mediaType, materialKitId, sceneBoardId, q, tag, cursor, limit, ct)));

        group.MapGet("/{id:guid}", async (Guid id, AssetService svc, CancellationToken ct) =>
            (await svc.GetByIdAsync(id, ct)).ToHttpResult());

        group.MapPatch("/{id:guid}", async (Guid id, PatchAssetRequest req, AssetService svc, CancellationToken ct) =>
            (await svc.PatchAsync(id, req, ct)).ToHttpResult());

        group.MapDelete("/{id:guid}", async (Guid id, AssetService svc, CancellationToken ct) =>
            (await svc.DeleteAsync(id, ct)).ToHttpResult());

        group.MapGet("/{id:guid}/content", async (Guid id, AssetService svc, IBlobStorage blobStorage, HttpContext http, CancellationToken ct) =>
        {
            var res = await svc.GetContentFileAsync(id, ct);
            return res.IsSuccess
                ? await res.Value!.ToBlobResultAsync(http, blobStorage, ct: ct)
                : res.ToHttpResult();
        });

        group.MapGet("/{id:guid}/thumb", async (Guid id, AssetService svc, IBlobStorage blobStorage, HttpContext http, CancellationToken ct) =>
        {
            var res = await svc.GetThumbFileAsync(id, ct);
            return res.IsSuccess
                ? await res.Value!.ToBlobResultAsync(http, blobStorage, ct: ct)
                : res.ToHttpResult();
        });

        group.MapPost("/from-clip", async (ExtractFrameRequest req, AssetService svc, CancellationToken ct) =>
            (await svc.CreateFromClipAsync(req, ct)).ToCreatedResult(a => $"/api/assets/{a.Id}"));

        group.MapPost("/{id:guid}/capture-frame", async (Guid id, CaptureAssetFrameRequest? req, AssetService svc, CancellationToken ct) =>
            (await svc.CaptureFrameFromAssetAsync(id, req ?? new CaptureAssetFrameRequest(), ct)).ToCreatedResult(a => $"/api/assets/{a.Id}"));

        return app;
    }
}
