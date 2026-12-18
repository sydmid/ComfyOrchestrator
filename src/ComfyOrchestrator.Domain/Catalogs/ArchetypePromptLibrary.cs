using ComfyOrchestrator.Domain.Entities;
using ComfyOrchestrator.Domain.Enums;

namespace ComfyOrchestrator.Domain.Catalogs;

public sealed record ArchetypePromptResult(string Prompt, string VisualCueSummary);

public static class ArchetypePromptLibrary
{
    private const string AntiArtifactSuffix =
        "slow optical camera move, locked geometry, sharp material texture, zero shimmer, no text, no watermarks, no dissolves";

    public static string GetCategoryCue(MaterialCategory category) => category switch
    {
        MaterialCategory.Glass => "crisp light refraction, specular glass reflections, subtle internal depth",
        MaterialCategory.StoneAndMarble => "natural mineral veining, honed or bookmatched stone grain, subtle crystalline sheen",
        MaterialCategory.WoodAndFluted => "warm tactile wood grain, crisp fluted shadow grooves, organic matte satin finish",
        MaterialCategory.WallPanel => "seamless architectural relief, precision shadow-gap joints, uniform matte sheen",
        MaterialCategory.Flooring => "natural daylight grazing across plank/tile joints, realistic foot-level surface reflections",
        MaterialCategory.MetalAndHardware => "brushed anodized metallic sheen, crisp chamfered highlights, precision industrial finish",
        MaterialCategory.FabricAndAcoustic => "soft woven textile fibers, tactile acoustic depth, warm diffused light absorption",
        _ => "authentic architectural surface detail, balanced studio and daylight reflections"
    };

    public static ArchetypePromptResult Generate(
        MaterialKit kit,
        string archetypeCode,
        ShotArchetypeMeta? archMeta,
        MaterialCategoryMeta? categoryMeta)
    {
        var name = string.IsNullOrWhiteSpace(kit.NameEn) ? "architectural material" : kit.NameEn.Trim();
        var cue = !string.IsNullOrWhiteSpace(categoryMeta?.CategoryPromptCue)
            ? categoryMeta.CategoryPromptCue.Trim()
            : "authentic architectural surface detail, balanced studio and daylight reflections";

        var promptTemplate = archMeta?.PromptTemplate?.Trim();
        var visualCueTemplate = archMeta?.VisualCueTemplate?.Trim();

        if (string.IsNullOrWhiteSpace(promptTemplate))
        {
            return new(
                $"Photorealistic vertical 9:16 architectural showcase ({archetypeCode}) of {name}, {cue}, {AntiArtifactSuffix}.",
                string.IsNullOrWhiteSpace(visualCueTemplate)
                    ? $"{name} ({archetypeCode}) architectural showcase"
                    : visualCueTemplate.Replace("{name}", name, StringComparison.OrdinalIgnoreCase));
        }

        var body = promptTemplate
            .Replace("{name}", name, StringComparison.OrdinalIgnoreCase)
            .Replace("{cue}", cue, StringComparison.OrdinalIgnoreCase)
            .TrimEnd('.', ' ');

        var prompt = body.Contains("zero shimmer", StringComparison.OrdinalIgnoreCase)
            ? $"{body}."
            : $"{body}, {AntiArtifactSuffix}.";

        var visualCue = string.IsNullOrWhiteSpace(visualCueTemplate)
            ? $"{name} ({archetypeCode}) architectural showcase"
            : visualCueTemplate.Replace("{name}", name, StringComparison.OrdinalIgnoreCase);

        return new(prompt, visualCue);
    }

