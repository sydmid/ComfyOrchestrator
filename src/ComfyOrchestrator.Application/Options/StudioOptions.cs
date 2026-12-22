namespace ComfyOrchestrator.Application.Options;

public sealed class DatabaseOptions
{
    public const string SectionName = "Database";

    public string Provider { get; set; } = "Sqlite";
    public string ConnectionString { get; set; } = "";
}

public sealed class StorageOptions
{
    public const string SectionName = "Storage";

    public string Provider { get; set; } = "Local";
    public string MediaRoot { get; set; } = "./.data";
    public string? LocalCacheRoot { get; set; }
    public S3StorageOptions S3 { get; set; } = new();
}

public sealed class S3StorageOptions
{
    public string ServiceURL { get; set; } = "http://127.0.0.1:8333";
    public string Bucket { get; set; } = "comfy-orchestrator";
    public string AccessKey { get; set; } = "";
    public string SecretKey { get; set; } = "";
    public string Region { get; set; } = "us-east-1";
    public bool ForcePathStyle { get; set; } = true;
    public bool UseHttp { get; set; } = true;
    public bool AutoCreateBucket { get; set; } = true;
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

    public bool WorkerEnabled { get; set; } = true;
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
