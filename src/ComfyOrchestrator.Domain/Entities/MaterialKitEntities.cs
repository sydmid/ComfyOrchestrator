using ComfyOrchestrator.Domain.Enums;

namespace ComfyOrchestrator.Domain.Entities;

public sealed class MaterialKit
{
    public Guid Id { get; set; }
    public string NameEn { get; set; } = "";
    public string NameFa { get; set; } = "";
    public string Slug { get; set; } = "";
    public MaterialCategory Category { get; set; } = MaterialCategory.Other;
    public string? PreferredRecipeId { get; set; }
    public string SellingPointsJson { get; set; } = "[]";
    public string? HookClaimFa { get; set; }
    public string? DurabilityClaimFa { get; set; }
    public string? UseCaseClaimFa { get; set; }
    public string? LuxuryClaimFa { get; set; }
    public string? ComparisonClaimFa { get; set; }
    public string? CtaTextFa { get; set; }
    public string DefaultAspectRatio { get; set; } = "9:16";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}
