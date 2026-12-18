using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using ComfyOrchestrator.Api.Infrastructure.Persistence;
using ComfyOrchestrator.Comfy;
using ComfyOrchestrator.Domain.Entities;
using ComfyOrchestrator.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace ComfyOrchestrator.Api.Features.Templates;

public sealed record ImportTemplateRequest(
    string WorkflowJson,
    string DescriptorJson,
    bool Activate = true,
    string? Notes = null);

public sealed record DryRunTemplateRequest(
    Dictionary<string, JsonNode?> Parameters,
    Dictionary<string, List<Guid>>? Assets = null);

public sealed record SetTemplateActiveRequest(bool IsActive);

public sealed record SetTemplateActiveResponse(Guid Id, bool IsActive, DateTimeOffset UpdatedAtUtc);

public static class TemplateEndpoints
{
    public static IEndpointRouteBuilder MapTemplateEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/templates");

        group.MapGet("/schema", () => Results.Content(TemplateDescriptorSchema.V1, "application/schema+json"));

        group.MapPost("/validate", (ImportTemplateRequest req) =>
        {
            var res = TemplateValidator.Validate(req.WorkflowJson, req.DescriptorJson);
            return Results.Ok(new
            {
                isValid = res.IsValid,
                errors = res.Errors,
                warnings = res.Warnings
            });
        });

        group.MapPost("/import", async (
            ImportTemplateRequest req,
            StudioDbContext db,
            TimeProvider timeProvider,
            CancellationToken ct) =>
        {
            var res = TemplateValidator.Validate(req.WorkflowJson, req.DescriptorJson);
            if (!res.IsValid || res.Descriptor is null)
            {
                return Results.BadRequest(new
                {
                    error = "Template validation failed",
                    errors = res.Errors,
                    warnings = res.Warnings
                });
            }

            var desc = res.Descriptor;
            var sha = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(req.WorkflowJson)));

            var existingVersions = await db.WorkflowTemplates
                .Where(t => t.Key == desc.Key)
                .ToListAsync(ct);

            var nextVersion = existingVersions.Count == 0 ? 1 : existingVersions.Max(t => t.Version) + 1;
            if (req.Activate)
            {
                foreach (var old in existingVersions.Where(t => t.IsActive))
                    old.IsActive = false;
            }

            var kind = desc.Kind.ToLowerInvariant() switch
            {
                "t2v" => TemplateKind.T2v,
                "i2v" => TemplateKind.I2v,
                "r2v" => TemplateKind.R2v,
                _ => TemplateKind.Other
            };

            var entity = new WorkflowTemplate
            {
                Id = Guid.CreateVersion7(),
                Key = desc.Key,
                Version = nextVersion,
                Kind = kind,
                DisplayName = desc.DisplayName ?? desc.Key,
                WorkflowJson = req.WorkflowJson,
                WorkflowSha256 = sha,
                DescriptorJson = req.DescriptorJson,
                DescriptorSchemaVersion = desc.SchemaVersion,
                IsActive = req.Activate,
                Notes = req.Notes,
                CreatedAt = timeProvider.GetUtcNow()
            };

            db.WorkflowTemplates.Add(entity);
            await db.SaveChangesAsync(ct);

