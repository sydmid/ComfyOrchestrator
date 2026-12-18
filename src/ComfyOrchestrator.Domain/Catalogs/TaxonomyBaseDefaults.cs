using System.Text.Json;
using ComfyOrchestrator.Domain.Entities;

namespace ComfyOrchestrator.Domain.Catalogs;

public sealed record TaxonomyItemSeed(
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
    string MetadataJson);

public static class TaxonomyBaseDefaults
{
    private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web)
    {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private static string SerializeMeta<T>(T meta) => JsonSerializer.Serialize(meta, JsonOpts);

    public static readonly IReadOnlyList<TaxonomyItemSeed> All =
    [
        // =====================================================================
        // ShotArchetype (12 built-in Reel Factory archetypes)
        // =====================================================================
        new(TaxonomyDomains.ReelFactory, TaxonomyGroups.ShotArchetype, "HookMacro", "HookMacro", 1,
            "1. Hook Macro", "ماکرو قلاب", "Hook", "#38bdf8", 10,
            SerializeMeta(new ShotArchetypeMeta(
                PromptTemplate: "Photorealistic vertical 9:16 handheld macro video of fingers gently tilting a sample tile of {name} under soft warm showroom directional light, {cue}",
                VisualCueTemplate: "Macro close-up of {name} surface texture under warm showroom light",
                SemanticClaimSlot: "Hook",
                RtlCaptionTemplateFa: "بافت واقعی {nameFa} از نزدیک",
                PreferSellingPointForRtlStub: false))),

        new(TaxonomyDomains.ReelFactory, TaxonomyGroups.ShotArchetype, "HeroLuxury", "HeroLuxury", 2,
            "2. Hero Luxury", "نمای لوکس", "Hero", "#f59e0b", 20,
            SerializeMeta(new ShotArchetypeMeta(
                PromptTemplate: "Photorealistic vertical 9:16 architectural interior video, slow smooth forward dolly toward a backlit luxury feature wall crafted from {name} with warm hidden LED wash, {cue}",
                VisualCueTemplate: "Luxury architectural interior showcase featuring {name} with warm LED wash",
                SemanticClaimSlot: "Luxury",
                RtlCaptionTemplateFa: "نمای لوکس اجرا با {nameFa}",
                PreferSellingPointForRtlStub: false))),

        new(TaxonomyDomains.ReelFactory, TaxonomyGroups.ShotArchetype, "PovDemo", "PovDemo", 3,
            "3. POV Demo", "دمو اول‌شخص", "POV", "#10b981", 30,
            SerializeMeta(new ShotArchetypeMeta(
                PromptTemplate: "Photorealistic vertical 9:16 POV interior video, a person's hand smoothly interacting with a minimalist modern installation of {name} in a sunlit room, {cue}",
                VisualCueTemplate: "POV hand interaction demonstrating {name} in a real interior space",
                SemanticClaimSlot: "UseCase",
                RtlCaptionTemplateFa: "لمس کیفیت {nameFa}",
                PreferSellingPointForRtlStub: true))),

        new(TaxonomyDomains.ReelFactory, TaxonomyGroups.ShotArchetype, "EdgeStrength", "EdgeStrength", 4,
            "4. Edge Strength", "مقاومت لبه", "Edge", "#f97316", 40,
            SerializeMeta(new ShotArchetypeMeta(
                PromptTemplate: "Photorealistic vertical 9:16 extreme macro close-up of a thick {name} architectural edge slowly rotating under crisp studio rim lighting, showing solid multi-layer thickness and precision finish, {cue}",
                VisualCueTemplate: "Macro studio rim-light view of {name} edge thickness and build quality",
                SemanticClaimSlot: "Durability",
                RtlCaptionTemplateFa: "مقاومت و دوام فوق‌العاده",
                PreferSellingPointForRtlStub: true))),

        new(TaxonomyDomains.ReelFactory, TaxonomyGroups.ShotArchetype, "SwatchGrid", "SwatchGrid", 5,
            "5. Swatch Grid", "کالیته رنگ", "Swatch", "#a855f7", 50,
            SerializeMeta(new ShotArchetypeMeta(
                PromptTemplate: "Photorealistic vertical 9:16 overhead tabletop flat-lay video of an organized grid of {name} architectural sample swatches in complementary finishes on a clean matte white desk, {cue}",
                VisualCueTemplate: "Overhead flat-lay swatch grid of {name} finishes and tones",
                SemanticClaimSlot: "Comparison",
                RtlCaptionTemplateFa: "تنوع رنگ و بافت {nameFa}",
                PreferSellingPointForRtlStub: false))),

        new(TaxonomyDomains.ReelFactory, TaxonomyGroups.ShotArchetype, "AmbientCloser", "AmbientCloser", 6,
            "6. Ambient Closer", "نمای پایانی", "Closer", "#6366f1", 60,
            SerializeMeta(new ShotArchetypeMeta(
                PromptTemplate: "Photorealistic vertical 9:16 luxury interior design hero video, floor-to-ceiling {name} architectural installation with soft warm twilight daylight shifting across the surface, {cue}",
                VisualCueTemplate: "Serene twilight interior push-in on floor-to-ceiling {name} installation",
                SemanticClaimSlot: "Cta",
                RtlCaptionTemplateFa: "برای مشاوره {nameFa} پیام بدید",
                PreferSellingPointForRtlStub: true))),

        new(TaxonomyDomains.ReelFactory, TaxonomyGroups.ShotArchetype, "DramaticReveal", "DramaticReveal", 7,
            "7. Dramatic Reveal", "رونمایی دراماتیک", "Reveal", "#ec4899", 70,
            SerializeMeta(new ShotArchetypeMeta(
                PromptTemplate: "Photorealistic vertical 9:16 cinematic architectural reveal, camera slowly emerging from behind a dark minimalist column to unveil a glowing {name} feature wall, {cue}",
                VisualCueTemplate: "Dramatic architectural reveal of {name} feature wall",
                SemanticClaimSlot: "Hook",
                RtlCaptionTemplateFa: "رونمایی از {nameFa} در فضا",
                PreferSellingPointForRtlStub: false))),

        new(TaxonomyDomains.ReelFactory, TaxonomyGroups.ShotArchetype, "TortureTest", "TortureTest", 8,
            "8. Torture Test", "تست مقاومت", "Torture", "#ef4444", 80,
            SerializeMeta(new ShotArchetypeMeta(
                PromptTemplate: "Photorealistic vertical 9:16 studio durability close-up of {name} resisting water droplets and a gentle metallic key pass without scratching, crisp specular highlights, {cue}",
                VisualCueTemplate: "Durability test close-up showing {name} scratch and moisture resistance",
                SemanticClaimSlot: "Durability",
                RtlCaptionTemplateFa: "مقاومت و دوام فوق‌العاده",
                PreferSellingPointForRtlStub: true))),

        new(TaxonomyDomains.ReelFactory, TaxonomyGroups.ShotArchetype, "MaterialCompare", "MaterialCompare", 9,
            "9. Material Compare", "مقایسه متریال", "Compare", "#14b8a6", 90,
            SerializeMeta(new ShotArchetypeMeta(
                PromptTemplate: "Photorealistic vertical 9:16 split-tabletop architectural comparison showing premium {name} beside an ordinary standard finish under identical raking studio light, {cue}",
                VisualCueTemplate: "Side-by-side comparison of {name} against standard material finish",
                SemanticClaimSlot: "Comparison",
                RtlCaptionTemplateFa: "تفاوت {nameFa} با نمونه معمولی",
                PreferSellingPointForRtlStub: true))),

        new(TaxonomyDomains.ReelFactory, TaxonomyGroups.ShotArchetype, "BeforeAfterSpace", "BeforeAfterSpace", 10,
            "10. Before/After Space", "قبل و بعد فضا", "Before/After", "#84cc16", 100,
            SerializeMeta(new ShotArchetypeMeta(
                PromptTemplate: "Photorealistic vertical 9:16 interior architecture showcase panning smoothly across a freshly renovated minimalist space elevated by {name} cladding and warm architectural lighting, {cue}",
                VisualCueTemplate: "Renovated minimalist interior transformed with {name}",
                SemanticClaimSlot: "Luxury",
                RtlCaptionTemplateFa: "تغییر فضا با {nameFa}",
                PreferSellingPointForRtlStub: false))),

        new(TaxonomyDomains.ReelFactory, TaxonomyGroups.ShotArchetype, "HandPickSwatch", "HandPickSwatch", 11,
            "11. Hand-Pick Swatch", "انتخاب سمپل", "HandPick", "#eab308", 110,
            SerializeMeta(new ShotArchetypeMeta(
                PromptTemplate: "Photorealistic vertical 9:16 close-up of an interior designer's hand lifting a single {name} sample board out of a curated wooden sample tray toward natural window light, {cue}",
                VisualCueTemplate: "Designer hand picking {name} sample board into natural window light",
                SemanticClaimSlot: "Comparison",
                RtlCaptionTemplateFa: "تنوع رنگ و بافت {nameFa}",
                PreferSellingPointForRtlStub: false))),

        new(TaxonomyDomains.ReelFactory, TaxonomyGroups.ShotArchetype, "DetailInstall", "DetailInstall", 12,
            "12. Detail Install", "جزئیات اجرا", "Detail", "#06b6d4", 120,
            SerializeMeta(new ShotArchetypeMeta(
                PromptTemplate: "Photorealistic vertical 9:16 architectural detail shot tracking slowly along a razor-clean mitered corner and flush mounting seam of {name}, {cue}",
                VisualCueTemplate: "Precision mitered corner and seamless installation detail of {name}",
                SemanticClaimSlot: "UseCase",
                RtlCaptionTemplateFa: "اجرای دقیق و اتصالات بدون درز",
                PreferSellingPointForRtlStub: false))),

        // =====================================================================
        // MaterialCategory (8 built-in categories)
        // =====================================================================
        new(TaxonomyDomains.ReelFactory, TaxonomyGroups.MaterialCategory, "Glass", "Glass", 1,
            "Glass", "شیشه", "Glass", "#38bdf8", 10,
            SerializeMeta(new MaterialCategoryMeta("crisp light refraction, specular glass reflections, subtle internal depth"))),

        new(TaxonomyDomains.ReelFactory, TaxonomyGroups.MaterialCategory, "StoneAndMarble", "StoneAndMarble", 2,
            "Stone & Marble", "سنگ و مرمر", "Stone", "#94a3b8", 20,
            SerializeMeta(new MaterialCategoryMeta("natural mineral veining, honed or bookmatched stone grain, subtle crystalline sheen"))),

        new(TaxonomyDomains.ReelFactory, TaxonomyGroups.MaterialCategory, "WoodAndFluted", "WoodAndFluted", 3,
            "Wood & Fluted", "چوب و ترموود", "Wood", "#d97706", 30,
            SerializeMeta(new MaterialCategoryMeta("warm tactile wood grain, crisp fluted shadow grooves, organic matte satin finish"))),

        new(TaxonomyDomains.ReelFactory, TaxonomyGroups.MaterialCategory, "WallPanel", "WallPanel", 4,
            "Wall Panel", "پنل دیواری", "Wall", "#8b5cf6", 40,
            SerializeMeta(new MaterialCategoryMeta("seamless architectural relief, precision shadow-gap joints, uniform matte sheen"))),

        new(TaxonomyDomains.ReelFactory, TaxonomyGroups.MaterialCategory, "Flooring", "Flooring", 5,
            "Flooring", "کفپوش", "Floor", "#10b981", 50,
            SerializeMeta(new MaterialCategoryMeta("natural daylight grazing across plank/tile joints, realistic foot-level surface reflections"))),

        new(TaxonomyDomains.ReelFactory, TaxonomyGroups.MaterialCategory, "MetalAndHardware", "MetalAndHardware", 6,
            "Metal & Hardware", "فلز و یراق", "Metal", "#64748b", 60,
            SerializeMeta(new MaterialCategoryMeta("brushed anodized metallic sheen, crisp chamfered highlights, precision industrial finish"))),

        new(TaxonomyDomains.ReelFactory, TaxonomyGroups.MaterialCategory, "FabricAndAcoustic", "FabricAndAcoustic", 7,
            "Fabric & Acoustic", "پارچه و آکوستیک", "Fabric", "#ec4899", 70,
            SerializeMeta(new MaterialCategoryMeta("soft woven textile fibers, tactile acoustic depth, warm diffused light absorption"))),

        new(TaxonomyDomains.ReelFactory, TaxonomyGroups.MaterialCategory, "Other", "Other", 99,
            "Other", "سایر", "Other", "#71717a", 990,
            SerializeMeta(new MaterialCategoryMeta("authentic architectural surface detail, balanced studio and daylight reflections"))),

        // =====================================================================
        // PresetCategory (4 built-in Film Studio preset axes)
        // =====================================================================
        new(TaxonomyDomains.FilmStudio, TaxonomyGroups.PresetCategory, "Framing", "Framing", 1,
            "Framing & Lens", "قاب‌بندی و لنز", "Framing", "#38bdf8", 10,
            SerializeMeta(new PresetCategoryMeta("Shot scale, focal length, and composition framing presets"))),

        new(TaxonomyDomains.FilmStudio, TaxonomyGroups.PresetCategory, "CameraMove", "CameraMove", 2,
            "Camera Movement", "حرکت دوربین", "Camera", "#10b981", 20,
            SerializeMeta(new PresetCategoryMeta("Dolly, steadicam, crane, handheld, and rack-focus camera moves"))),

        new(TaxonomyDomains.FilmStudio, TaxonomyGroups.PresetCategory, "LightingStock", "LightingStock", 3,
            "Lighting & Film Stock", "نورپردازی و فیلم", "Lighting", "#f59e0b", 30,
            SerializeMeta(new PresetCategoryMeta("Key/fill lighting setups and film stock emulation looks"))),

        new(TaxonomyDomains.FilmStudio, TaxonomyGroups.PresetCategory, "Custom", "Custom", 99,
            "Custom", "سفارشی", "Custom", "#71717a", 990,
            SerializeMeta(new PresetCategoryMeta("User-defined cinematography presets", AllowMultipleSelection: true))),

        // =====================================================================
        // LookbookKind (4 built-in Film Studio Lookbook subject kinds)
        // =====================================================================
        new(TaxonomyDomains.FilmStudio, TaxonomyGroups.LookbookKind, "Character", "Character", 1,
            "Character", "شخصیت", "Char", "#38bdf8", 10,
            SerializeMeta(new LookbookKindMeta("Lead or supporting actor appearance & wardrobe anchor"))),

        new(TaxonomyDomains.FilmStudio, TaxonomyGroups.LookbookKind, "Location", "Location", 2,
            "Location", "لوکیشن", "Loc", "#10b981", 20,
            SerializeMeta(new LookbookKindMeta("Architectural set or environment continuity anchor"))),

        new(TaxonomyDomains.FilmStudio, TaxonomyGroups.LookbookKind, "Prop", "Prop", 3,
            "Prop", "اکسسوار", "Prop", "#f59e0b", 30,
            SerializeMeta(new LookbookKindMeta("Hero object, vehicle, or signature prop anchor"))),

        new(TaxonomyDomains.FilmStudio, TaxonomyGroups.LookbookKind, "LightingRig", "LightingRig", 4,
            "Lighting Rig", "نورپردازی", "Rig", "#a855f7", 40,
            SerializeMeta(new LookbookKindMeta("Consistent lighting rig and color atmosphere anchor")))
    ];
}
