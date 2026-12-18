using System.Text.RegularExpressions;
using ComfyOrchestrator.Api.Infrastructure.Persistence;
using ComfyOrchestrator.Domain.Entities;
using ComfyOrchestrator.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace ComfyOrchestrator.Api.Features.Presets;

public sealed record UpsertPresetRequest(
    string? PackKey,
    string? Category,
    string? Key,
    string Label,
    string PromptFragment,
    string? CameraMetaJson = null,
    int? SortOrder = null,
    Guid? ProjectId = null);

public sealed record ImportPresetsRequest(List<UpsertPresetRequest> Presets);

public static partial class PresetEndpoints
{
    public static IEndpointRouteBuilder MapPresetEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/presets");

        group.MapGet("/", async (StudioDbContext db, string? category, CancellationToken ct) =>
        {
            var q = db.PromptPresets.AsNoTracking().AsQueryable();
            if (!string.IsNullOrWhiteSpace(category))
            {
                if (!Enum.TryParse<PresetCategory>(category, true, out var cat))
                    return Results.BadRequest(new { error = $"Invalid PresetCategory '{category}'." });
                q = q.Where(p => p.Category == cat);
            }

            var list = await q.OrderBy(p => p.SortOrder).ThenBy(p => p.Label).ToListAsync(ct);
            return Results.Ok(list.Select(ToDto));
        });

