using ComfyOrchestrator.Application.Features.Assets;
using ComfyOrchestrator.Application.Features.Clips;

namespace ComfyOrchestrator.Application.Features.MaterialKits;

public sealed record UpsertMaterialKitRequest(
    string NameEn,
    string NameFa,
    string? Slug = null,
    List<string>? SellingPoints = null,
    string? CtaTextFa = null,
    string? DefaultAspectRatio = "9:16",
    string? Category = null,
    string? PreferredRecipeId = null,
    string? HookClaimFa = null,
    string? DurabilityClaimFa = null,
    string? UseCaseClaimFa = null,
    string? LuxuryClaimFa = null,
    string? ComparisonClaimFa = null);

public sealed record EnqueueKitRequest(
    Guid WorkflowTemplateId,
    int SeedsPerArchetype = 1,
    Dictionary<string, string>? ArchetypePrompts = null,
    bool OnlyMissingArchetypes = true,
    Guid? ProjectId = null,
    string? RecipeId = null,
    List<string>? Archetypes = null,
    Guid? I2vTemplateId = null,
    bool I2vFallbackToAnyKitImage = false);

public sealed record EnqueueBulkKitsRequest(
    List<Guid> KitIds,
    Guid WorkflowTemplateId,
    int SeedsPerArchetype = 1,
    int MaxTotalJobs = 100,
    bool OnlyMissingArchetypes = true,
    Guid? ProjectId = null,
    Guid? I2vTemplateId = null,
    bool I2vFallbackToAnyKitImage = false);

public sealed record ImportCsvBodyRequest(string CsvText);

public sealed record MaterialKitDto(
    Guid Id,
    string NameEn,
    string NameFa,
    string Slug,
    string Category,
    string? PreferredRecipeId,
    List<string> SellingPoints,
    string? HookClaimFa,
    string? DurabilityClaimFa,
    string? UseCaseClaimFa,
    string? LuxuryClaimFa,
    string? ComparisonClaimFa,
    string? CtaTextFa,
    string DefaultAspectRatio,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    Dictionary<string, int> Coverage,
    int CoveredArchetypes,
    int TotalArchetypes,
    int TotalClips,
    int AssetCount,
    IReadOnlyList<string> I2vReadyArchetypes);

public sealed record MaterialKitDetailResponse(
    MaterialKitDto Kit,
    IReadOnlyList<AssetDto> Assets,
    IReadOnlyList<ClipDto> Clips);

public sealed record EnqueueKitResponse(
    int EnqueuedCount,
    int I2vCount,
    int T2vCount,
    IReadOnlyList<Guid> JobIds,
    IReadOnlyList<string> SkippedArchetypes);

public sealed record ImportCsvResponse(
    int CreatedCount,
    int UpdatedCount,
    int SkippedCount,
    IReadOnlyList<string> Errors);

public sealed record BulkKitSummaryDto(Guid KitId, string NameEn, int Enqueued);

public sealed record EnqueueBulkKitsResponse(
    int EnqueuedCount,
    int I2vCount,
    int T2vCount,
    bool CappedByLimit,
    IReadOnlyList<Guid> JobIds,
    IReadOnlyList<BulkKitSummaryDto> PerKitSummary);
