using System.Text;
using System.Text.Json;
using ComfyOrchestrator.Api.Common;
using ComfyOrchestrator.Application.Features.Pipelines;

namespace ComfyOrchestrator.Api.Features.Pipelines;

public static class PipelineEndpoints
{
    public static IEndpointRouteBuilder MapPipelineEndpoints(this IEndpointRouteBuilder app)
    {
        var pipelines = app.MapGroup("/api/pipelines");

        pipelines.MapGet("/starters", (string? scope, PipelineService svc) =>
            Results.Ok(svc.GetStarters(scope)));

        pipelines.MapGet("/", async (string? scope, Guid? sceneBoardId, Guid? materialKitId, PipelineService svc, CancellationToken ct) =>
            Results.Ok(await svc.ListAsync(scope, sceneBoardId, materialKitId, ct)));

        pipelines.MapPost("/", async (CreatePipelineRequest req, PipelineService svc, CancellationToken ct) =>
            (await svc.CreateAsync(req, ct)).ToCreatedResult(p => $"/api/pipelines/{p.Id}"));

        pipelines.MapPost("/import", async (ImportPipelineRequest req, PipelineService svc, CancellationToken ct) =>
            (await svc.ImportAsync(req, ct)).ToCreatedResult(p => $"/api/pipelines/{p.Id}"));

        pipelines.MapGet("/{id:guid}", async (Guid id, PipelineService svc, CancellationToken ct) =>
            (await svc.GetByIdAsync(id, ct)).ToHttpResult());

        pipelines.MapPut("/{id:guid}", async (Guid id, UpdatePipelineRequest req, PipelineService svc, CancellationToken ct) =>
            (await svc.UpdateAsync(id, req, ct)).ToHttpResult());

        pipelines.MapDelete("/{id:guid}", async (Guid id, PipelineService svc, CancellationToken ct) =>
            (await svc.DeleteAsync(id, ct)).ToHttpResult());

        pipelines.MapGet("/{id:guid}/export.json", async (Guid id, PipelineService svc, CancellationToken ct) =>
            (await svc.ExportAsync(id, ct)).ToHttpResult(export =>
            {
                var bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(export, new JsonSerializerOptions(PipelineJsonOptions.Default)
                {
                    WriteIndented = true
                }));
                var safeName = string.Concat(export.Name.Select(c => char.IsLetterOrDigit(c) || c is '-' or '_' ? c : '_')).Trim('_');
                if (string.IsNullOrWhiteSpace(safeName)) safeName = "pipeline";
                return Results.File(bytes, "application/json", $"{safeName}.pipeline.json");
            }));

        pipelines.MapPost("/{id:guid}/validate", async (Guid id, PipelineGraphDocument? graphOverride, PipelineService svc, CancellationToken ct) =>
            (await svc.ValidateAsync(id, graphOverride, ct)).ToHttpResult());

        pipelines.MapPost("/{id:guid}/run", async (Guid id, StartPipelineRunRequest? req, PipelineService svc, CancellationToken ct) =>
            (await svc.StartRunAsync(id, req, ct)).ToCreatedResult(r => $"/api/pipeline-runs/{r.Id}"));

        pipelines.MapGet("/{id:guid}/runs", async (Guid id, PipelineService svc, CancellationToken ct) =>
            (await svc.ListRunsAsync(id, ct)).ToHttpResult());

        var runs = app.MapGroup("/api/pipeline-runs");

        runs.MapGet("/{runId:guid}", async (Guid runId, PipelineService svc, CancellationToken ct) =>
            (await svc.GetRunByIdAsync(runId, ct)).ToHttpResult());

        runs.MapPost("/{runId:guid}/cancel", async (Guid runId, PipelineService svc, CancellationToken ct) =>
            (await svc.CancelRunAsync(runId, ct)).ToHttpResult());

        runs.MapPost("/{runId:guid}/resume-from/{nodeId}", async (Guid runId, string nodeId, ResumePipelineRunRequest? req, PipelineService svc, CancellationToken ct) =>
            (await svc.ResumeFromNodeAsync(runId, nodeId, req, ct)).ToHttpResult());

        return app;
    }
}
