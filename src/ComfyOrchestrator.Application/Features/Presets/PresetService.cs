using System.Text.RegularExpressions;
using ComfyOrchestrator.Application.Abstractions.Persistence;
using ComfyOrchestrator.Application.Abstractions.Taxonomies;
using ComfyOrchestrator.Application.Common;
using ComfyOrchestrator.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace ComfyOrchestrator.Application.Features.Presets;

public sealed partial class PresetService(
    IStudioDbContext db,
    ITaxonomyRegistry taxonomy,
    TimeProvider timeProvider)
{
    public async Task<Result<IReadOnlyList<PresetDto>>> GetPresetsAsync(string? category, CancellationToken ct = default)
    {
        var q = db.PromptPresets.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(category))
        {
            var cat = taxonomy.ResolveCode(TaxonomyGroups.PresetCategory, category);
            if (cat is null)
                return Result<IReadOnlyList<PresetDto>>.Validation($"Invalid PresetCategory '{category}'.");
            q = q.Where(p => p.Category == cat);
        }

        var list = await q.OrderBy(p => p.SortOrder).ThenBy(p => p.Label).ToListAsync(ct);
        return Result<IReadOnlyList<PresetDto>>.Ok(list.Select(ToDto).ToList());
    }

    public async Task<Result<PresetDto>> CreatePresetAsync(UpsertPresetRequest req, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(req.Label) || string.IsNullOrWhiteSpace(req.PromptFragment))
            return Result<PresetDto>.Validation("Label and PromptFragment are required.");

        var cat = "Custom";
        if (!string.IsNullOrWhiteSpace(req.Category))
        {
            var parsed = taxonomy.ResolveCode(TaxonomyGroups.PresetCategory, req.Category);
            if (parsed is null)
                return Result<PresetDto>.Validation($"Invalid PresetCategory '{req.Category}'.");
            cat = parsed;
        }

        var key = NormalizeKey(string.IsNullOrWhiteSpace(req.Key) ? req.Label : req.Key);
        if (await db.PromptPresets.AnyAsync(p => p.Category == cat && p.Key == key, ct))
            return Result<PresetDto>.Conflict($"Preset '{cat}:{key}' already exists.");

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
        return Result<PresetDto>.Ok(ToDto(entity));
    }

    public async Task<Result<PresetDto>> UpdatePresetAsync(Guid id, UpsertPresetRequest req, CancellationToken ct = default)
    {
        var entity = await db.PromptPresets.FirstOrDefaultAsync(p => p.Id == id, ct);
        if (entity is null) return Result<PresetDto>.NotFound("");

        if (string.IsNullOrWhiteSpace(req.Label) || string.IsNullOrWhiteSpace(req.PromptFragment))
            return Result<PresetDto>.Validation("Label and PromptFragment are required.");

        if (!string.IsNullOrWhiteSpace(req.Category))
        {
            var parsed = taxonomy.ResolveCode(TaxonomyGroups.PresetCategory, req.Category);
            if (parsed is null)
                return Result<PresetDto>.Validation($"Invalid PresetCategory '{req.Category}'.");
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
        return Result<PresetDto>.Ok(ToDto(entity));
    }

    public async Task<Result> DeletePresetAsync(Guid id, CancellationToken ct = default)
    {
        var entity = await db.PromptPresets.FirstOrDefaultAsync(p => p.Id == id, ct);
        if (entity is null) return Result.NotFound("");
        if (entity.IsBuiltIn)
            return Result.Validation("Built-in film presets cannot be deleted.");

        db.PromptPresets.Remove(entity);
        await db.SaveChangesAsync(ct);
        return Result.Ok();
    }

    public async Task<PresetExportDto> ExportPresetsAsync(string? packKey, CancellationToken ct = default)
    {
        var q = db.PromptPresets.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(packKey))
            q = q.Where(p => p.PackKey == packKey.Trim());
        var list = await q.OrderBy(p => p.SortOrder).ThenBy(p => p.Label).ToListAsync(ct);
        return new PresetExportDto(1, list.Select(ToDto).ToList());
    }

    public async Task<Result<ImportPresetsResultDto>> ImportPresetsAsync(ImportPresetsRequest req, CancellationToken ct = default)
    {
        if (req.Presets is null || req.Presets.Count == 0)
            return Result<ImportPresetsResultDto>.Validation("No presets provided.");

        var now = timeProvider.GetUtcNow();
        var created = 0;
        var updated = 0;
        var maxSort = await db.PromptPresets.MaxAsync(p => (int?)p.SortOrder, ct) ?? 300;

        foreach (var item in req.Presets)
        {
            if (string.IsNullOrWhiteSpace(item.Label) || string.IsNullOrWhiteSpace(item.PromptFragment))
                return Result<ImportPresetsResultDto>.Validation("Every preset requires Label and PromptFragment.");

            var cat = "Custom";
            if (!string.IsNullOrWhiteSpace(item.Category))
            {
                var parsed = taxonomy.ResolveCode(TaxonomyGroups.PresetCategory, item.Category);
                if (parsed is null)
                    return Result<ImportPresetsResultDto>.Validation($"Invalid PresetCategory '{item.Category}'.");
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
        return Result<ImportPresetsResultDto>.Ok(new ImportPresetsResultDto(created, updated));
    }

    public static PresetDto ToDto(PromptPreset p) => new(
        p.Id,
        p.ProjectId,
        p.PackKey,
        p.Category.ToString(),
        p.Key,
        p.Label,
        p.PromptFragment,
        p.CameraMetaJson,
        p.IsBuiltIn,
        p.SortOrder,
        p.CreatedAt);

    private static string NormalizeKey(string input)
    {
        var slug = SlugRegex().Replace(input.Trim().ToLowerInvariant(), "-").Trim('-');
        return string.IsNullOrWhiteSpace(slug) ? $"preset-{Guid.NewGuid():N}"[..16] : slug;
    }

    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex SlugRegex();
}
