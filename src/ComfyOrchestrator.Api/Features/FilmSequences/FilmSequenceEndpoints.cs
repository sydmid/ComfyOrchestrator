using ComfyOrchestrator.Api.Common;
using ComfyOrchestrator.Application.Abstractions.Storage;
using ComfyOrchestrator.Application.Features.FilmSequences;

namespace ComfyOrchestrator.Api.Features.FilmSequences;

public static class FilmSequenceEndpoints
{
    public static IEndpointRouteBuilder MapFilmSequenceEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/film-sequences");

        group.MapGet("/profiles", (FilmSequenceService svc) =>
            Results.Ok(svc.GetProfiles()));

        group.MapGet("/", async (FilmSequenceService svc, Guid? sceneBoardId, CancellationToken ct) =>
            Results.Ok(await svc.ListAsync(sceneBoardId, ct)));

        group.MapPost("/", async (CreateFilmSequenceRequest req, FilmSequenceService svc, CancellationToken ct) =>
            (await svc.CreateAsync(req, ct)).ToCreatedResult(s => $"/api/film-sequences/{s.Id}"));

        group.MapGet("/{id:guid}", async (Guid id, FilmSequenceService svc, CancellationToken ct) =>
            (await svc.GetByIdAsync(id, ct)).ToHttpResult());

        group.MapPut("/{id:guid}", async (Guid id, UpdateFilmSequenceRequest req, FilmSequenceService svc, CancellationToken ct) =>
            (await svc.UpdateAsync(id, req, ct)).ToHttpResult());

        group.MapDelete("/{id:guid}", async (Guid id, FilmSequenceService svc, CancellationToken ct) =>
            (await svc.DeleteAsync(id, ct)).ToHttpResult());

        group.MapPost("/{id:guid}/upscale-shots", async (Guid id, UpscaleSequenceShotsRequest req, FilmSequenceService svc, CancellationToken ct) =>
            (await svc.UpscaleShotsAsync(id, req, ct)).ToHttpResult());

        group.MapPost("/{id:guid}/assemble", async (Guid id, AssembleFilmSequenceRequest? req, FilmSequenceService svc, CancellationToken ct) =>
            (await svc.AssembleAsync(id, req, ct)).ToHttpResult());

        group.MapGet("/{id:guid}/video", async (Guid id, FilmSequenceService svc, IBlobStorage blobStorage, HttpContext http, CancellationToken ct) =>
        {
            var res = await svc.GetVideoFileAsync(id, ct);
            return res.IsSuccess
                ? await res.Value.File.ToBlobResultAsync(http, blobStorage, fileDownloadName: res.Value.DownloadName, ct: ct)
                : res.ToHttpResult();
        });

        group.MapGet("/{id:guid}/export.otio", async (Guid id, string? uriMode, FilmSequenceService svc, CancellationToken ct) =>
            (await svc.ExportOtioAsync(id, uriMode, ct)).ToHttpResult(d =>
                Results.File(d.Bytes, d.ContentType, fileDownloadName: d.FileDownloadName)));

        group.MapGet("/{id:guid}/export.edl", async (Guid id, FilmSequenceService svc, CancellationToken ct) =>
            (await svc.ExportEdlAsync(id, ct)).ToHttpResult(d =>
                Results.File(d.Bytes, d.ContentType, fileDownloadName: d.FileDownloadName)));

        group.MapGet("/{id:guid}/export-shotlist.json", async (Guid id, FilmSequenceService svc, CancellationToken ct) =>
            (await svc.ExportShotListAsync(id, ct)).ToHttpResult(d =>
                Results.File(d.Bytes, d.ContentType, fileDownloadName: d.FileDownloadName)));

        return app;
    }
}
