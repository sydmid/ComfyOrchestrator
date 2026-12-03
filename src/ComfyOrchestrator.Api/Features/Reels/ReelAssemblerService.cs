using System.Globalization;
using System.Text;
using ComfyOrchestrator.Api.Infrastructure.Media;
using ComfyOrchestrator.Api.Infrastructure.Options;
using ComfyOrchestrator.Api.Infrastructure.Persistence;
using Microsoft.Extensions.Options;

namespace ComfyOrchestrator.Api.Features.Reels;

public sealed record ReelAssemblyResult(
    string RelMp4Path,
    string AbsMp4Path,
    double ActualDurationSec);

public sealed class ReelAssemblerService(
    IMediaTool mediaTool,
    IOptions<StorageOptions> storageOptions)
{
    public async Task<ReelAssemblyResult> AssembleSilentReelAsync(
        ReelDraft reel,
        IReadOnlyList<ReelSlot> orderedSlots,
        bool preferUpscaled = true,
        CancellationToken ct = default)
    {
        if (orderedSlots.Count == 0)
            throw new InvalidOperationException("Cannot assemble a reel with zero slots.");

        var mediaRoot = Path.GetFullPath(storageOptions.Value.MediaRoot);
        var inputPaths = new List<string>(orderedSlots.Count);
        var filterSb = new StringBuilder();
        var concatInputs = new StringBuilder();

        for (var i = 0; i < orderedSlots.Count; i++)
        {
            var slot = orderedSlots[i];
            var clip = slot.OutputClip
                ?? throw new InvalidOperationException($"Slot {slot.OrderIndex} is missing its OutputClip.");

            var useUpscaled = preferUpscaled &&
                clip.UpscaleStatus == ClipUpscaleStatus.Ready &&
                !string.IsNullOrWhiteSpace(clip.UpscaledFilePath) &&
                File.Exists(Path.Combine(mediaRoot, clip.UpscaledFilePath));
            var absClipPath = Path.Combine(mediaRoot, useUpscaled ? clip.UpscaledFilePath! : clip.StoragePath);
            if (!File.Exists(absClipPath))
                throw new FileNotFoundException($"Source clip file not found: {clip.StoragePath}", absClipPath);

            var clipDurSec = clip.DurationMs / 1000.0;
            if (slot.TrimStartSec < 0 || slot.TrimEndSec <= slot.TrimStartSec)
                throw new InvalidOperationException($"Invalid trim range [{slot.TrimStartSec:0.###}, {slot.TrimEndSec:0.###}] on slot {slot.OrderIndex}.");

            if (clipDurSec > 0 && slot.TrimEndSec > clipDurSec + 0.05)
                throw new InvalidOperationException($"TrimEndSec ({slot.TrimEndSec:0.###}s) exceeds clip duration ({clipDurSec:0.###}s) on slot {slot.OrderIndex}.");

            var clampedEnd = clipDurSec > 0 ? Math.Min(slot.TrimEndSec, clipDurSec) : slot.TrimEndSec;
            var startStr = slot.TrimStartSec.ToString("0.###", CultureInfo.InvariantCulture);
            var endStr = clampedEnd.ToString("0.###", CultureInfo.InvariantCulture);

            inputPaths.Add(absClipPath);
            filterSb.Append(
                $"[{i}:v]trim=start={startStr}:end={endStr},setpts=PTS-STARTPTS," +
                $"scale=1080:1920:force_original_aspect_ratio=increase,crop=1080:1920,fps=30,setsar=1[v{i}];");
            concatInputs.Append($"[v{i}]");
        }

        filterSb.Append($"{concatInputs}concat=n={orderedSlots.Count}:v=1:a=0[outv]");

        var relDir = Path.Combine("reels", reel.Id.ToString("N")).Replace('\\', '/');
        var absDir = Path.Combine(mediaRoot, relDir);
        Directory.CreateDirectory(absDir);

        var relOut = $"{relDir}/silent_reel.mp4";
        var absOut = Path.Combine(absDir, "silent_reel.mp4");
        var tmpOut = Path.Combine(absDir, $"silent_reel.{Guid.NewGuid():N}.tmp.mp4");

        try
        {
            await mediaTool.AssembleFilterComplexAsync(
                inputPaths,
                filterSb.ToString(),
                tmpOut,
                TimeSpan.FromMinutes(2),
                ct);

            var probe = await mediaTool.ProbeAsync(tmpOut, ct);
            if (probe.HasAudio)
                throw new InvalidOperationException("Assembled reel unexpectedly contains an audio stream.");
            if (probe.Width != 1080 || probe.Height != 1920)
                throw new InvalidOperationException($"Assembled reel dimensions {probe.Width}x{probe.Height} do not match 1080x1920.");
            if (probe.DurationMs <= 0)
                throw new InvalidOperationException("Assembled reel has zero duration.");

            File.Move(tmpOut, absOut, overwrite: true);
            return new ReelAssemblyResult(relOut, absOut, Math.Round(probe.DurationMs / 1000.0, 3));
        }
        finally
        {
            try { if (File.Exists(tmpOut)) File.Delete(tmpOut); } catch { /* ignore */ }
        }
    }
}
