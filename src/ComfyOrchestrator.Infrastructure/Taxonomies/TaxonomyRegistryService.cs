using System.Globalization;
using System.Text.Json;
using ComfyOrchestrator.Application.Abstractions.Taxonomies;
using ComfyOrchestrator.Domain.Entities;
using ComfyOrchestrator.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ComfyOrchestrator.Infrastructure.Taxonomies;

public sealed class TaxonomyRegistryService(IServiceScopeFactory scopeFactory) : ITaxonomyRegistry
{
    private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web);

    private readonly SemaphoreSlim _gate = new(1, 1);
    private volatile Snapshot? _snapshot;

    public async Task EnsureLoadedAsync(CancellationToken ct = default)
    {
        if (_snapshot is not null)
            return;

        await _gate.WaitAsync(ct);
        try
        {
            if (_snapshot is not null)
                return;

            using var scope = scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<StudioDbContext>();
            var items = await db.TaxonomyItems
                .AsNoTracking()
                .OrderBy(x => x.GroupKey)
                .ThenBy(x => x.SortOrder)
                .ThenBy(x => x.DisplayNameEn)
                .ToListAsync(ct);

            _snapshot = BuildSnapshot(items);
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Invalidate()
    {
        _snapshot = null;
    }

    public IReadOnlyList<TaxonomyItem> GetGroup(string groupKey, bool includeInactive = false)
    {
        var snap = EnsureSnapshotSync();
        if (!snap.ByGroup.TryGetValue(groupKey, out var list))
            return [];

        return includeInactive ? list : list.Where(x => x.IsActive).ToList();
    }

    public IReadOnlyList<TaxonomyItem> GetAll(string? domain = null, string? groupKey = null, bool includeInactive = false)
    {
        var snap = EnsureSnapshotSync();
        IEnumerable<TaxonomyItem> query = snap.All;
        if (!string.IsNullOrWhiteSpace(domain))
            query = query.Where(x => x.Domain.Equals(domain.Trim(), StringComparison.OrdinalIgnoreCase));
        if (!string.IsNullOrWhiteSpace(groupKey))
            query = query.Where(x => x.GroupKey.Equals(groupKey.Trim(), StringComparison.OrdinalIgnoreCase));
        if (!includeInactive)
            query = query.Where(x => x.IsActive);

        return query.ToList();
    }

    public TaxonomyItem? Find(string groupKey, string? codeOrLegacy)
    {
        if (string.IsNullOrWhiteSpace(groupKey) || string.IsNullOrWhiteSpace(codeOrLegacy))
            return null;

        var snap = EnsureSnapshotSync();
        var key = codeOrLegacy.Trim();
        if (snap.ByGroupAndLookup.TryGetValue(groupKey, out var dict) && dict.TryGetValue(key, out var item))
            return item;

        return null;
    }

    public string? ResolveCode(string groupKey, string? codeOrLegacy) =>
        Find(groupKey, codeOrLegacy)?.Code;

    public ShotArchetypeMeta GetShotArchetypeMeta(string? codeOrLegacy)
    {
        var snap = EnsureSnapshotSync();
        var item = Find(TaxonomyGroups.ShotArchetype, codeOrLegacy);
        if (item is not null && snap.ShotMeta.TryGetValue(item.Id, out var meta))
            return meta;
        return new ShotArchetypeMeta();
    }

    public MaterialCategoryMeta GetMaterialCategoryMeta(string? codeOrLegacy)
    {
        var snap = EnsureSnapshotSync();
        var item = Find(TaxonomyGroups.MaterialCategory, codeOrLegacy);
        if (item is not null && snap.MaterialMeta.TryGetValue(item.Id, out var meta))
            return meta;
        return new MaterialCategoryMeta("authentic architectural surface detail, balanced studio and daylight reflections");
    }

    public PresetCategoryMeta GetPresetCategoryMeta(string? codeOrLegacy)
    {
        var snap = EnsureSnapshotSync();
        var item = Find(TaxonomyGroups.PresetCategory, codeOrLegacy);
        if (item is not null && snap.PresetMeta.TryGetValue(item.Id, out var meta))
            return meta;
        return new PresetCategoryMeta();
    }

    public LookbookKindMeta GetLookbookKindMeta(string? codeOrLegacy)
    {
        var snap = EnsureSnapshotSync();
        var item = Find(TaxonomyGroups.LookbookKind, codeOrLegacy);
        if (item is not null && snap.LookbookMeta.TryGetValue(item.Id, out var meta))
            return meta;
        return new LookbookKindMeta();
    }

    private Snapshot EnsureSnapshotSync()
    {
        var current = _snapshot;
        if (current is not null)
            return current;

        EnsureLoadedAsync().GetAwaiter().GetResult();
        return _snapshot!;
    }

    private static Snapshot BuildSnapshot(List<TaxonomyItem> items)
    {
        var byGroup = new Dictionary<string, List<TaxonomyItem>>(StringComparer.OrdinalIgnoreCase);
        var byGroupAndLookup = new Dictionary<string, Dictionary<string, TaxonomyItem>>(StringComparer.OrdinalIgnoreCase);
        var shotMeta = new Dictionary<Guid, ShotArchetypeMeta>();
        var materialMeta = new Dictionary<Guid, MaterialCategoryMeta>();
        var presetMeta = new Dictionary<Guid, PresetCategoryMeta>();
        var lookbookMeta = new Dictionary<Guid, LookbookKindMeta>();

        foreach (var item in items)
        {
            if (!byGroup.TryGetValue(item.GroupKey, out var groupList))
            {
                groupList = [];
                byGroup[item.GroupKey] = groupList;
            }
            groupList.Add(item);

            if (!byGroupAndLookup.TryGetValue(item.GroupKey, out var lookup))
            {
                lookup = new Dictionary<string, TaxonomyItem>(StringComparer.OrdinalIgnoreCase);
                byGroupAndLookup[item.GroupKey] = lookup;
            }

            lookup[item.Code] = item;
            if (!string.IsNullOrWhiteSpace(item.LegacyName))
                lookup.TryAdd(item.LegacyName, item);
            if (item.LegacyIntId.HasValue)
                lookup.TryAdd(item.LegacyIntId.Value.ToString(CultureInfo.InvariantCulture), item);

            if (item.GroupKey.Equals(TaxonomyGroups.ShotArchetype, StringComparison.OrdinalIgnoreCase))
            {
                shotMeta[item.Id] = DeserializeOrDefault(item.MetadataJson, new ShotArchetypeMeta());
            }
            else if (item.GroupKey.Equals(TaxonomyGroups.MaterialCategory, StringComparison.OrdinalIgnoreCase))
            {
                materialMeta[item.Id] = DeserializeOrDefault(item.MetadataJson, new MaterialCategoryMeta());
            }
            else if (item.GroupKey.Equals(TaxonomyGroups.PresetCategory, StringComparison.OrdinalIgnoreCase))
            {
                presetMeta[item.Id] = DeserializeOrDefault(item.MetadataJson, new PresetCategoryMeta());
            }
            else if (item.GroupKey.Equals(TaxonomyGroups.LookbookKind, StringComparison.OrdinalIgnoreCase))
            {
                lookbookMeta[item.Id] = DeserializeOrDefault(item.MetadataJson, new LookbookKindMeta());
            }
        }

        return new Snapshot(
            items,
            byGroup.ToDictionary(kv => kv.Key, kv => (IReadOnlyList<TaxonomyItem>)kv.Value, StringComparer.OrdinalIgnoreCase),
            byGroupAndLookup,
            shotMeta,
            materialMeta,
            presetMeta,
            lookbookMeta);
    }

    private static T DeserializeOrDefault<T>(string json, T fallback)
    {
        if (string.IsNullOrWhiteSpace(json))
            return fallback;
        try
        {
            return JsonSerializer.Deserialize<T>(json, JsonOpts) ?? fallback;
        }
        catch
        {
            return fallback;
        }
    }

    private sealed record Snapshot(
        IReadOnlyList<TaxonomyItem> All,
        IReadOnlyDictionary<string, IReadOnlyList<TaxonomyItem>> ByGroup,
        IReadOnlyDictionary<string, Dictionary<string, TaxonomyItem>> ByGroupAndLookup,
        IReadOnlyDictionary<Guid, ShotArchetypeMeta> ShotMeta,
        IReadOnlyDictionary<Guid, MaterialCategoryMeta> MaterialMeta,
        IReadOnlyDictionary<Guid, PresetCategoryMeta> PresetMeta,
        IReadOnlyDictionary<Guid, LookbookKindMeta> LookbookMeta);
}
