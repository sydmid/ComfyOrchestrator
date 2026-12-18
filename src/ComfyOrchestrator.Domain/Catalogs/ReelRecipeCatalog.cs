using ComfyOrchestrator.Domain.Entities;
using ComfyOrchestrator.Domain.Enums;

namespace ComfyOrchestrator.Domain.Catalogs;

public sealed record ReelRecipeStep(ShotArchetype Archetype, double DurationSec);

public sealed record ReelRecipe(
    string Id,
    string Name,
    string Description,
    IReadOnlyList<ReelRecipeStep> Steps)
{
    public double TotalDurationSec => Math.Round(Steps.Sum(s => s.DurationSec), 2);
}

public static class ReelRecipeCatalog
{
    public static readonly IReadOnlyList<ReelRecipe> All =
    [
        new(
            Id: "discovery",
            Name: "99% Don't Know",
            Description: "HookMacro → HeroLuxury → PovDemo → EdgeStrength → SwatchGrid → AmbientCloser",
            Steps:
            [
                new(ShotArchetype.HookMacro, 2.5),
                new(ShotArchetype.HeroLuxury, 2.5),
                new(ShotArchetype.PovDemo, 2.5),
                new(ShotArchetype.EdgeStrength, 2.5),
                new(ShotArchetype.SwatchGrid, 2.5),
                new(ShotArchetype.AmbientCloser, 2.5)
            ]),
        new(
            Id: "durability",
            Name: "Durability & Myth-Buster",
            Description: "TortureTest → EdgeStrength → MaterialCompare → DetailInstall → HeroLuxury → AmbientCloser",
            Steps:
            [
                new(ShotArchetype.TortureTest, 2.5),
                new(ShotArchetype.EdgeStrength, 2.5),
                new(ShotArchetype.MaterialCompare, 2.5),
                new(ShotArchetype.DetailInstall, 2.5),
                new(ShotArchetype.HeroLuxury, 2.5),
                new(ShotArchetype.AmbientCloser, 2.5)
            ]),
        new(
            Id: "transformation",
            Name: "Space Transformation",
            Description: "BeforeAfterSpace → DramaticReveal → PovDemo → HandPickSwatch → HeroLuxury → AmbientCloser",
            Steps:
            [
                new(ShotArchetype.BeforeAfterSpace, 3.0),
                new(ShotArchetype.DramaticReveal, 2.5),
                new(ShotArchetype.PovDemo, 2.5),
                new(ShotArchetype.HandPickSwatch, 2.5),
                new(ShotArchetype.HeroLuxury, 2.5),
                new(ShotArchetype.AmbientCloser, 2.0)
            ]),
        new(
            Id: "architect-spec",
            Name: "Architect's Spec",
            Description: "DramaticReveal → DetailInstall → EdgeStrength → SwatchGrid → HeroLuxury → AmbientCloser",
            Steps:
            [
                new(ShotArchetype.DramaticReveal, 2.5),
                new(ShotArchetype.DetailInstall, 2.5),
                new(ShotArchetype.EdgeStrength, 2.5),
                new(ShotArchetype.SwatchGrid, 2.5),
                new(ShotArchetype.HeroLuxury, 2.5),
                new(ShotArchetype.AmbientCloser, 2.5)
            ]),
        new(
            Id: "luxury-rapid",
            Name: "Rapid Luxury Loop",
            Description: "HookMacro → HandPickSwatch → HeroLuxury → PovDemo → DramaticReveal → HookMacro",
            Steps:
            [
                new(ShotArchetype.HookMacro, 2.2),
                new(ShotArchetype.HandPickSwatch, 2.2),
                new(ShotArchetype.HeroLuxury, 2.6),
                new(ShotArchetype.PovDemo, 2.6),
                new(ShotArchetype.DramaticReveal, 2.6),
                new(ShotArchetype.HookMacro, 2.8)
            ])
    ];

    public static ReelRecipe GetOrDefault(string? recipeId)
    {
        if (!string.IsNullOrWhiteSpace(recipeId))
        {
            var match = All.FirstOrDefault(r => r.Id.Equals(recipeId.Trim(), StringComparison.OrdinalIgnoreCase));
            if (match is not null)
                return match;
        }
        return All[0];
    }

    public static string? ResolveSemanticClaim(
        MaterialKit kit,
        ShotArchetype archetype,
        IReadOnlyList<string> fallbackSellingPoints,
        int slotIndex,
        ISet<string>? usedClaims = null)
    {
        var primary = slotIndex == 0 && !string.IsNullOrWhiteSpace(kit.HookClaimFa)
            ? kit.HookClaimFa.Trim()
            : archetype switch
            {
                ShotArchetype.HookMacro or ShotArchetype.DramaticReveal => kit.HookClaimFa?.Trim(),
                ShotArchetype.EdgeStrength or ShotArchetype.TortureTest => kit.DurabilityClaimFa?.Trim(),
                ShotArchetype.PovDemo or ShotArchetype.DetailInstall => kit.UseCaseClaimFa?.Trim(),
                ShotArchetype.HeroLuxury or ShotArchetype.BeforeAfterSpace => kit.LuxuryClaimFa?.Trim(),
                ShotArchetype.MaterialCompare or ShotArchetype.SwatchGrid or ShotArchetype.HandPickSwatch => kit.ComparisonClaimFa?.Trim(),
                ShotArchetype.AmbientCloser => kit.CtaTextFa?.Trim(),
                _ => null
            };

        if (usedClaims is null)
        {
            if (!string.IsNullOrWhiteSpace(primary)) return primary;
            if (archetype == ShotArchetype.AmbientCloser && !string.IsNullOrWhiteSpace(kit.CtaTextFa))
                return kit.CtaTextFa.Trim();
            if (fallbackSellingPoints.Count > 0)
                return fallbackSellingPoints[slotIndex % fallbackSellingPoints.Count];
            return !string.IsNullOrWhiteSpace(kit.CtaTextFa) ? kit.CtaTextFa.Trim() : kit.NameFa;
        }

        if (!string.IsNullOrWhiteSpace(primary) && usedClaims.Add(primary))
            return primary;

        var candidates = new List<string?>
        {
            kit.DurabilityClaimFa,
            kit.UseCaseClaimFa,
            kit.LuxuryClaimFa,
            kit.ComparisonClaimFa,
            kit.HookClaimFa
        };
        candidates.AddRange(fallbackSellingPoints);
        candidates.Add(kit.CtaTextFa);
        candidates.Add(kit.NameFa);

        foreach (var c in candidates)
        {
            var trimmed = c?.Trim();
            if (!string.IsNullOrWhiteSpace(trimmed) && usedClaims.Add(trimmed))
                return trimmed;
        }

        return !string.IsNullOrWhiteSpace(primary) ? primary : kit.NameFa;
    }
}
