using ComfyOrchestrator.Api.Common;
using ComfyOrchestrator.Application.Features.Taxonomies;

namespace ComfyOrchestrator.Api.Features.Taxonomies;

public static class TaxonomyEndpoints
{
    public static IEndpointRouteBuilder MapTaxonomyEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/taxonomies");

        g.MapGet("/", async (
            TaxonomyService svc,
            string? domain,
            string? groupKey,
            bool? includeInactive,
            CancellationToken ct) =>
        {
            var items = await svc.ListAsync(domain, groupKey, includeInactive ?? false, ct);
            return Results.Ok(items);
        });

        g.MapGet("/{groupKey}", async (
            TaxonomyService svc,
            string groupKey,
            bool? includeInactive,
            CancellationToken ct) =>
        {
            var items = await svc.ListAsync(null, groupKey, includeInactive ?? false, ct);
            return Results.Ok(items);
        });

        g.MapPost("/{groupKey}", async (
            TaxonomyService svc,
            string groupKey,
            UpsertTaxonomyItemRequest req,
            CancellationToken ct) =>
        {
            var res = await svc.CreateAsync(groupKey, req, ct);
            return res.IsSuccess
                ? Results.Created($"/api/taxonomies/{groupKey}/{res.Value!.Id}", res.Value)
                : res.ToHttpResult();
        });

        g.MapPut("/{groupKey}/{id:guid}", async (
            TaxonomyService svc,
            string groupKey,
            Guid id,
            UpsertTaxonomyItemRequest req,
            CancellationToken ct) =>
        {
            var res = await svc.UpdateAsync(groupKey, id, req, ct);
            return res.ToHttpResult();
        });

        g.MapPatch("/{groupKey}/{id:guid}/active", async (
            TaxonomyService svc,
            string groupKey,
            Guid id,
            SetTaxonomyActiveRequest req,
            CancellationToken ct) =>
        {
            var res = await svc.SetActiveAsync(groupKey, id, req.IsActive, ct);
            return res.ToHttpResult();
        });

        g.MapDelete("/{groupKey}/{id:guid}", async (
            TaxonomyService svc,
            string groupKey,
            Guid id,
            CancellationToken ct) =>
        {
            var res = await svc.DeleteAsync(groupKey, id, ct);
            return res.ToHttpResult();
        });

        g.MapPost("/seed-defaults", async (TaxonomyService svc, CancellationToken ct) =>
        {
            var res = await svc.SeedDefaultsAsync(ct);
            return Results.Ok(res);
        });

        g.MapGet("/export", async (TaxonomyService svc, string? domain, CancellationToken ct) =>
        {
            var pack = await svc.ExportAsync(domain, ct);
            return Results.Ok(pack);
        });

        g.MapPost("/import", async (
            TaxonomyService svc,
            ImportTaxonomyPackRequest req,
            CancellationToken ct) =>
        {
            var res = await svc.ImportAsync(req, ct);
            return res.ToHttpResult();
        });

        return app;
    }
}
