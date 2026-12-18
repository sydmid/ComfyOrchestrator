using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using ComfyOrchestrator.Api.Features.SequenceAssembly;
using ComfyOrchestrator.Api.Infrastructure.Persistence;
using ComfyOrchestrator.Domain.Entities;
using ComfyOrchestrator.Domain.Enums;

namespace ComfyOrchestrator.Api.Features.FilmSequences;

public static partial class NleTimelineExporter
{
    private static readonly JsonSerializerOptions PrettyJson = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public static string BuildOtioJson(
        FilmSequence sequence,
        IReadOnlyList<FilmSequenceShot> orderedShots,
        string mediaRoot,
        bool relativeUri = false)
    {
        var rate = ResolveFps(sequence);
        var children = new JsonArray();

        for (var i = 0; i < orderedShots.Count; i++)
        {
            var shot = orderedShots[i];
            var clip = shot.OutputClip;
            var (relPath, absPath, isUpscaled) = ResolveClipPaths(clip, sequence.PreferUpscaled, mediaRoot);

            var isStill = clip?.MediaType == MediaType.Image;
            var startSec = isStill ? 0.0 : Math.Max(0.0, shot.TrimStartSec);
            var durSec = ResolveShotDurationSec(shot, clip);

            var targetUrl = relativeUri
                ? relPath.Replace('\\', '/')
                : (!string.IsNullOrEmpty(absPath) ? new Uri(absPath).AbsoluteUri : "");

            var clipName = !string.IsNullOrWhiteSpace(shot.ShotCode)
                ? shot.ShotCode!
                : $"Shot_{i + 1:D3}";

            var availDurSec = isStill
                ? durSec
                : Math.Max(durSec, (clip?.DurationMs ?? 0) / 1000.0);

            var otioClip = new JsonObject
            {
                ["OTIO_SCHEMA"] = "Clip.1",
                ["name"] = clipName,
                ["source_range"] = BuildTimeRange(startSec, durSec, rate),
                ["media_reference"] = new JsonObject
                {
                    ["OTIO_SCHEMA"] = "ExternalReference.1",
                    ["target_url"] = targetUrl,
                    ["available_range"] = BuildTimeRange(0.0, availDurSec, rate)
                },
                ["metadata"] = new JsonObject
                {
                    ["comfyOrchestrator"] = new JsonObject
                    {
                        ["shotId"] = shot.Id.ToString(),
                        ["clipId"] = shot.OutputClipId.ToString(),
                        ["shotCode"] = shot.ShotCode,
                        ["directorNote"] = shot.DirectorNote,
                        ["seed"] = clip?.Seed,
                        ["prompt"] = clip?.Prompt,
                        ["templateKey"] = clip?.TemplateKey,
                        ["isUpscaled"] = isUpscaled,
                        ["isStillImage"] = isStill
                    }
                }
            };
            children.Add(otioClip);
        }

        var timeline = new JsonObject
        {
            ["OTIO_SCHEMA"] = "Timeline.1",
            ["name"] = sequence.Title,
            ["global_start_time"] = BuildRationalTime(0.0, rate),
            ["metadata"] = new JsonObject
            {
                ["comfyOrchestrator"] = new JsonObject
                {
                    ["sequenceId"] = sequence.Id.ToString(),
                    ["outputProfile"] = sequence.OutputProfile,
                    ["scaleMode"] = sequence.ScaleMode.ToString(),
                    ["targetFps"] = rate
                }
            },
            ["tracks"] = new JsonObject
            {
                ["OTIO_SCHEMA"] = "Stack.1",
                ["name"] = "tracks",
                ["children"] = new JsonArray
                {
                    new JsonObject
                    {
                        ["OTIO_SCHEMA"] = "Track.1",
                        ["name"] = "V1",
                        ["kind"] = "Video",
                        ["children"] = children
                    }
                }
            }
        };

        return timeline.ToJsonString(PrettyJson);
    }

