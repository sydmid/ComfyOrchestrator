using ComfyOrchestrator.Domain.Entities;

namespace ComfyOrchestrator.Application.Abstractions.Taxonomies;

public interface ITaxonomyRegistry
{
    Task EnsureLoadedAsync(CancellationToken ct = default);
    void Invalidate();

    IReadOnlyList<TaxonomyItem> GetGroup(string groupKey, bool includeInactive = false);
    IReadOnlyList<TaxonomyItem> GetAll(string? domain = null, string? groupKey = null, bool includeInactive = false);

    TaxonomyItem? Find(string groupKey, string? codeOrLegacy);
    string? ResolveCode(string groupKey, string? codeOrLegacy);

    ShotArchetypeMeta GetShotArchetypeMeta(string? codeOrLegacy);
    MaterialCategoryMeta GetMaterialCategoryMeta(string? codeOrLegacy);
    PresetCategoryMeta GetPresetCategoryMeta(string? codeOrLegacy);
    LookbookKindMeta GetLookbookKindMeta(string? codeOrLegacy);
}
