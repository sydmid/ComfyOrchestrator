using System.Globalization;
using System.Text;
using ComfyOrchestrator.Api.Infrastructure.Media;
using ComfyOrchestrator.Api.Infrastructure.Options;
using ComfyOrchestrator.Api.Infrastructure.Persistence;
using Microsoft.Extensions.Options;

namespace ComfyOrchestrator.Api.Features.SequenceAssembly;

public enum SequenceScaleMode
{
    FillCrop,
    FitLetterbox
}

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

public sealed record SequenceSlotInput(
    int OrderIndex,
    string AbsFilePath,
    MediaType MediaType,
    double ClipDurationSec,
    double TrimStartSec,
    double TrimEndSec,
    double HoldDurationSec,
    string ShotLabel,
    long? Seed = null,
    string? TemplateKey = null);

public sealed record SequenceAssemblyRequest(
    string OutputRelDir,
    string OutputFileName,
    SequenceOutputProfile OutputProfile,
    SequenceScaleMode ScaleMode = SequenceScaleMode.FillCrop,
    bool BurnInSlate = false,
    bool StripAudio = true);

public sealed record SequenceAssemblyResult(
    string RelMp4Path,
    string AbsMp4Path,
    double ActualDurationSec,
    int Width,
    int Height,
    double Fps);

