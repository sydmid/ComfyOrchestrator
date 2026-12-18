using ComfyOrchestrator.Domain.Enums;

namespace ComfyOrchestrator.Domain.Entities;

public sealed class ReelDraft
{
    public Guid Id { get; set; }
    public Guid MaterialKitId { get; set; }
    public string Title { get; set; } = "";
    public double TargetDurationSec { get; set; } = 15.0;
    public double FarsiWordsPerSec { get; set; } = 2.6;
    public ReelDraftStatus Status { get; set; } = ReelDraftStatus.Draft;
    public string? OutputMp4Path { get; set; }
    public string? CueSheetJsonPath { get; set; }
    public string? ElevenLabsPromptPath { get; set; }
    public double? ActualDurationSec { get; set; }
    public string? ErrorMessage { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public MaterialKit? MaterialKit { get; set; }
    public List<ReelSlot> Slots { get; set; } = [];
}

public sealed class ReelSlot
{
    public Guid Id { get; set; }
    public Guid ReelDraftId { get; set; }
    public int OrderIndex { get; set; }
    public Guid OutputClipId { get; set; }
    public string ShotArchetype { get; set; } = "";
    public double TrimStartSec { get; set; }
    public double TrimEndSec { get; set; }
    public string? VisualCueOverride { get; set; }
    public int? SellingPointIndex { get; set; }

    public ReelDraft? ReelDraft { get; set; }
    public OutputClip? OutputClip { get; set; }
}

public sealed class ReelRecipeEntity
{
    public Guid Id { get; set; }
    public string Slug { get; set; } = "";
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public string StepsJson { get; set; } = "[]";
    public int SortOrder { get; set; }
    public bool IsSystem { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}
