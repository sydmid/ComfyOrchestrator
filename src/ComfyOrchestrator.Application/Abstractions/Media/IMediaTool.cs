namespace ComfyOrchestrator.Application.Abstractions.Media;

public sealed record MediaProbeResult(
    int Width,
    int Height,
    int DurationMs,
    double Fps,
    string VideoCodec,
    bool HasAudio,
    string? AudioCodec,
    int? AudioChannels,
    string RawJson);

public sealed record SequenceInputSpec(
    string FilePath,
    bool IsStillImage = false,
    double? StillDurationSec = null,
    double Fps = 24.0);

public interface IMediaTool
{
    Task<MediaProbeResult> ProbeAsync(string filePath, CancellationToken ct = default);
    Task ExtractPosterAsync(string videoPath, double atSeconds, string outJpgPath, CancellationToken ct = default);
    Task ExtractImageThumbAsync(string imagePath, string outJpgPath, CancellationToken ct = default);
    Task ExtractFrameAsync(string videoPath, int atMs, string outPngPath, CancellationToken ct = default);
    Task TrimVideoAsync(string videoPath, int startMs, int endMs, string outMp4Path, bool stripAudio = false, CancellationToken ct = default);
    Task AssembleFilterComplexAsync(
        IReadOnlyList<string> inputPaths,
        string filterComplex,
        string outputPath,
        TimeSpan timeout,
        CancellationToken ct = default);
    Task AssembleSequenceFilterComplexAsync(
        IReadOnlyList<SequenceInputSpec> inputs,
        string filterComplex,
        string outputPath,
        TimeSpan timeout,
        CancellationToken ct = default);
}
