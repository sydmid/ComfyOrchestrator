using System.Text.Json;
using System.Text.RegularExpressions;
using ComfyOrchestrator.Application.Abstractions.Persistence;
using ComfyOrchestrator.Application.Abstractions.Taxonomies;
using ComfyOrchestrator.Application.Common;
using ComfyOrchestrator.Domain.Catalogs;
using ComfyOrchestrator.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace ComfyOrchestrator.Application.Features.Taxonomies;

public sealed partial class TaxonomyService(
    IStudioDbContext db,
    ITaxonomyRegistry registry,
    TimeProvider timeProvider)
{
    private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web)
    {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public async Task<IReadOnlyList<TaxonomyItemDto>> ListAsync(
        string? domain,
        string? groupKey,
        bool includeInactive,
        CancellationToken ct = default)
    {
        await registry.EnsureLoadedAsync(ct);
        var items = registry.GetAll(domain, groupKey, includeInactive);
        return items.Select(ToDto).ToList();
    }

    public async Task<Result<TaxonomyItemDto>> CreateAsync(
        string groupKey,
        UpsertTaxonomyItemRequest req,
        CancellationToken ct = default)
    {
        var normalizedGroup = groupKey.Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(normalizedGroup))
            return Result<TaxonomyItemDto>.Validation("GroupKey is required.");

        if (string.IsNullOrWhiteSpace(req.DisplayNameEn))
            return Result<TaxonomyItemDto>.Validation("DisplayNameEn is required.");

        var code = string.IsNullOrWhiteSpace(req.Code)
            ? ToPascalCode(req.DisplayNameEn)
            : NormalizeCode(req.Code);

        if (string.IsNullOrWhiteSpace(code) || code.Length < 2)
            return Result<TaxonomyItemDto>.Validation("Code must be at least 2 alphanumeric characters.");

        if (await db.TaxonomyItems.AnyAsync(x => x.GroupKey == normalizedGroup && x.Code == code, ct))
            return Result<TaxonomyItemDto>.Conflict($"Taxonomy item '{normalizedGroup}:{code}' already exists.");

        var domain = !string.IsNullOrWhiteSpace(req.Domain)
            ? req.Domain.Trim().ToLowerInvariant()
            : TaxonomyGroups.DefaultDomainByGroup.GetValueOrDefault(normalizedGroup, TaxonomyDomains.ReelFactory);

        var maxSort = await db.TaxonomyItems
            .Where(x => x.GroupKey == normalizedGroup)
            .MaxAsync(x => (int?)x.SortOrder, ct) ?? 0;

        var metaJson = ValidateAndSerializeMetadata(normalizedGroup, req.Metadata);
        var now = timeProvider.GetUtcNow();

        var entity = new TaxonomyItem
        {
            Id = Guid.CreateVersion7(),
            Domain = domain,
            GroupKey = normalizedGroup,
            Code = code,
            LegacyName = null,
            LegacyIntId = null,
            DisplayNameEn = req.DisplayNameEn.Trim(),
            DisplayNameFa = NullIfBlank(req.DisplayNameFa),
            ShortLabel = NullIfBlank(req.ShortLabel) ?? code,
            BadgeColor = NullIfBlank(req.BadgeColor),
            SortOrder = req.SortOrder ?? (maxSort + 10),
            IsSystem = false,
            IsActive = req.IsActive ?? true,
            MetadataJson = metaJson,
            CreatedAt = now,
            UpdatedAt = now
        };

        db.TaxonomyItems.Add(entity);
        await db.SaveChangesAsync(ct);
        registry.Invalidate();
        await registry.EnsureLoadedAsync(ct);

        return Result<TaxonomyItemDto>.Ok(ToDto(entity));
    }

    public async Task<Result<TaxonomyItemDto>> UpdateAsync(
        string groupKey,
        Guid id,
        UpsertTaxonomyItemRequest req,
        CancellationToken ct = default)
    {
        var normalizedGroup = groupKey.Trim().ToLowerInvariant();
        var entity = await db.TaxonomyItems.FirstOrDefaultAsync(x => x.Id == id && x.GroupKey == normalizedGroup, ct);
        if (entity is null)
            return Result<TaxonomyItemDto>.NotFound("Taxonomy item not found.");

        if (string.IsNullOrWhiteSpace(req.DisplayNameEn))
            return Result<TaxonomyItemDto>.Validation("DisplayNameEn is required.");

        entity.DisplayNameEn = req.DisplayNameEn.Trim();
        if (req.DisplayNameFa is not null)
            entity.DisplayNameFa = NullIfBlank(req.DisplayNameFa);
        if (req.ShortLabel is not null)
            entity.ShortLabel = NullIfBlank(req.ShortLabel);
        if (req.BadgeColor is not null)
            entity.BadgeColor = NullIfBlank(req.BadgeColor);
        if (req.SortOrder.HasValue)
            entity.SortOrder = req.SortOrder.Value;
        if (req.IsActive.HasValue)
            entity.IsActive = req.IsActive.Value;
        if (req.Metadata.HasValue)
            entity.MetadataJson = ValidateAndSerializeMetadata(normalizedGroup, req.Metadata);

        entity.UpdatedAt = timeProvider.GetUtcNow();

        await db.SaveChangesAsync(ct);
        registry.Invalidate();
        await registry.EnsureLoadedAsync(ct);

        return Result<TaxonomyItemDto>.Ok(ToDto(entity));
    }

    public async Task<Result<SetTaxonomyActiveResponse>> SetActiveAsync(
        string groupKey,
        Guid id,
        bool isActive,
        CancellationToken ct = default)
    {
        var normalizedGroup = groupKey.Trim().ToLowerInvariant();
        var entity = await db.TaxonomyItems.FirstOrDefaultAsync(x => x.Id == id && x.GroupKey == normalizedGroup, ct);
        if (entity is null)
            return Result<SetTaxonomyActiveResponse>.NotFound("Taxonomy item not found.");

        if (entity.IsActive != isActive)
        {
            entity.IsActive = isActive;
            entity.UpdatedAt = timeProvider.GetUtcNow();
            await db.SaveChangesAsync(ct);
            registry.Invalidate();
            await registry.EnsureLoadedAsync(ct);
        }

        return Result<SetTaxonomyActiveResponse>.Ok(new SetTaxonomyActiveResponse(entity.Id, entity.IsActive, entity.UpdatedAt));
    }

    public async Task<Result> DeleteAsync(string groupKey, Guid id, CancellationToken ct = default)
    {
        var normalizedGroup = groupKey.Trim().ToLowerInvariant();
        var entity = await db.TaxonomyItems.FirstOrDefaultAsync(x => x.Id == id && x.GroupKey == normalizedGroup, ct);
        if (entity is null)
            return Result.NotFound("Taxonomy item not found.");

        if (entity.IsSystem)
            return Result.Validation("System defaults cannot be deleted; deactivate instead.");

        db.TaxonomyItems.Remove(entity);
        await db.SaveChangesAsync(ct);
        registry.Invalidate();
        await registry.EnsureLoadedAsync(ct);

        return Result.Ok();
    }

    public async Task<SeedDefaultsResponse> SeedDefaultsAsync(CancellationToken ct = default)
    {
        var existingPairs = await db.TaxonomyItems
            .AsNoTracking()
            .Select(t => new { t.GroupKey, t.Code })
            .ToListAsync(ct);

        var existingSet = existingPairs
            .Select(x => (GroupKey: x.GroupKey.ToLowerInvariant(), Code: x.Code.ToLowerInvariant()))
            .ToHashSet();

        var now = timeProvider.GetUtcNow();
        var added = 0;
        var existing = 0;

        foreach (var seed in TaxonomyBaseDefaults.All)
        {
            var key = (seed.GroupKey.ToLowerInvariant(), seed.Code.ToLowerInvariant());
            if (existingSet.Contains(key))
            {
                existing++;
                continue;
            }

            db.TaxonomyItems.Add(new TaxonomyItem
            {
                Id = Guid.CreateVersion7(),
                Domain = seed.Domain,
                GroupKey = seed.GroupKey,
                Code = seed.Code,
                LegacyName = seed.LegacyName,
                LegacyIntId = seed.LegacyIntId,
                DisplayNameEn = seed.DisplayNameEn,
                DisplayNameFa = seed.DisplayNameFa,
                ShortLabel = seed.ShortLabel,
                BadgeColor = seed.BadgeColor,
                SortOrder = seed.SortOrder,
                IsSystem = true,
                IsActive = true,
                MetadataJson = seed.MetadataJson,
                CreatedAt = now,
                UpdatedAt = now
            });
            existingSet.Add(key);
            added++;
        }

        if (added > 0)
        {
            await db.SaveChangesAsync(ct);
            registry.Invalidate();
            await registry.EnsureLoadedAsync(ct);
        }

        return new SeedDefaultsResponse(added, existing);
    }

    public async Task<TaxonomyPackDto> ExportAsync(string? domain, CancellationToken ct = default)
    {
        await registry.EnsureLoadedAsync(ct);
        var items = registry.GetAll(domain, groupKey: null, includeInactive: true)
            .Select(ToDto)
            .ToList();
        return new TaxonomyPackDto(1, timeProvider.GetUtcNow(), items);
    }

    public async Task<Result<ImportTaxonomyPackResponse>> ImportAsync(
        ImportTaxonomyPackRequest req,
        CancellationToken ct = default)
    {
        if (req.Items is null || req.Items.Count == 0)
            return Result<ImportTaxonomyPackResponse>.Validation("No taxonomy items provided.");

        var now = timeProvider.GetUtcNow();
        var created = 0;
        var updated = 0;
        var skipped = 0;

        var existing = await db.TaxonomyItems.ToListAsync(ct);
        var byKey = existing.ToDictionary(
            x => (x.GroupKey.ToLowerInvariant(), x.Code.ToLowerInvariant()));

        foreach (var item in req.Items)
        {
            var group = item.GroupKey?.Trim().ToLowerInvariant();
            var code = NormalizeCode(item.Code);
            if (string.IsNullOrWhiteSpace(group) || string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(item.DisplayNameEn))
            {
                skipped++;
                continue;
            }

            var key = (group, code.ToLowerInvariant());
            var metaJson = ValidateAndSerializeMetadata(group, item.Metadata);

            if (byKey.TryGetValue(key, out var found))
            {
                if (!req.OverwriteExisting)
                {
                    skipped++;
                    continue;
                }

                found.DisplayNameEn = item.DisplayNameEn.Trim();
                found.DisplayNameFa = NullIfBlank(item.DisplayNameFa);
                found.ShortLabel = NullIfBlank(item.ShortLabel);
                found.BadgeColor = NullIfBlank(item.BadgeColor);
                found.SortOrder = item.SortOrder;
                found.IsActive = item.IsActive;
                found.MetadataJson = metaJson;
                found.UpdatedAt = now;
                updated++;
            }
            else
            {
                var entity = new TaxonomyItem
                {
                    Id = Guid.CreateVersion7(),
                    Domain = string.IsNullOrWhiteSpace(item.Domain)
                        ? TaxonomyGroups.DefaultDomainByGroup.GetValueOrDefault(group, TaxonomyDomains.ReelFactory)
                        : item.Domain.Trim().ToLowerInvariant(),
                    GroupKey = group,
                    Code = code,
                    LegacyName = NullIfBlank(item.LegacyName),
                    LegacyIntId = item.LegacyIntId,
                    DisplayNameEn = item.DisplayNameEn.Trim(),
                    DisplayNameFa = NullIfBlank(item.DisplayNameFa),
                    ShortLabel = NullIfBlank(item.ShortLabel) ?? code,
                    BadgeColor = NullIfBlank(item.BadgeColor),
                    SortOrder = item.SortOrder,
                    IsSystem = false,
                    IsActive = item.IsActive,
                    MetadataJson = metaJson,
                    CreatedAt = now,
                    UpdatedAt = now
                };
                db.TaxonomyItems.Add(entity);
                byKey[key] = entity;
                created++;
            }
        }

        if (created > 0 || updated > 0)
        {
            await db.SaveChangesAsync(ct);
            registry.Invalidate();
            await registry.EnsureLoadedAsync(ct);
        }

        return Result<ImportTaxonomyPackResponse>.Ok(new ImportTaxonomyPackResponse(created, updated, skipped));
    }

    private static TaxonomyItemDto ToDto(TaxonomyItem x)
    {
        JsonElement meta;
        try
        {
            meta = string.IsNullOrWhiteSpace(x.MetadataJson)
                ? JsonDocument.Parse("{}").RootElement.Clone()
                : JsonDocument.Parse(x.MetadataJson).RootElement.Clone();
        }
        catch
        {
            meta = JsonDocument.Parse("{}").RootElement.Clone();
        }

        return new TaxonomyItemDto(
            x.Id,
            x.Domain,
            x.GroupKey,
            x.Code,
            x.LegacyName,
            x.LegacyIntId,
            x.DisplayNameEn,
            x.DisplayNameFa,
            x.ShortLabel,
            x.BadgeColor,
            x.SortOrder,
            x.IsSystem,
            x.IsActive,
            meta,
            x.CreatedAt,
            x.UpdatedAt);
    }

    private static string ValidateAndSerializeMetadata(string groupKey, JsonElement? metadata)
    {
        if (!metadata.HasValue || metadata.Value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
            return "{}";

        var raw = metadata.Value.GetRawText();
        return groupKey switch
        {
            TaxonomyGroups.ShotArchetype => JsonSerializer.Serialize(
                JsonSerializer.Deserialize<ShotArchetypeMeta>(raw, JsonOpts) ?? new ShotArchetypeMeta(), JsonOpts),
            TaxonomyGroups.MaterialCategory => JsonSerializer.Serialize(
                JsonSerializer.Deserialize<MaterialCategoryMeta>(raw, JsonOpts) ?? new MaterialCategoryMeta(), JsonOpts),
            TaxonomyGroups.PresetCategory => JsonSerializer.Serialize(
                JsonSerializer.Deserialize<PresetCategoryMeta>(raw, JsonOpts) ?? new PresetCategoryMeta(), JsonOpts),
            TaxonomyGroups.LookbookKind => JsonSerializer.Serialize(
                JsonSerializer.Deserialize<LookbookKindMeta>(raw, JsonOpts) ?? new LookbookKindMeta(), JsonOpts),
            _ => raw
        };
    }

    private static string NormalizeCode(string raw) =>
        CodeInvalidCharsRegex().Replace(raw.Trim(), "");

    private static string ToPascalCode(string input)
    {
        var parts = WordSplitRegex().Split(input.Trim())
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .Select(p => char.ToUpperInvariant(p[0]) + (p.Length > 1 ? p[1..] : ""));
        var joined = string.Concat(parts);
        return joined.Length > 64 ? joined[..64] : joined;
    }

    private static string? NullIfBlank(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    [GeneratedRegex("[^a-zA-Z0-9_-]")]
    private static partial Regex CodeInvalidCharsRegex();

    [GeneratedRegex("[^a-zA-Z0-9]+")]
    private static partial Regex WordSplitRegex();
}