            return Results.Created($"/api/templates/{entity.Id}", ToDto(entity, res.Warnings));
        });

        group.MapGet("/", async (StudioDbContext db, bool? activeOnly, bool includeInactive = false, CancellationToken ct = default) =>
        {
            var q = db.WorkflowTemplates.AsNoTracking();
            if (activeOnly == true || !includeInactive) q = q.Where(t => t.IsActive);
            var list = await q.OrderBy(t => t.Key).ThenByDescending(t => t.Version).ToListAsync(ct);
            return Results.Ok(list.Select(t => ToDto(t, null)));
        });

        group.MapPatch("/{id:guid}/active", async (Guid id, SetTemplateActiveRequest req, StudioDbContext db, TimeProvider timeProvider, CancellationToken ct) =>
        {
            var target = await db.WorkflowTemplates.FirstOrDefaultAsync(x => x.Id == id, ct);
            if (target is null) return Results.NotFound();

            if (target.IsActive != req.IsActive)
            {
                target.IsActive = req.IsActive;
                await db.SaveChangesAsync(ct);
            }

            return Results.Ok(new SetTemplateActiveResponse(target.Id, target.IsActive, timeProvider.GetUtcNow()));
        });

        group.MapGet("/{id:guid}", async (Guid id, StudioDbContext db, CancellationToken ct) =>
        {
            var t = await db.WorkflowTemplates.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
            return t is null ? Results.NotFound() : Results.Ok(ToDetailDto(t));
        });

        group.MapPost("/{id:guid}/activate", async (Guid id, StudioDbContext db, CancellationToken ct) =>
        {
            var target = await db.WorkflowTemplates.FirstOrDefaultAsync(x => x.Id == id, ct);
            if (target is null) return Results.NotFound();

            var siblings = await db.WorkflowTemplates.Where(x => x.Key == target.Key && x.IsActive).ToListAsync(ct);
            foreach (var s in siblings) s.IsActive = false;
            target.IsActive = true;
            await db.SaveChangesAsync(ct);
            return Results.Ok(ToDto(target, null));
        });

        group.MapPost("/{id:guid}/dry-run", async (Guid id, DryRunTemplateRequest req, StudioDbContext db, CancellationToken ct) =>
        {
            var t = await db.WorkflowTemplates.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
            if (t is null) return Results.NotFound();

            var wf = JsonNode.Parse(t.WorkflowJson)!.AsObject();
            var desc = JsonSerializer.Deserialize<WorkflowTemplateDescriptor>(t.DescriptorJson, TemplateJsonOptions.Default)!;

            var mediaRefs = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
            if (req.Assets is not null)
            {
                var allIds = req.Assets.Values.SelectMany(x => x).Distinct().ToList();
                var assets = await db.Assets.AsNoTracking()
                    .Where(a => allIds.Contains(a.Id) && a.DeletedAt == null)
                    .ToDictionaryAsync(a => a.Id, ct);

                foreach (var (role, ids) in req.Assets)
                {
                    var names = new List<string>();
                    foreach (var aid in ids)
                    {
                        if (!assets.TryGetValue(aid, out var asset))
                            return Results.BadRequest(new { error = $"Asset {aid} not found." });
                        var ext = Path.GetExtension(asset.OriginalFileName);
                        names.Add($"{asset.Sha256[..16]}{ext}");
                    }
                    mediaRefs[role] = names;
                }
            }

            try
            {
                var bound = TemplateBinder.Bind(wf, desc, req.Parameters, mediaRefs);
                return Results.Ok(new
                {
                    workflow = bound.Workflow,
                    writes = bound.Writes.Select(w => new { w.Address, w.OldValue, w.NewValue }),
                    resolvedParams = bound.ResolvedParams
                });
            }
            catch (TemplateBindException ex)
            {
                return Results.BadRequest(new { error = ex.Message });
            }
        });

        group.MapPost("/{id:guid}/check-server", async (Guid id, StudioDbContext db, IComfyUiClient comfy, CancellationToken ct) =>
        {
            var t = await db.WorkflowTemplates.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
            if (t is null) return Results.NotFound();

            var wf = JsonNode.Parse(t.WorkflowJson)!.AsObject();
            var objInfo = await comfy.GetObjectInfoAsync(ct);

            var requiredClasses = wf.Select(kv => kv.Value?["class_type"]?.GetValue<string>())
                .Where(c => !string.IsNullOrEmpty(c))
                .Distinct(StringComparer.Ordinal)
                .Cast<string>()
                .ToList();

            var missing = requiredClasses.Where(c => !objInfo.ContainsKey(c)).ToList();
            return Results.Ok(new
            {
                compatible = missing.Count == 0,
                requiredClasses,
                missingClasses = missing
            });
        });

        return app;
    }

    private static object ToDto(WorkflowTemplate t, IReadOnlyList<string>? warnings)
    {
        var desc = JsonSerializer.Deserialize<WorkflowTemplateDescriptor>(t.DescriptorJson, TemplateJsonOptions.Default);
        return new
        {
            t.Id,
            t.Key,
            t.Version,
            kind = t.Kind.ToString().ToLowerInvariant(),
            t.DisplayName,
            t.IsActive,
            t.Notes,
            t.CreatedAt,
            descriptor = desc,
            warnings
        };
    }

    private static object ToDetailDto(WorkflowTemplate t)
    {
        var desc = JsonSerializer.Deserialize<WorkflowTemplateDescriptor>(t.DescriptorJson, TemplateJsonOptions.Default);
        return new
        {
            t.Id,
            t.Key,
            t.Version,
            kind = t.Kind.ToString().ToLowerInvariant(),
            t.DisplayName,
            t.IsActive,
            t.Notes,
            t.CreatedAt,
            t.WorkflowSha256,
            workflow = JsonNode.Parse(t.WorkflowJson),
            descriptor = desc
        };
    }
}
