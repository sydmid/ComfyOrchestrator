using ComfyOrchestrator.Domain.Enums;

namespace ComfyOrchestrator.Domain.Entities;

public sealed class Batch
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    public string Name { get; set; } = "";
    public Guid TemplateId { get; set; }
    public string MatrixJson { get; set; } = "";
    public int JobCount { get; set; }
    public DateTimeOffset CreatedAt { get; set; }

    public Project? Project { get; set; }
    public WorkflowTemplate? Template { get; set; }
}

public sealed class Job
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    public Guid? BatchId { get; set; }
    public Guid TemplateId { get; set; }
    public string ParamsJson { get; set; } = "{}";
    public string? Label { get; set; }
    public JobState State { get; set; } = JobState.Pending;
    public long QueueOrder { get; set; }
    public int AttemptCount { get; set; }
    public int MaxAttempts { get; set; } = 3;
    public bool CancelRequested { get; set; }
    public Guid? ParentClipId { get; set; }
    public FailureKind? FailureKind { get; set; }
    public string? LastError { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public DateTimeOffset? StartedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public Guid? MaterialKitId { get; set; }
    public string? ShotArchetype { get; set; }
    public string? VisualCueSummary { get; set; }
    public string? UpscaledFilePath { get; set; }
    public int? UpscaledWidth { get; set; }
    public int? UpscaledHeight { get; set; }
    public ClipUpscaleStatus UpscaleStatus { get; set; } = ClipUpscaleStatus.None;
    public Guid? UpscaleJobId { get; set; }
    public Guid? SourceClipIdForUpscale { get; set; }
    public string? PresetKeysJson { get; set; }
    public string? CameraMetaJson { get; set; }
    public Guid? SceneBoardId { get; set; }
    public Guid? LookbookSubjectId { get; set; }
    public string? LookbookSubjectIdsJson { get; set; }
    public string? ShotCode { get; set; }

    public Project? Project { get; set; }
    public Batch? Batch { get; set; }
    public WorkflowTemplate? Template { get; set; }
    public OutputClip? ParentClip { get; set; }
    public MaterialKit? MaterialKit { get; set; }
    public List<JobAsset> Assets { get; set; } = [];
    public List<JobRun> Runs { get; set; } = [];
}

public sealed class JobAsset
{
    public Guid JobId { get; set; }
    public string Role { get; set; } = "";
    public int Ordinal { get; set; }
    public Guid AssetId { get; set; }

    public Job? Job { get; set; }
    public Asset? Asset { get; set; }
}

public sealed class JobRun
{
    public Guid Id { get; set; }
    public Guid JobId { get; set; }
    public int AttemptNo { get; set; }
    public string ServerKey { get; set; } = "";
    public string ClientId { get; set; } = "";
    public string PromptId { get; set; } = "";
    public JobRunState State { get; set; }
    public string ResolvedWorkflowJson { get; set; } = "";
    public DateTimeOffset? SubmittedAt { get; set; }
    public DateTimeOffset? StartedAt { get; set; }
    public DateTimeOffset? FinishedAt { get; set; }
    public long? QueueWaitMs { get; set; }
    public long? ExecMs { get; set; }
    public long? PeakVramBytes { get; set; }
    public string? NodeErrorsJson { get; set; }
    public string? ErrorType { get; set; }
    public string? ErrorMessage { get; set; }
    public string? TracebackTrunc { get; set; }
    public string? HistoryJson { get; set; }
    public string? ComfyVersion { get; set; }
    public bool FreeCalled { get; set; }

    public Job? Job { get; set; }
}
