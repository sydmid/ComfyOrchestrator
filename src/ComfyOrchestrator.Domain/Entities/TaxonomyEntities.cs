namespace ComfyOrchestrator.Domain.Entities;

public static class TaxonomyDomains
{
    public const string ReelFactory = "reel-factory";
    public const string FilmStudio = "film-studio";
}

public static class TaxonomyGroups
{
    public const string ShotArchetype = "shot-archetype";
    public const string MaterialCategory = "material-category";
    public const string PresetCategory = "preset-category";
    public const string LookbookKind = "lookbook-kind";

    public static readonly IReadOnlyDictionary<string, string> DefaultDomainByGroup =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [ShotArchetype] = TaxonomyDomains.ReelFactory,
            [MaterialCategory] = TaxonomyDomains.ReelFactory,
            [PresetCategory] = TaxonomyDomains.FilmStudio,
            [LookbookKind] = TaxonomyDomains.FilmStudio
        };
}

public sealed class TaxonomyItem
{
    public Guid Id { get; set; }
    public string Domain { get; set; } = TaxonomyDomains.ReelFactory;
    public string GroupKey { get; set; } = "";
    public string Code { get; set; } = "";
    public string? LegacyName { get; set; }
    public int? LegacyIntId { get; set; }
    public string DisplayNameEn { get; set; } = "";
    public string? DisplayNameFa { get; set; }
    public string? ShortLabel { get; set; }
    public string? BadgeColor { get; set; }
    public int SortOrder { get; set; }
    public bool IsSystem { get; set; }
    public bool IsActive { get; set; } = true;
    public string MetadataJson { get; set; } = "{}";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public sealed record ShotArchetypeMeta(
    string PromptTemplate = "",
    string VisualCueTemplate = "",
    string? SemanticClaimSlot = null,
    string? RtlCaptionTemplateFa = null,
    bool PreferSellingPointForRtlStub = false);

public sealed record MaterialCategoryMeta(
    string CategoryPromptCue = "");

public sealed record PresetCategoryMeta(
    string? Description = null,
    bool AllowMultipleSelection = false);

public sealed record LookbookKindMeta(
    string? Description = null,
    string? DefaultPromptPrefix = null);