        group.MapPost("/", async (
            UpsertPresetRequest req,
            StudioDbContext db,
            TimeProvider timeProvider,
            CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(req.Label) || string.IsNullOrWhiteSpace(req.PromptFragment))
                return Results.BadRequest(new { error = "Label and PromptFragment are required." });

            var cat = PresetCategory.Custom;
            if (!string.IsNullOrWhiteSpace(req.Category))
            {
                if (!Enum.TryParse<PresetCategory>(req.Category, true, out var parsed))
                    return Results.BadRequest(new { error = $"Invalid PresetCategory '{req.Category}'." });
                cat = parsed;
            }

            var key = NormalizeKey(string.IsNullOrWhiteSpace(req.Key) ? req.Label : req.Key);
            if (await db.PromptPresets.AnyAsync(p => p.Category == cat && p.Key == key, ct))
                return Results.Conflict(new { error = $"Preset '{cat}:{key}' already exists." });

            var maxSort = await db.PromptPresets.MaxAsync(p => (int?)p.SortOrder, ct) ?? 300;
            var entity = new PromptPreset
            {
                Id = Guid.CreateVersion7(),
                ProjectId = req.ProjectId,
                PackKey = string.IsNullOrWhiteSpace(req.PackKey) ? "custom" : req.PackKey.Trim(),
                Category = cat,
                Key = key,
                Label = req.Label.Trim(),
                PromptFragment = req.PromptFragment.Trim(),
                CameraMetaJson = string.IsNullOrWhiteSpace(req.CameraMetaJson) ? null : req.CameraMetaJson.Trim(),
                IsBuiltIn = false,
                SortOrder = req.SortOrder ?? (maxSort + 10),
                CreatedAt = timeProvider.GetUtcNow()
            };

            db.PromptPresets.Add(entity);
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/presets/{entity.Id}", ToDto(entity));
        });

        group.MapPut("/{id:guid}", async (
            Guid id,
            UpsertPresetRequest req,
            StudioDbContext db,
            CancellationToken ct) =>
        {
            var entity = await db.PromptPresets.FirstOrDefaultAsync(p => p.Id == id, ct);
            if (entity is null) return Results.NotFound();

            if (string.IsNullOrWhiteSpace(req.Label) || string.IsNullOrWhiteSpace(req.PromptFragment))
                return Results.BadRequest(new { error = "Label and PromptFragment are required." });

            if (!string.IsNullOrWhiteSpace(req.Category))
            {
                if (!Enum.TryParse<PresetCategory>(req.Category, true, out var parsed))
                    return Results.BadRequest(new { error = $"Invalid PresetCategory '{req.Category}'." });
                entity.Category = parsed;
            }

            entity.Label = req.Label.Trim();
            entity.PromptFragment = req.PromptFragment.Trim();
            if (!string.IsNullOrWhiteSpace(req.PackKey))
                entity.PackKey = req.PackKey.Trim();
            if (req.CameraMetaJson is not null)
                entity.CameraMetaJson = string.IsNullOrWhiteSpace(req.CameraMetaJson) ? null : req.CameraMetaJson.Trim();
            if (req.SortOrder.HasValue)
                entity.SortOrder = req.SortOrder.Value;

            await db.SaveChangesAsync(ct);
            return Results.Ok(ToDto(entity));
        });

        group.MapDelete("/{id:guid}", async (Guid id, StudioDbContext db, CancellationToken ct) =>
        {
            var entity = await db.PromptPresets.FirstOrDefaultAsync(p => p.Id == id, ct);
            if (entity is null) return Results.NotFound();
            if (entity.IsBuiltIn)
                return Results.BadRequest(new { error = "Built-in film presets cannot be deleted." });

            db.PromptPresets.Remove(entity);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        group.MapGet("/export", async (StudioDbContext db, string? packKey, CancellationToken ct) =>
        {
            var q = db.PromptPresets.AsNoTracking().AsQueryable();
            if (!string.IsNullOrWhiteSpace(packKey))
                q = q.Where(p => p.PackKey == packKey.Trim());
            var list = await q.OrderBy(p => p.SortOrder).ThenBy(p => p.Label).ToListAsync(ct);
            return Results.Ok(new
            {
                packVersion = 1,
                presets = list.Select(ToDto)
            });
        });

        group.MapPost("/import", async (
            ImportPresetsRequest req,
            StudioDbContext db,
            TimeProvider timeProvider,
            CancellationToken ct) =>
        {
            if (req.Presets is null || req.Presets.Count == 0)
                return Results.BadRequest(new { error = "No presets provided." });

            var now = timeProvider.GetUtcNow();
            var created = 0;
            var updated = 0;
            var maxSort = await db.PromptPresets.MaxAsync(p => (int?)p.SortOrder, ct) ?? 300;

            foreach (var item in req.Presets)
            {
                if (string.IsNullOrWhiteSpace(item.Label) || string.IsNullOrWhiteSpace(item.PromptFragment))
                    return Results.BadRequest(new { error = "Every preset requires Label and PromptFragment." });

                var cat = PresetCategory.Custom;
                if (!string.IsNullOrWhiteSpace(item.Category))
                {
                    if (!Enum.TryParse<PresetCategory>(item.Category, true, out var parsed))
                        return Results.BadRequest(new { error = $"Invalid PresetCategory '{item.Category}'." });
                    cat = parsed;
                }

                var key = NormalizeKey(string.IsNullOrWhiteSpace(item.Key) ? item.Label : item.Key);
                var existing = await db.PromptPresets.FirstOrDefaultAsync(p => p.Category == cat && p.Key == key, ct);
                if (existing is not null)
                {
                    existing.Label = item.Label.Trim();
                    existing.PromptFragment = item.PromptFragment.Trim();
                    if (!string.IsNullOrWhiteSpace(item.PackKey)) existing.PackKey = item.PackKey.Trim();
                    if (item.CameraMetaJson is not null)
                        existing.CameraMetaJson = string.IsNullOrWhiteSpace(item.CameraMetaJson) ? null : item.CameraMetaJson.Trim();
                    if (item.SortOrder.HasValue) existing.SortOrder = item.SortOrder.Value;
                    updated++;
                }
                else
                {
                    maxSort += 10;
                    db.PromptPresets.Add(new PromptPreset
                    {
                        Id = Guid.CreateVersion7(),
                        ProjectId = item.ProjectId,
                        PackKey = string.IsNullOrWhiteSpace(item.PackKey) ? "imported" : item.PackKey.Trim(),
                        Category = cat,
                        Key = key,
                        Label = item.Label.Trim(),
                        PromptFragment = item.PromptFragment.Trim(),
                        CameraMetaJson = string.IsNullOrWhiteSpace(item.CameraMetaJson) ? null : item.CameraMetaJson.Trim(),
                        IsBuiltIn = false,
                        SortOrder = item.SortOrder ?? maxSort,
                        CreatedAt = now
                    });
                    created++;
                }
            }

            await db.SaveChangesAsync(ct);
            return Results.Ok(new { createdCount = created, updatedCount = updated });
        });

        return app;
    }

    internal static object ToDto(PromptPreset p) => new
    {
        p.Id,
        p.ProjectId,
        p.PackKey,
        category = p.Category.ToString(),
        p.Key,
        p.Label,
        p.PromptFragment,
        p.CameraMetaJson,
        p.IsBuiltIn,
        p.SortOrder,
        p.CreatedAt
    };

    private static string NormalizeKey(string input)
    {
        var slug = SlugRegex().Replace(input.Trim().ToLowerInvariant(), "-").Trim('-');
        return string.IsNullOrWhiteSpace(slug) ? $"preset-{Guid.NewGuid():N}"[..16] : slug;
    }

    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex SlugRegex();
}