    public static string BuildCmx3600Edl(
        FilmSequence sequence,
        IReadOnlyList<FilmSequenceShot> orderedShots,
        string mediaRoot)
    {
        var rate = ResolveFps(sequence);
        var sb = new StringBuilder();
        sb.AppendLine($"TITLE: {SanitizeLine(sequence.Title)}");
        sb.AppendLine("FCM: NON-DROP FRAME");
        sb.AppendLine();

        var recCursorSec = 0.0;

        for (var i = 0; i < orderedShots.Count; i++)
        {
            var shot = orderedShots[i];
            var clip = shot.OutputClip;
            var (_, absPath, _) = ResolveClipPaths(clip, sequence.PreferUpscaled, mediaRoot);

            var isStill = clip?.MediaType == MediaType.Image;
            var srcInSec = isStill ? 0.0 : Math.Max(0.0, shot.TrimStartSec);
            var durSec = ResolveShotDurationSec(shot, clip);
            var srcOutSec = srcInSec + durSec;
            var recInSec = recCursorSec;
            var recOutSec = recCursorSec + durSec;
            recCursorSec = recOutSec;

            var eventNo = $"{i + 1:D3}";
            var reelRaw = !string.IsNullOrWhiteSpace(shot.ShotCode) ? shot.ShotCode! : $"SHOT{i + 1:D3}";
            var reel = SanitizeEdlReel(reelRaw);

            var srcInTc = FormatSmpteTimecode(srcInSec, rate);
            var srcOutTc = FormatSmpteTimecode(srcOutSec, rate);
            var recInTc = FormatSmpteTimecode(recInSec, rate);
            var recOutTc = FormatSmpteTimecode(recOutSec, rate);

            sb.AppendLine($"{eventNo}  {reel,-8} V     C        {srcInTc} {srcOutTc} {recInTc} {recOutTc}");
            var fileName = !string.IsNullOrEmpty(absPath) ? Path.GetFileName(absPath) : $"{shot.OutputClipId:N}.mp4";
            sb.AppendLine($"* FROM CLIP NAME: {fileName}");
            if (!string.IsNullOrWhiteSpace(shot.DirectorNote) || clip?.Seed is not null)
            {
                var commentParts = new List<string>();
                if (clip?.Seed is not null) commentParts.Add($"Seed={clip.Seed}");
                if (!string.IsNullOrWhiteSpace(shot.DirectorNote)) commentParts.Add(SanitizeLine(shot.DirectorNote!));
                sb.AppendLine($"* COMMENT: {string.Join(" | ", commentParts)}");
            }
            sb.AppendLine();
        }

        return sb.ToString();
    }

    public static string BuildShotListJson(
        FilmSequence sequence,
        IReadOnlyList<FilmSequenceShot> orderedShots,
        string mediaRoot)
    {
        var rate = ResolveFps(sequence);
        var profile = SequenceOutputProfile.Resolve(sequence.OutputProfile, rate);
        var cursor = 0.0;
        var shotsArr = new JsonArray();

        for (var i = 0; i < orderedShots.Count; i++)
        {
            var shot = orderedShots[i];
            var clip = shot.OutputClip;
            var (relPath, absPath, isUpscaled) = ResolveClipPaths(clip, sequence.PreferUpscaled, mediaRoot);
            var durSec = ResolveShotDurationSec(shot, clip);
            var start = Math.Round(cursor, 3);
            var end = Math.Round(cursor + durSec, 3);
            cursor = end;

            shotsArr.Add(new JsonObject
            {
                ["orderIndex"] = shot.OrderIndex,
                ["shotId"] = shot.Id.ToString(),
                ["clipId"] = shot.OutputClipId.ToString(),
                ["shotCode"] = shot.ShotCode ?? $"Shot_{i + 1:D3}",
                ["mediaType"] = clip?.MediaType.ToString() ?? "Video",
                ["trimStartSec"] = shot.TrimStartSec,
                ["trimEndSec"] = shot.TrimEndSec,
                ["holdDurationSec"] = shot.HoldDurationSec,
                ["effectiveDurationSec"] = Math.Round(durSec, 3),
                ["recordTimecodeIn"] = FormatSmpteTimecode(start, rate),
                ["recordTimecodeOut"] = FormatSmpteTimecode(end, rate),
                ["seed"] = clip?.Seed,
                ["prompt"] = clip?.Prompt,
                ["templateKey"] = clip?.TemplateKey,
                ["directorNote"] = shot.DirectorNote,
                ["isUpscaled"] = isUpscaled,
                ["relativePath"] = relPath,
                ["absolutePath"] = absPath
            });
        }

        var root = new JsonObject
        {
            ["sequenceId"] = sequence.Id.ToString(),
            ["title"] = sequence.Title,
            ["outputProfile"] = profile.Id,
            ["width"] = profile.Width,
            ["height"] = profile.Height,
            ["fps"] = rate,
            ["scaleMode"] = sequence.ScaleMode.ToString(),
            ["totalDurationSec"] = Math.Round(cursor, 3),
            ["shots"] = shotsArr
        };

        return root.ToJsonString(PrettyJson);
    }