/// <summary>
/// Domain-agnostic FFmpeg sequence assembler shared by both vertical Instagram Reels (Layer B1)
/// and multi-format widescreen Film Sequences / animatics (Layer B2).
/// </summary>
public sealed class SequenceAssemblerService(
    IMediaTool mediaTool,
    IOptions<StorageOptions> storageOptions,
    ILogger<SequenceAssemblerService> logger)
{
    private static readonly string[] FontCandidates =
    [
        @"C:\Windows\Fonts\consola.ttf",
        @"C:\Windows\Fonts\arial.ttf",
        "/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf",
        "/usr/share/fonts/TTF/DejaVuSans.ttf"
    ];

    public async Task<SequenceAssemblyResult> AssembleAsync(
        SequenceAssemblyRequest request,
        IReadOnlyList<SequenceSlotInput> orderedSlots,
        CancellationToken ct = default)
    {
        if (orderedSlots.Count == 0)
            throw new InvalidOperationException("Cannot assemble a sequence with zero shots.");

        var mediaRoot = Path.GetFullPath(storageOptions.Value.MediaRoot);
        var profile = request.OutputProfile;
        var fpsStr = profile.Fps.ToString("0.###", CultureInfo.InvariantCulture);

        string? escapedFontPath = null;
        if (request.BurnInSlate)
        {
            var font = ResolveSystemFontPath();
            if (font is null)
            {
                logger.LogWarning("BurnInSlate requested, but no system TTF font was found; skipping drawtext overlay.");
            }
            else
            {
                escapedFontPath = EscapeFfmpegFilterPath(font);
            }
        }

        var inputSpecs = new List<SequenceInputSpec>(orderedSlots.Count);
        var filterSb = new StringBuilder();
        var concatInputs = new StringBuilder();

        for (var i = 0; i < orderedSlots.Count; i++)
        {
            var slot = orderedSlots[i];
            if (!File.Exists(slot.AbsFilePath))
                throw new FileNotFoundException($"Source clip file not found: {slot.AbsFilePath}", slot.AbsFilePath);

            var isStill = slot.MediaType == MediaType.Image;
            if (isStill)
            {
                var holdSec = Math.Max(0.2, slot.HoldDurationSec > 0 ? slot.HoldDurationSec : (slot.TrimEndSec - slot.TrimStartSec));
                if (holdSec <= 0) holdSec = 2.0;
                inputSpecs.Add(new SequenceInputSpec(slot.AbsFilePath, IsStillImage: true, StillDurationSec: holdSec, Fps: profile.Fps));
                filterSb.Append($"[{i}:v]setpts=PTS-STARTPTS,");
            }
            else
            {
                if (slot.TrimStartSec < 0 || slot.TrimEndSec <= slot.TrimStartSec)
                    throw new InvalidOperationException($"Invalid trim range [{slot.TrimStartSec:0.###}, {slot.TrimEndSec:0.###}] on slot {slot.OrderIndex}.");

                if (slot.ClipDurationSec > 0 && slot.TrimEndSec > slot.ClipDurationSec + 0.05)
                    throw new InvalidOperationException($"TrimEndSec ({slot.TrimEndSec:0.###}s) exceeds clip duration ({slot.ClipDurationSec:0.###}s) on slot {slot.OrderIndex}.");

                var clampedEnd = slot.ClipDurationSec > 0 ? Math.Min(slot.TrimEndSec, slot.ClipDurationSec) : slot.TrimEndSec;
                var startStr = slot.TrimStartSec.ToString("0.###", CultureInfo.InvariantCulture);
                var endStr = clampedEnd.ToString("0.###", CultureInfo.InvariantCulture);

                inputSpecs.Add(new SequenceInputSpec(slot.AbsFilePath));
                filterSb.Append($"[{i}:v]trim=start={startStr}:end={endStr},setpts=PTS-STARTPTS,");
            }

            if (request.ScaleMode == SequenceScaleMode.FitLetterbox)
            {
                filterSb.Append(
                    $"scale={profile.Width}:{profile.Height}:force_original_aspect_ratio=decrease," +
                    $"pad={profile.Width}:{profile.Height}:(ow-iw)/2:(oh-ih)/2:black," +
                    $"fps={fpsStr},setsar=1");
            }
            else
            {
                filterSb.Append(
                    $"scale={profile.Width}:{profile.Height}:force_original_aspect_ratio=increase," +
                    $"crop={profile.Width}:{profile.Height}," +
                    $"fps={fpsStr},setsar=1");
            }

            if (escapedFontPath is not null)
            {
                var slateParts = new List<string> { slot.ShotLabel };
                if (!string.IsNullOrWhiteSpace(slot.TemplateKey))
                    slateParts.Add(slot.TemplateKey);
                if (slot.Seed.HasValue)
                    slateParts.Add($"seed {slot.Seed.Value}");

                var slateText = EscapeDrawtextText(string.Join(" | ", slateParts));
                filterSb.Append(
                    $",drawtext=fontfile='{escapedFontPath}':expansion=none:text='{slateText}':" +
                    "x=24:y=h-th-24:fontsize=24:fontcolor=white:box=1:boxcolor=black@0.6:boxborderw=8");
            }

            filterSb.Append($"[v{i}];");
            concatInputs.Append($"[v{i}]");
        }

        filterSb.Append($"{concatInputs}concat=n={orderedSlots.Count}:v=1:a=0[concatv]");

        if (escapedFontPath is not null)
        {
            filterSb.Append(
                $";[concatv]drawtext=fontfile='{escapedFontPath}':text='%{{pts\\:hms}}':" +
                "x=w-tw-24:y=h-th-24:fontsize=24:fontcolor=white:box=1:boxcolor=black@0.6:boxborderw=8[outv]");
        }
        else
        {
            filterSb.Append(";[concatv]null[outv]");
        }

        var relDir = request.OutputRelDir.Replace('\\', '/').Trim('/');
        var absDir = Path.Combine(mediaRoot, relDir);
        Directory.CreateDirectory(absDir);

        var relOut = $"{relDir}/{request.OutputFileName}";
        var absOut = Path.Combine(absDir, request.OutputFileName);
        var tmpOut = Path.Combine(absDir, $"{Path.GetFileNameWithoutExtension(request.OutputFileName)}.{Guid.NewGuid():N}.tmp.mp4");

        try
        {
            await mediaTool.AssembleSequenceFilterComplexAsync(
                inputSpecs,
                filterSb.ToString(),
                tmpOut,
                TimeSpan.FromMinutes(3),
                ct);

            var probe = await mediaTool.ProbeAsync(tmpOut, ct);
            if (request.StripAudio && probe.HasAudio)
                throw new InvalidOperationException("Assembled sequence unexpectedly contains an audio stream.");
            if (probe.Width != profile.Width || probe.Height != profile.Height)
                throw new InvalidOperationException($"Assembled sequence dimensions {probe.Width}x{probe.Height} do not match {profile.Width}x{profile.Height}.");
            if (probe.DurationMs <= 0)
                throw new InvalidOperationException("Assembled sequence has zero duration.");

            File.Move(tmpOut, absOut, overwrite: true);
            return new SequenceAssemblyResult(
                RelMp4Path: relOut,
                AbsMp4Path: absOut,
                ActualDurationSec: Math.Round(probe.DurationMs / 1000.0, 3),
                Width: probe.Width,
                Height: probe.Height,
                Fps: probe.Fps > 0 ? probe.Fps : profile.Fps);
        }
        finally
        {
            try { if (File.Exists(tmpOut)) File.Delete(tmpOut); } catch { /* ignore */ }
        }
    }

    public static string? ResolveSystemFontPath()
        => FontCandidates.FirstOrDefault(File.Exists);

    public static string EscapeFfmpegFilterPath(string path)
        => path.Replace('\\', '/').Replace(":", "\\:", StringComparison.Ordinal);

    public static string EscapeDrawtextText(string text)
        => text
            .Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace(":", "\\:", StringComparison.Ordinal)
            .Replace("'", "'\\''", StringComparison.Ordinal);
}
