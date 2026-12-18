namespace ComfyOrchestrator.Application.Features.SequenceAssembly;

public sealed record SequenceOutputProfile(
    string Id,
    string DisplayName,
    int Width,
    int Height,
    double Fps)
{
    public static readonly SequenceOutputProfile InstagramVerticalReel = new("9:16", "Vertical Reel (9:16)", 1080, 1920, 30.0);
    public static readonly SequenceOutputProfile CinemaFlat16x9 = new("16:9", "HD Widescreen (16:9)", 1920, 1080, 24.0);
    public static readonly SequenceOutputProfile Anamorphic239 = new("2.39:1", "CinemaScope (2.39:1)", 1920, 804, 24.0);
    public static readonly SequenceOutputProfile AcademyFlat185 = new("1.85:1", "Theatrical Flat (1.85:1)", 1920, 1038, 24.0);

    public static readonly IReadOnlyList<SequenceOutputProfile> All =
    [
        InstagramVerticalReel,
        CinemaFlat16x9,
        Anamorphic239,
        AcademyFlat185
    ];

    public static bool TryResolve(string? id, out SequenceOutputProfile? profile, double? fpsOverride = null)
    {
        SequenceOutputProfile? baseProfile = id?.Trim() switch
        {
            "9:16" => InstagramVerticalReel,
            "16:9" => CinemaFlat16x9,
            "2.39:1" => Anamorphic239,
            "1.85:1" => AcademyFlat185,
            _ => null
        };
        if (baseProfile is null)
        {
            profile = null;
            return false;
        }

        profile = fpsOverride.HasValue && fpsOverride.Value > 0
            ? baseProfile with { Fps = fpsOverride.Value }
            : baseProfile;
        return true;
    }

    public static SequenceOutputProfile Resolve(string? id, double? fpsOverride = null)
    {
        if (TryResolve(id, out var resolved, fpsOverride) && resolved is not null)
            return resolved;
        var baseProfile = InstagramVerticalReel;
        if (fpsOverride.HasValue && fpsOverride.Value > 0)
            return baseProfile with { Fps = fpsOverride.Value };
        return baseProfile;
    }
}
