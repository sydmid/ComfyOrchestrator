using System.Text;
using ComfyOrchestrator.Api.Common;
using ComfyOrchestrator.Application.Features.MaterialKits;

namespace ComfyOrchestrator.Api.Features.MaterialKits;

public static class MaterialKitEndpoints
{
    public static IEndpointRouteBuilder MapMaterialKitEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/material-kits");

        group.MapPost("/", async (UpsertMaterialKitRequest req, MaterialKitService svc, CancellationToken ct) =>
            (await svc.CreateAsync(req, ct)).ToCreatedResult(k => $"/api/material-kits/{k.Id}"));

        group.MapGet("/", async (MaterialKitService svc, CancellationToken ct) =>
            Results.Ok(await svc.ListAsync(ct)));

        group.MapGet("/{id:guid}", async (Guid id, MaterialKitService svc, CancellationToken ct) =>
            (await svc.GetByIdAsync(id, ct)).ToHttpResult());

        group.MapPut("/{id:guid}", async (Guid id, UpsertMaterialKitRequest req, MaterialKitService svc, CancellationToken ct) =>
            (await svc.UpdateAsync(id, req, ct)).ToHttpResult());

        group.MapDelete("/{id:guid}", async (Guid id, MaterialKitService svc, CancellationToken ct) =>
            (await svc.DeleteAsync(id, ct)).ToHttpResult());

        group.MapPost("/{id:guid}/enqueue-kit", async (Guid id, EnqueueKitRequest req, MaterialKitService svc, CancellationToken ct) =>
            (await svc.EnqueueKitAsync(id, req, ct)).ToHttpResult());

        group.MapGet("/import-template.csv", (MaterialKitService svc) =>
            Results.File(svc.BuildTemplateCsvBytes(), "text/csv; charset=utf-8", "material-kits-template.csv"));

        group.MapPost("/import-csv", async (HttpRequest req, MaterialKitService svc, CancellationToken ct) =>
        {
            string csvContent;
            if (req.HasFormContentType)
            {
                var form = await req.ReadFormAsync(ct);
                var file = form.Files.FirstOrDefault();
                if (file is null)
                    return Results.BadRequest(new { error = "Missing CSV file in multipart form." });
                using var reader = new StreamReader(file.OpenReadStream(), Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
                csvContent = await reader.ReadToEndAsync(ct);
            }
            else if (req.ContentType?.Contains("application/json", StringComparison.OrdinalIgnoreCase) == true)
            {
                var body = await req.ReadFromJsonAsync<ImportCsvBodyRequest>(ct);
                csvContent = body?.CsvText ?? "";
            }
            else
            {
                using var reader = new StreamReader(req.Body, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
                csvContent = await reader.ReadToEndAsync(ct);
            }

            return (await svc.ImportCsvAsync(csvContent, ct)).ToHttpResult();
        }).DisableAntiforgery();

        group.MapPost("/enqueue-bulk", async (EnqueueBulkKitsRequest req, MaterialKitService svc, CancellationToken ct) =>
            (await svc.EnqueueBulkAsync(req, ct)).ToHttpResult());

        return app;
    }
}
