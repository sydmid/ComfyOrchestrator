using ComfyOrchestrator.Domain.Enums;

namespace ComfyOrchestrator.Domain.Entities;

public sealed class FilmSequence
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    public Guid? SceneBoardId { get; set; }
    public string Title { get; set; } = "";
    public string OutputProfile { get; set; } = "16:9";
    public SequenceScaleMode ScaleMode { get; set; } = SequenceScaleMode.FitLetterbox;
    public double TargetFps { get; set; } = 24.0;
    public bool BurnInSlate { get; set; } = true;
    public bool PreferUpscaled { get; set; } = true;
    public FilmSequenceStatus Status { get; set; } = FilmSequenceStatus.Draft;
    public string? OutputMp4Path { get; set; }
    public double? ActualDurationSec { get; set; }
    public string? ErrorMessage { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public Project? Project { get; set; }
    public SceneBoard? SceneBoard { get; set; }
    public List<FilmSequenceShot> Shots { get; set; } = [];
}

public sealed class FilmSequenceShot
{
    public Guid Id { get; set; }
    public Guid FilmSequenceId { get; set; }
    public int OrderIndex { get; set; }
    public Guid OutputClipId { get; set; }
    public string? ShotCode { get; set; }
    public string? DirectorNote { get; set; }
    public double TrimStartSec { get; set; }
    public double TrimEndSec { get; set; }
    public double HoldDurationSec { get; set; } = 2.0;
    public DateTimeOffset CreatedAt { get; set; }

    public FilmSequence? FilmSequence { get; set; }
    public OutputClip? OutputClip { get; set; }
}