    public static ArchetypePromptResult Generate(MaterialKit kit, ShotArchetype archetype)
    {
        var name = string.IsNullOrWhiteSpace(kit.NameEn) ? "architectural material" : kit.NameEn.Trim();
        var cue = Enum.TryParse<MaterialCategory>(kit.Category, true, out var matCat)
            ? GetCategoryCue(matCat)
            : GetCategoryCue(MaterialCategory.Other);

        return archetype switch
        {
            ShotArchetype.HookMacro => new(
                $"Photorealistic vertical 9:16 handheld macro video of fingers gently tilting a sample tile of {name} under soft warm showroom directional light, {cue}, {AntiArtifactSuffix}.",
                $"Macro close-up of {name} surface texture under warm showroom light"),

            ShotArchetype.HeroLuxury => new(
                $"Photorealistic vertical 9:16 architectural interior video, slow smooth forward dolly toward a backlit luxury feature wall crafted from {name} with warm hidden LED wash, {cue}, {AntiArtifactSuffix}.",
                $"Luxury architectural interior showcase featuring {name} with warm LED wash"),

            ShotArchetype.PovDemo => new(
                $"Photorealistic vertical 9:16 POV interior video, a person's hand smoothly interacting with a minimalist modern installation of {name} in a sunlit room, {cue}, {AntiArtifactSuffix}.",
                $"POV hand interaction demonstrating {name} in a real interior space"),

            ShotArchetype.EdgeStrength => new(
                $"Photorealistic vertical 9:16 extreme macro close-up of a thick {name} architectural edge slowly rotating under crisp studio rim lighting, showing solid multi-layer thickness and precision finish, {cue}, {AntiArtifactSuffix}.",
                $"Macro studio rim-light view of {name} edge thickness and build quality"),

            ShotArchetype.SwatchGrid => new(
                $"Photorealistic vertical 9:16 overhead tabletop flat-lay video of an organized grid of {name} architectural sample swatches in complementary finishes on a clean matte white desk, {cue}, {AntiArtifactSuffix}.",
                $"Overhead flat-lay swatch grid of {name} finishes and tones"),

            ShotArchetype.AmbientCloser => new(
                $"Photorealistic vertical 9:16 luxury interior design hero video, floor-to-ceiling {name} architectural installation with soft warm twilight daylight shifting across the surface, {cue}, {AntiArtifactSuffix}.",
                $"Serene twilight interior push-in on floor-to-ceiling {name} installation"),

            ShotArchetype.DramaticReveal => new(
                $"Photorealistic vertical 9:16 cinematic architectural reveal, camera slowly emerging from behind a dark minimalist column to unveil a glowing {name} feature wall, {cue}, {AntiArtifactSuffix}.",
                $"Dramatic architectural reveal of {name} feature wall"),

            ShotArchetype.TortureTest => new(
                $"Photorealistic vertical 9:16 studio durability close-up of {name} resisting water droplets and a gentle metallic key pass without scratching, crisp specular highlights, {cue}, {AntiArtifactSuffix}.",
                $"Durability test close-up showing {name} scratch and moisture resistance"),

            ShotArchetype.MaterialCompare => new(
                $"Photorealistic vertical 9:16 split-tabletop architectural comparison showing premium {name} beside an ordinary standard finish under identical raking studio light, {cue}, {AntiArtifactSuffix}.",
                $"Side-by-side comparison of {name} against standard material finish"),

            ShotArchetype.BeforeAfterSpace => new(
                $"Photorealistic vertical 9:16 interior architecture showcase panning smoothly across a freshly renovated minimalist space elevated by {name} cladding and warm architectural lighting, {cue}, {AntiArtifactSuffix}.",
                $"Renovated minimalist interior transformed with {name}"),

            ShotArchetype.HandPickSwatch => new(
                $"Photorealistic vertical 9:16 close-up of an interior designer's hand lifting a single {name} sample board out of a curated wooden sample tray toward natural window light, {cue}, {AntiArtifactSuffix}.",
                $"Designer hand picking {name} sample board into natural window light"),

            ShotArchetype.DetailInstall => new(
                $"Photorealistic vertical 9:16 architectural detail shot tracking slowly along a razor-clean mitered corner and flush mounting seam of {name}, {cue}, {AntiArtifactSuffix}.",
                $"Precision mitered corner and seamless installation detail of {name}"),

            _ => new(
                $"Photorealistic vertical 9:16 architectural showcase of {name}, {cue}, {AntiArtifactSuffix}.",
                $"{name} architectural showcase")
        };
    }
}
