using ComfyOrchestrator.Domain.Enums;

namespace ComfyOrchestrator.Domain.Catalogs;

public static class BuiltInFilmPresetCatalog
{
    public sealed record SeedPreset(
        string PackKey,
        string Category,
        string Key,
        string Label,
        string PromptFragment,
        string? CameraMetaJson,
        int SortOrder);

    public static readonly IReadOnlyList<SeedPreset> All =
    [
        // Framing / Shot Types
        new("film-framing", "Framing", "establishing-wide", "Establishing Wide",
            "wide establishing shot, deep architectural perspective, full environment context",
            """{"lensMm":21,"framing":"wide"}""", 10),
        new("film-framing", "Framing", "anamorphic-cu", "Anamorphic Close-Up",
            "anamorphic close-up portrait, 50mm anamorphic bokeh, shallow depth of field, subtle oval highlights",
            """{"lensMm":50,"aspect":"2.39:1","framing":"close-up"}""", 20),
        new("film-framing", "Framing", "over-shoulder", "Over-the-Shoulder",
            "over-the-shoulder two-shot framing, foreground subject silhouette, crisp background focus",
            """{"lensMm":40,"framing":"ots"}""", 30),
        new("film-framing", "Framing", "dutch-angle", "Dutch Angle",
            "canted dutch angle framing, dynamic tilted horizon, dramatic psychological tension",
            """{"lensMm":28,"rollDeg":14,"framing":"dutch"}""", 40),
        new("film-framing", "Framing", "prop-insert", "Prop Insert Macro",
            "tight macro insert shot, razor-thin focus plane, tactile surface detail",
            """{"lensMm":85,"framing":"macro"}""", 50),
        new("film-framing", "Framing", "vfx-plate", "VFX Clean Plate",
            "clean locked background plate, neutral even exposure, zero foreground motion",
            """{"lensMm":35,"framing":"plate"}""", 60),

        // Camera Movements
        new("film-camera", "CameraMove", "locked-tripod", "Locked-Off Tripod",
            "locked-off tripod camera, rock-steady horizon, subtle subject motion only",
            """{"movement":"static"}""", 110),
        new("film-camera", "CameraMove", "slow-dolly-in", "Slow Dolly Push-In",
            "slow smooth forward dolly push-in on precision track, optical parallax",
            """{"movement":"dolly-in"}""", 120),
        new("film-camera", "CameraMove", "steadicam-track", "Steadicam Lateral Track",
            "fluid steadicam lateral tracking move gliding alongside subject",
            """{"movement":"track-lateral"}""", 130),
        new("film-camera", "CameraMove", "handheld-verite", "Handheld Cinema Verite",
            "subtle organic handheld cinema verite micro-breathing, intimate documentary feel",
            """{"movement":"handheld"}""", 140),
        new("film-camera", "CameraMove", "crane-rise", "Crane / Jib Rise",
            "sweeping crane jib rise revealing scale and geometry below",
            """{"movement":"crane-up"}""", 150),
        new("film-camera", "CameraMove", "rack-focus", "Rack Focus Shift",
            "deliberate cinematic rack focus transition from foreground plane to background subject",
            """{"movement":"rack-focus"}""", 160),

        // Lighting & Film Stock
        new("film-lighting", "LightingStock", "chiaroscuro", "Chiaroscuro Low-Key",
            "high-contrast chiaroscuro low-key lighting, sculpted rim light, deep velvety shadows",
            """{"lighting":"low-key","contrast":"high"}""", 210),
        new("film-lighting", "LightingStock", "golden-hour-haze", "Golden Hour Backlit Haze",
            "warm golden hour backlight piercing atmospheric haze, soft lens flare, natural warmth",
            """{"lighting":"golden-hour","kelvin":3200}""", 220),
        new("film-lighting", "LightingStock", "tungsten-cyan", "Practical Tungsten + Cyan Fill",
            "warm 2800K practical tungsten key light balanced against cool cyan window fill",
            """{"lighting":"mixed-practical","kelvin":2800}""", 230),
        new("film-lighting", "LightingStock", "sodium-night", "Sodium-Vapor Night Exterior",
            "rain-slicked night exterior lit by amber sodium-vapor streetlights and wet asphalt speculars",
            """{"lighting":"sodium-night","timeOfDay":"night"}""", 240),
        new("film-lighting", "LightingStock", "kodak-500t", "35mm Kodak Vision3 500T",
            "shot on 35mm Kodak Vision3 500T film stock, subtle organic grain, gentle highlight halation",
            """{"stock":"vision3-500t","grain":"subtle"}""", 250)
    ];
}
