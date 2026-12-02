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
    public int JobTimeoutSeconds { get; set; } = 1800;
    public int AutoPauseAfterConsecutiveFailures { get; set; } = 3;
    public int MaxBatchSize { get; set; } = 500;
    public int PollIntervalMs { get; set; } = 5000;
    public int IdleWakeMs { get; set; } = 5000;
    public int SubmitRetryDelayMs { get; set; } = 1000;
    public int ProgressThrottleMs { get; set; } = 250;
}

public sealed class SecurityOptions
{
    public const string SectionName = "Security";

    public string? ApiKey { get; set; }
}