    public static double ResolveShotDurationSec(FilmSequenceShot shot, OutputClip? clip)
    {
        if (clip?.MediaType == MediaType.Image)
            return Math.Max(0.2, shot.HoldDurationSec);
        return Math.Max(0.1, shot.TrimEndSec - shot.TrimStartSec);
    }

    public static long ToRationalFrames(double seconds, double rate)
        => (long)Math.Round(Math.Max(0.0, seconds) * rate, MidpointRounding.AwayFromZero);

    public static string FormatSmpteTimecode(double seconds, double rate)
    {
        var intRate = Math.Max(1, (int)Math.Round(rate));
        var totalFrames = (long)Math.Round(Math.Max(0.0, seconds) * intRate, MidpointRounding.AwayFromZero);
        var frames = totalFrames % intRate;
        var totalSec = totalFrames / intRate;
        var secs = totalSec % 60;
        var mins = (totalSec / 60) % 60;
        var hours = totalSec / 3600;
        return $"{hours:D2}:{mins:D2}:{secs:D2}:{frames:D2}";
    }

    private static double ResolveFps(FilmSequence seq)
    {
        if (seq.TargetFps > 0) return seq.TargetFps;
        return SequenceOutputProfile.Resolve(seq.OutputProfile).Fps;
    }

    private static JsonObject BuildRationalTime(double seconds, double rate) => new()
    {
        ["OTIO_SCHEMA"] = "RationalTime.1",
        ["value"] = ToRationalFrames(seconds, rate),
        ["rate"] = rate
    };

    private static JsonObject BuildTimeRange(double startSec, double durationSec, double rate) => new()
    {
        ["OTIO_SCHEMA"] = "TimeRange.1",
        ["start_time"] = BuildRationalTime(startSec, rate),
        ["duration"] = new JsonObject
        {
            ["OTIO_SCHEMA"] = "RationalTime.1",
            ["value"] = Math.Max(1L, ToRationalFrames(durationSec, rate)),
            ["rate"] = rate
        }
    };

    private static (string RelPath, string AbsPath, bool IsUpscaled) ResolveClipPaths(OutputClip? clip, bool preferUpscaled, string mediaRoot)
    {
        if (clip is null) return ("", "", false);
        var useUpscaled = preferUpscaled &&
            clip.UpscaleStatus == ClipUpscaleStatus.Ready &&
            !string.IsNullOrWhiteSpace(clip.UpscaledFilePath);
        var rel = useUpscaled ? clip.UpscaledFilePath! : clip.StoragePath;
        var abs = string.IsNullOrWhiteSpace(rel) ? "" : Path.GetFullPath(Path.Combine(mediaRoot, rel));
        return (rel.Replace('\\', '/'), abs, useUpscaled);
    }

    private static string SanitizeEdlReel(string raw)
    {
        var clean = EdlReelRegex().Replace(raw.ToUpperInvariant(), "");
        if (string.IsNullOrEmpty(clean)) return "AX";
        return clean.Length > 8 ? clean[..8] : clean;
    }

    private static string SanitizeLine(string raw)
        => raw.Replace("\r", " ", StringComparison.Ordinal).Replace("\n", " ", StringComparison.Ordinal).Trim();

    [GeneratedRegex("[^A-Z0-9_]")]
    private static partial Regex EdlReelRegex();
}
