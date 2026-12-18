using ComfyOrchestrator.Api.Common;
using ComfyOrchestrator.Application.Features.Templates;

namespace ComfyOrchestrator.Api.Features.Templates;

public static class TemplateEndpoints
{
    public static IEndpointRouteBuilder MapTemplateEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/templates");

        group.MapGet("/schema", (TemplateService svc) =>
            Results.Content(svc.GetSchema(), "application/schema+json"));

        group.MapGet("/server-catalog", async (TemplateService svc, CancellationToken ct) =>
            Results.Ok(await svc.GetServerCatalogAsync(ct)));

        group.MapPost("/validate", (ImportTemplateRequest req, TemplateService svc) =>
            Results.Ok(svc.Validate(req)));

        group.MapPost("/import", async (ImportTemplateRequest req, TemplateService svc, CancellationToken ct) =>
            (await svc.ImportAsync(req, ct)).ToCreatedResult(t => $"/api/templates/{t.Id}"));

        group.MapGet("/", async (TemplateService svc, bool? activeOnly, bool includeInactive = false, CancellationToken ct = default) =>
            Results.Ok(await svc.ListAsync(activeOnly, includeInactive, ct)));

        group.MapPatch("/{id:guid}/active", async (Guid id, SetTemplateActiveRequest req, TemplateService svc, CancellationToken ct) =>
            (await svc.SetActiveAsync(id, req, ct)).ToHttpResult());

        group.MapGet("/{id:guid}", async (Guid id, TemplateService svc, CancellationToken ct) =>
            (await svc.GetByIdAsync(id, ct)).ToHttpResult());

        group.MapPost("/{id:guid}/activate", async (Guid id, TemplateService svc, CancellationToken ct) =>
            (await svc.ActivateAsync(id, ct)).ToHttpResult());

        group.MapPost("/{id:guid}/dry-run", async (Guid id, DryRunTemplateRequest req, TemplateService svc, CancellationToken ct) =>
            (await svc.DryRunAsync(id, req, ct)).ToHttpResult());

        group.MapPost("/{id:guid}/check-server", async (Guid id, TemplateService svc, CancellationToken ct) =>
            (await svc.CheckServerAsync(id, ct)).ToHttpResult());

        group.MapPost("/{id:guid}/smoke-test", async (Guid id, SmokeTestTemplateRequest? req, TemplateService svc, CancellationToken ct) =>
            (await svc.SmokeTestAsync(id, req, ct)).ToCreatedResult(r => $"/api/jobs/{r.JobId}"));

        return app;
    }
}
