using ComfyOrchestrator.Domain.Enums;

namespace ComfyOrchestrator.Domain.Entities;

public sealed class PipelineGraph
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    public string Name { get; set; } = "";
    public string? Description { get; set; }
    public PipelineScope Scope { get; set; } = PipelineScope.Generic;
    public Guid? SceneBoardId { get; set; }
    public Guid? MaterialKitId { get; set; }
    public Guid? ReelDraftId { get; set; }
    public Guid? FilmSequenceId { get; set; }
    public bool IsStarterPreset { get; set; }
    public int SchemaVersion { get; set; } = 1;
    public string GraphJson { get; set; } = "{}";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }

    public Project? Project { get; set; }
    public SceneBoard? SceneBoard { get; set; }
    public MaterialKit? MaterialKit { get; set; }
    public ReelDraft? ReelDraft { get; set; }
    public FilmSequence? FilmSequence { get; set; }
    public List<PipelineRun> Runs { get; set; } = [];
}

public sealed class PipelineRun
{
    public Guid Id { get; set; }
    public Guid PipelineGraphId { get; set; }
    public Guid ProjectId { get; set; }
    public Guid? BatchId { get; set; }
    public PipelineRunMode Mode { get; set; } = PipelineRunMode.Full;
    public string? TargetNodeId { get; set; }
    public PipelineRunStatus Status { get; set; } = PipelineRunStatus.Queued;
    public string GraphSnapshotJson { get; set; } = "{}";
    public string? ErrorSummary { get; set; }
    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }

    public PipelineGraph? PipelineGraph { get; set; }
    public Project? Project { get; set; }
    public Batch? Batch { get; set; }
    public List<PipelineNodeRun> NodeRuns { get; set; } = [];
}

public sealed class PipelineNodeRun
{
    public Guid Id { get; set; }
    public Guid PipelineRunId { get; set; }
    public string NodeId { get; set; } = "";
    public string NodeType { get; set; } = "";
    public Guid? TemplateId { get; set; }
    public string? TemplateSha256 { get; set; }
    public string InputHash { get; set; } = "";
    public PipelineNodeStatus Status { get; set; } = PipelineNodeStatus.Pending;
    public Guid? JobId { get; set; }
    public Guid? OutputAssetId { get; set; }
    public Guid? OutputClipId { get; set; }
    public string OutputsJson { get; set; } = "{}";
    public double ProgressPct { get; set; }
    public string? ErrorMessage { get; set; }
    public DateTimeOffset? StartedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }

    public PipelineRun? PipelineRun { get; set; }
    public WorkflowTemplate? Template { get; set; }
    public Job? Job { get; set; }
    public Asset? OutputAsset { get; set; }
    public OutputClip? OutputClip { get; set; }
}
