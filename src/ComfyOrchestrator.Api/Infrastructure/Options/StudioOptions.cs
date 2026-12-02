namespace ComfyOrchestrator.Api.Infrastructure.Options;

public sealed class StorageOptions
{
    public const string SectionName = "Storage";

    public string MediaRoot { get; set; } = "./.data";
}

public sealed class MediaOptions
{
    public const string SectionName = "Media";

    public string FfmpegPath { get; set; } = "ffmpeg";
    public string FfprobePath { get; set; } = "ffprobe";
}

public sealed class QueueOptions
{
    public const string SectionName = "Queue";

    public int MaxOomRetries { get; set; } = 1;
    public int MaxAttempts { get; set; } = 3;
    public int JobTimeoutMinutes { get; set; } = 30;
    public int AutoPauseAfterConsecutiveFailures { get; set; } = 3;
    public int MaxBatchSize { get; set; } = 500;
}

public sealed class SecurityOptions
{
    public const string SectionName = "Security";

    public string? ApiKey { get; set; }
}
