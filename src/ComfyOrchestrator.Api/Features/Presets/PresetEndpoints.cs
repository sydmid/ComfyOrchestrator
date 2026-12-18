using ComfyOrchestrator.Api.Common;
using ComfyOrchestrator.Application.Features.Presets;

namespace ComfyOrchestrator.Api.Features.Presets;

public static class PresetEndpoints
{
    public static IEndpointRouteBuilder MapPresetEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/presets");

        group.MapGet("/", async (PresetService svc, string? category, CancellationToken ct) =>
            (await svc.GetPresetsAsync(category, ct)).ToHttpResult());

        group.MapPost("/", async (UpsertPresetRequest req, PresetService svc, CancellationToken ct) =>
            (await svc.CreatePresetAsync(req, ct)).ToCreatedResult(p => $"/api/presets/{p.Id}"));

        group.MapPut("/{id:guid}", async (Guid id, UpsertPresetRequest req, PresetService svc, CancellationToken ct) =>
            (await svc.UpdatePresetAsync(id, req, ct)).ToHttpResult());

        group.MapDelete("/{id:guid}", async (Guid id, PresetService svc, CancellationToken ct) =>
            (await svc.DeletePresetAsync(id, ct)).ToHttpResult());

        group.MapGet("/export", async (PresetService svc, string? packKey, CancellationToken ct) =>
            Results.Ok(await svc.ExportPresetsAsync(packKey, ct)));

        group.MapPost("/import", async (ImportPresetsRequest req, PresetService svc, CancellationToken ct) =>
            (await svc.ImportPresetsAsync(req, ct)).ToHttpResult());

        return app;
    }
}
