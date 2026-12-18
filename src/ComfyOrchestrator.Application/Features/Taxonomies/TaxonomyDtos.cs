using System.Text.Json;

namespace ComfyOrchestrator.Application.Features.Taxonomies;

public sealed record TaxonomyItemDto(
    Guid Id,
    string Domain,
    string GroupKey,
    string Code,
    string? LegacyName,
    int? LegacyIntId,
    string DisplayNameEn,
    string? DisplayNameFa,
    string? ShortLabel,
    string? BadgeColor,
    int SortOrder,
    bool IsSystem,
    bool IsActive,
    JsonElement Metadata,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record UpsertTaxonomyItemRequest(
    string? Domain,
    string? Code,
    string DisplayNameEn,
    string? DisplayNameFa,
    string? ShortLabel,
    string? BadgeColor,
    int? SortOrder,
    bool? IsActive,
    JsonElement? Metadata);

public sealed record SetTaxonomyActiveRequest(bool IsActive);

public sealed record SetTaxonomyActiveResponse(Guid Id, bool IsActive, DateTimeOffset UpdatedAtUtc);

public sealed record SeedDefaultsResponse(int AddedCount, int ExistingCount);

public sealed record TaxonomyPackDto(
    int SchemaVersion,
    DateTimeOffset ExportedAtUtc,
    IReadOnlyList<TaxonomyItemDto> Items);

public sealed record ImportTaxonomyPackRequest(
    IReadOnlyList<ImportTaxonomyItemDto> Items,
    bool OverwriteExisting = false);

public sealed record ImportTaxonomyItemDto(
    string Domain,
    string GroupKey,
    string Code,
    string? LegacyName,
    int? LegacyIntId,
    string DisplayNameEn,
    string? DisplayNameFa,
    string? ShortLabel,
    string? BadgeColor,
    int SortOrder,
    bool IsActive,
    JsonElement? Metadata);

public sealed record ImportTaxonomyPackResponse(int CreatedCount, int UpdatedCount, int SkippedCount);
