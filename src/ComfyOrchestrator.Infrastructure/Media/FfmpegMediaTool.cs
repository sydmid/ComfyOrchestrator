using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using ComfyOrchestrator.Application.Abstractions.Media;
using ComfyOrchestrator.Application.Options;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace ComfyOrchestrator.Infrastructure.Media;

public sealed class FfmpegMediaTool(
    IOptionsMonitor<MediaOptions> mediaOptions,
    IHostEnvironment env) : IMediaTool
{
    public async Task<MediaProbeResult> ProbeAsync(string filePath, CancellationToken ct = default)
    {
        var ffprobe = ResolveTool(mediaOptions.CurrentValue.FfprobePath);
        var args = $"-v error -show_format -show_streams -of json \"{filePath}\"";
        var (code, stdout, stderr) = await RunProcessAsync(ffprobe, args, ct);
        if (code != 0)
            throw new InvalidOperationException($"ffprobe failed ({code}): {stderr}");

        var root = JsonNode.Parse(stdout)?.AsObject()
            ?? throw new InvalidOperationException("Invalid ffprobe JSON output.");

        var streams = root["streams"] as JsonArray ?? new JsonArray();
        JsonObject? videoStream = null;
        JsonObject? audioStream = null;

        foreach (var s in streams.OfType<JsonObject>())
        {
            var type = s["codec_type"]?.GetValue<string>();
            if (type == "video" && videoStream is null) videoStream = s;
            else if (type == "audio" && audioStream is null) audioStream = s;
        }

        var width = videoStream?["width"]?.GetValue<int>() ?? 0;
        var height = videoStream?["height"]?.GetValue<int>() ?? 0;
        var vCodec = videoStream?["codec_name"]?.GetValue<string>() ?? "";
        var fps = ParseFps(videoStream?["avg_frame_rate"]?.GetValue<string>() ?? videoStream?["r_frame_rate"]?.GetValue<string>());

        var durationSec = 0.0;
        var durStr = root["format"]?["duration"]?.GetValue<string>() ?? videoStream?["duration"]?.GetValue<string>();
        if (double.TryParse(durStr, System.Globalization.CultureInfo.InvariantCulture, out var parsedDur))
            durationSec = parsedDur;

        var hasAudio = audioStream is not null;
        var aCodec = audioStream?["codec_name"]?.GetValue<string>();
        var aChannels = audioStream?["channels"]?.GetValue<int>();

        return new MediaProbeResult(
            Width: width,
            Height: height,
            DurationMs: (int)Math.Round(durationSec * 1000.0),
            Fps: fps,
            VideoCodec: vCodec,
            HasAudio: hasAudio,
            AudioCodec: aCodec,
            AudioChannels: aChannels,
            RawJson: stdout);
    }

    public async Task ExtractPosterAsync(string videoPath, double atSeconds, string outJpgPath, CancellationToken ct = default)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(outJpgPath)!);
        var ffmpeg = ResolveTool(mediaOptions.CurrentValue.FfmpegPath);
        var ss = atSeconds.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
        var args = $"-y -ss {ss} -i \"{videoPath}\" -frames:v 1 -vf scale=-2:640 -q:v 3 \"{outJpgPath}\"";
        var (code, _, stderr) = await RunProcessAsync(ffmpeg, args, ct);
        if (code != 0 || !File.Exists(outJpgPath))
            throw new InvalidOperationException($"ffmpeg poster failed ({code}): {stderr}");
    }

    public async Task ExtractImageThumbAsync(string imagePath, string outJpgPath, CancellationToken ct = default)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(outJpgPath)!);
        var ffmpeg = ResolveTool(mediaOptions.CurrentValue.FfmpegPath);
        var args = $"-y -i \"{imagePath}\" -frames:v 1 -vf scale=-2:480 -q:v 3 \"{outJpgPath}\"";
        var (code, _, stderr) = await RunProcessAsync(ffmpeg, args, ct);
        if (code != 0 || !File.Exists(outJpgPath))
            throw new InvalidOperationException($"ffmpeg image thumb failed ({code}): {stderr}");
    }

    public async Task ExtractFrameAsync(string videoPath, int atMs, string outPngPath, CancellationToken ct = default)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(outPngPath)!);
        var ffmpeg = ResolveTool(mediaOptions.CurrentValue.FfmpegPath);
        var ss = (atMs / 1000.0).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
        var args = $"-y -ss {ss} -i \"{videoPath}\" -frames:v 1 \"{outPngPath}\"";
        var (code, _, stderr) = await RunProcessAsync(ffmpeg, args, ct);
        if (code != 0 || !File.Exists(outPngPath))
            throw new InvalidOperationException($"ffmpeg frame extract failed ({code}): {stderr}");
    }

    public async Task TrimVideoAsync(string videoPath, int startMs, int endMs, string outMp4Path, bool stripAudio = false, CancellationToken ct = default)
    {
        if (startMs < 0 || endMs <= startMs)
            throw new ArgumentOutOfRangeException(nameof(endMs), $"Invalid trim range [{startMs}ms, {endMs}ms].");

        Directory.CreateDirectory(Path.GetDirectoryName(outMp4Path)!);
        var ffmpeg = ResolveTool(mediaOptions.CurrentValue.FfmpegPath);
        var ss = (startMs / 1000.0).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
        var to = (endMs / 1000.0).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);

        var argList = new List<string>
        {
            "-y",
            "-ss", ss,
            "-to", to,
            "-i", videoPath,
            "-c:v", "libx264",
            "-preset", "fast",
            "-crf", "18",
            "-pix_fmt", "yuv420p"
        };
        if (stripAudio)
            argList.Add("-an");
        else
        {
            argList.Add("-c:a");
            argList.Add("aac");
        }
        argList.Add("-movflags");
        argList.Add("+faststart");
        argList.Add(outMp4Path);

        var (code, _, stderr) = await RunProcessAsync(ffmpeg, argList, ct);
        if (code != 0 || !File.Exists(outMp4Path))
            throw new InvalidOperationException($"ffmpeg trim failed ({code}): {stderr}");
    }

    public Task AssembleFilterComplexAsync(
        IReadOnlyList<string> inputPaths,
        string filterComplex,
        string outputPath,
        TimeSpan timeout,
        CancellationToken ct = default)
        => AssembleSequenceFilterComplexAsync(
            inputPaths.Select(p => new SequenceInputSpec(p)).ToList(),
            filterComplex,
            outputPath,
            timeout,
            ct);

    public async Task AssembleSequenceFilterComplexAsync(
        IReadOnlyList<SequenceInputSpec> inputs,
        string filterComplex,
        string outputPath,
        TimeSpan timeout,
        CancellationToken ct = default)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(outputPath)!);
        var ffmpeg = ResolveTool(mediaOptions.CurrentValue.FfmpegPath);

        var argList = new List<string> { "-y" };
        foreach (var spec in inputs)
        {
            if (spec.IsStillImage)
            {
                var dur = Math.Max(0.1, spec.StillDurationSec ?? 2.0).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
                var fps = Math.Max(1.0, spec.Fps).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
                argList.Add("-loop");
                argList.Add("1");
                argList.Add("-framerate");
                argList.Add(fps);
                argList.Add("-t");
                argList.Add(dur);
                argList.Add("-i");
                argList.Add(spec.FilePath);
            }
            else
            {
                argList.Add("-i");
                argList.Add(spec.FilePath);
            }
        }

        argList.Add("-filter_complex");
        argList.Add(filterComplex);
        argList.Add("-map");
        argList.Add("[outv]");
        argList.Add("-an");
        argList.Add("-c:v");
        argList.Add("libx264");
        argList.Add("-preset");
        argList.Add("fast");
        argList.Add("-crf");
        argList.Add("18");
        argList.Add("-pix_fmt");
        argList.Add("yuv420p");
        argList.Add("-movflags");
        argList.Add("+faststart");
        argList.Add(outputPath);

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutCts.CancelAfter(timeout);

        var (code, _, stderr) = await RunProcessAsync(ffmpeg, argList, timeoutCts.Token);
        if (code != 0 || !File.Exists(outputPath))
            throw new InvalidOperationException($"ffmpeg sequence assembly failed ({code}): {stderr}");
    }

    private string ResolveTool(string configured)
    {
        if (Path.IsPathRooted(configured) && File.Exists(configured))
            return configured;

        var candidate = Path.GetFullPath(Path.Combine(env.ContentRootPath, configured));
        if (File.Exists(candidate))
            return candidate;

        // Walk up to find repo-root tools/ffmpeg/*.exe when running from bin/Debug/net10.0
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var probe = Path.Combine(dir.FullName, configured);
            if (File.Exists(probe))
                return probe;
            dir = dir.Parent;
        }

        // If a relative path (e.g. tools/ffmpeg/ffmpeg.exe) wasn't found, fall back to bare executable name on PATH
        var fileName = Path.GetFileName(configured);
        if (!OperatingSystem.IsWindows() && fileName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            fileName = Path.GetFileNameWithoutExtension(fileName);
        return fileName;
    }

    private static double ParseFps(string? frac)
    {
        if (string.IsNullOrWhiteSpace(frac)) return 0;
        var parts = frac.Split('/');
        if (parts.Length == 2 &&
            double.TryParse(parts[0], System.Globalization.CultureInfo.InvariantCulture, out var num) &&
            double.TryParse(parts[1], System.Globalization.CultureInfo.InvariantCulture, out var den) &&
            den > 0)
        {
            return Math.Round(num / den, 3);
        }
        return double.TryParse(frac, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : 0;
    }

    private static Task<(int ExitCode, string StdOut, string StdErr)> RunProcessAsync(
        string fileName,
        string arguments,
        CancellationToken ct)
    {
        var psi = new ProcessStartInfo
        {
            FileName = fileName,
            Arguments = arguments,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        return RunProcessCoreAsync(psi, ct);
    }

    private static Task<(int ExitCode, string StdOut, string StdErr)> RunProcessAsync(
        string fileName,
        IReadOnlyList<string> argumentList,
        CancellationToken ct)
    {
        var psi = new ProcessStartInfo
        {
            FileName = fileName,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        foreach (var arg in argumentList)
            psi.ArgumentList.Add(arg);
        return RunProcessCoreAsync(psi, ct);
    }

    private static async Task<(int ExitCode, string StdOut, string StdErr)> RunProcessCoreAsync(
        ProcessStartInfo psi,
        CancellationToken ct)
    {
        using var proc = new Process { StartInfo = psi };

        proc.Start();
        var stdoutTask = proc.StandardOutput.ReadToEndAsync(ct);
        var stderrTask = proc.StandardError.ReadToEndAsync(ct);
        await proc.WaitForExitAsync(ct);
        return (proc.ExitCode, await stdoutTask, await stderrTask);
    }
}
