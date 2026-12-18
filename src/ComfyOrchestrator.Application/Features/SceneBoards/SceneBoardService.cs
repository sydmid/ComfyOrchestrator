using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using ComfyOrchestrator.Application.Abstractions.Events;
using ComfyOrchestrator.Application.Abstractions.Persistence;
using ComfyOrchestrator.Application.Abstractions.Queue;
using ComfyOrchestrator.Application.Abstractions.Taxonomies;
using ComfyOrchestrator.Application.Common;
using ComfyOrchestrator.Application.Features.Assets;
using ComfyOrchestrator.Application.Features.Clips;
using ComfyOrchestrator.Application.Features.Templates;
using ComfyOrchestrator.Application.Options;
using ComfyOrchestrator.Domain.Entities;
using ComfyOrchestrator.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ComfyOrchestrator.Application.Features.SceneBoards;

public sealed partial class SceneBoardService(
    IStudioDbContext db,
    IQueueWakeupSignal wakeup,
    IStudioEventBus bus,
    IOptions<QueueOptions> queueOpts,
    ITaxonomyRegistry taxonomy,
    TimeProvider timeProvider)
{
    public async Task<IReadOnlyList<SceneBoardDto>> ListAsync(CancellationToken ct = default)
    {
        var boards = await db.SceneBoards.AsNoTracking()
            .OrderBy(b => b.SceneNumber).ThenByDescending(b => b.CreatedAt)
            .ToListAsync(ct);

        var boardIds = boards.Select(b => b.Id).ToList();

        var clipCounts = await db.OutputClips.AsNoTracking()
            .Where(c => c.DeletedAt == null && c.SceneBoardId != null && boardIds.Contains(c.SceneBoardId.Value))
            .GroupBy(c => new { BoardId = c.SceneBoardId!.Value, c.MediaType })
            .Select(g => new { g.Key.BoardId, g.Key.MediaType, Count = g.Count() })
            .ToListAsync(ct);

        var assetCounts = await db.Assets.AsNoTracking()
            .Where(a => a.DeletedAt == null && a.SceneBoardId != null && boardIds.Contains(a.SceneBoardId.Value))
            .GroupBy(a => a.SceneBoardId!.Value)
            .Select(g => new { BoardId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.BoardId, x => x.Count, ct);

        var lookbookCounts = await db.LookbookSubjects.AsNoTracking()
            .Where(l => l.SceneBoardId != null && boardIds.Contains(l.SceneBoardId.Value))
            .GroupBy(l => l.SceneBoardId!.Value)
            .Select(g => new { BoardId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.BoardId, x => x.Count, ct);

        return boards.Select(b =>
        {
            var imgCount = clipCounts.Where(x => x.BoardId == b.Id && x.MediaType == MediaType.Image).Sum(x => x.Count);
            var vidCount = clipCounts.Where(x => x.BoardId == b.Id && x.MediaType == MediaType.Video).Sum(x => x.Count);
            return ToBoardDto(b, imgCount + vidCount, imgCount, vidCount, assetCounts.GetValueOrDefault(b.Id), lookbookCounts.GetValueOrDefault(b.Id));
        }).ToList();
    }

    public async Task<Result<SceneBoardDto>> CreateAsync(UpsertSceneBoardRequest req, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(req.Title))
            return Result<SceneBoardDto>.Validation("Title is required.");

        var baseSlug = NormalizeSlug(string.IsNullOrWhiteSpace(req.Slug) ? $"{req.SceneNumber} {req.Title}" : req.Slug);
        if (await db.SceneBoards.AnyAsync(b => b.Slug == baseSlug, ct))
            return Result<SceneBoardDto>.Conflict($"Scene board with slug '{baseSlug}' already exists.");

        var now = timeProvider.GetUtcNow();
        var board = new SceneBoard
        {
            Id = Guid.CreateVersion7(),
            ProjectId = req.ProjectId ?? StudioDefaults.DefaultProjectId,
            Title = req.Title.Trim(),
            SceneNumber = string.IsNullOrWhiteSpace(req.SceneNumber) ? "SC01" : req.SceneNumber.Trim().ToUpperInvariant(),
            Slug = baseSlug,
            Synopsis = NullIfBlank(req.Synopsis),
            LocationNotes = NullIfBlank(req.LocationNotes),
            TimeOfDay = NullIfBlank(req.TimeOfDay),
            MoodPaletteNotes = NullIfBlank(req.MoodPaletteNotes),
            DefaultOutputProfile = string.IsNullOrWhiteSpace(req.DefaultOutputProfile) ? "16:9" : req.DefaultOutputProfile.Trim(),
            TargetFps = req.TargetFps is > 0 ? req.TargetFps.Value : 24.0,
            CreatedAt = now,
            UpdatedAt = now
        };

        db.SceneBoards.Add(board);
        await db.SaveChangesAsync(ct);
        return Result<SceneBoardDto>.Ok(ToBoardDto(board, 0, 0, 0, 0, 0));
    }

    public async Task<Result<SceneBoardDetailResponse>> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        var board = await db.SceneBoards.AsNoTracking().FirstOrDefaultAsync(b => b.Id == id, ct);
        if (board is null) return Result<SceneBoardDetailResponse>.NotFound("");

        var lookbooks = await db.LookbookSubjects.AsNoTracking()
            .Include(l => l.PrimaryReferenceAsset)
            .Where(l => l.SceneBoardId == id)
            .OrderBy(l => l.Kind).ThenBy(l => l.Name)
            .ToListAsync(ct);

        var assets = await db.Assets.AsNoTracking()
            .Where(a => a.DeletedAt == null && a.SceneBoardId == id)
            .OrderByDescending(a => a.CreatedAt)
            .ToListAsync(ct);

        var clips = await db.OutputClips.AsNoTracking()
            .Where(c => c.DeletedAt == null && c.SceneBoardId == id)
            .OrderByDescending(c => c.Id)
            .ToListAsync(ct);

        var imgCount = clips.Count(c => c.MediaType == MediaType.Image);
        var vidCount = clips.Count(c => c.MediaType == MediaType.Video);

        return Result<SceneBoardDetailResponse>.Ok(new SceneBoardDetailResponse(
            ToBoardDto(board, clips.Count, imgCount, vidCount, assets.Count, lookbooks.Count),
            lookbooks.Select(ToLookbookDto).ToList(),
            assets.Select(a => AssetService.ToDto(a, [])).ToList(),
            clips.Select(c => ClipService.ToDto(c, [])).ToList()));
    }

    public async Task<Result<SceneBoardDto>> UpdateAsync(Guid id, UpsertSceneBoardRequest req, CancellationToken ct = default)
    {
        var board = await db.SceneBoards.FirstOrDefaultAsync(b => b.Id == id, ct);
        if (board is null) return Result<SceneBoardDto>.NotFound("");
        if (string.IsNullOrWhiteSpace(req.Title))
            return Result<SceneBoardDto>.Validation("Title is required.");

        var newSlug = NormalizeSlug(string.IsNullOrWhiteSpace(req.Slug) ? $"{req.SceneNumber ?? board.SceneNumber} {req.Title}" : req.Slug);
        if (newSlug != board.Slug && await db.SceneBoards.AnyAsync(b => b.Slug == newSlug && b.Id != id, ct))
            return Result<SceneBoardDto>.Conflict($"Scene board with slug '{newSlug}' already exists.");

        board.Title = req.Title.Trim();
        if (!string.IsNullOrWhiteSpace(req.SceneNumber))
            board.SceneNumber = req.SceneNumber.Trim().ToUpperInvariant();
        board.Slug = newSlug;
        board.Synopsis = NullIfBlank(req.Synopsis);
        board.LocationNotes = NullIfBlank(req.LocationNotes);
        board.TimeOfDay = NullIfBlank(req.TimeOfDay);
        board.MoodPaletteNotes = NullIfBlank(req.MoodPaletteNotes);
        if (!string.IsNullOrWhiteSpace(req.DefaultOutputProfile))
            board.DefaultOutputProfile = req.DefaultOutputProfile.Trim();
        if (req.TargetFps is > 0)
            board.TargetFps = req.TargetFps.Value;
        board.UpdatedAt = timeProvider.GetUtcNow();

        await db.SaveChangesAsync(ct);

        var clips = await db.OutputClips.AsNoTracking().Where(c => c.DeletedAt == null && c.SceneBoardId == id).ToListAsync(ct);
        var assetCount = await db.Assets.AsNoTracking().CountAsync(a => a.DeletedAt == null && a.SceneBoardId == id, ct);
        var lookbookCount = await db.LookbookSubjects.AsNoTracking().CountAsync(l => l.SceneBoardId == id, ct);
        return Result<SceneBoardDto>.Ok(ToBoardDto(board, clips.Count, clips.Count(c => c.MediaType == MediaType.Image), clips.Count(c => c.MediaType == MediaType.Video), assetCount, lookbookCount));
    }

    public async Task<Result> DeleteAsync(Guid id, CancellationToken ct = default)
    {
        var board = await db.SceneBoards.FirstOrDefaultAsync(b => b.Id == id, ct);
        if (board is null) return Result.NotFound("");
        db.SceneBoards.Remove(board);
        await db.SaveChangesAsync(ct);
        return Result.Ok();
    }

    public async Task<IReadOnlyList<LookbookSubjectDto>> ListLookbooksAsync(Guid? sceneBoardId, CancellationToken ct = default)
    {
        var q = db.LookbookSubjects.AsNoTracking().Include(l => l.PrimaryReferenceAsset).AsQueryable();
        if (sceneBoardId.HasValue)
            q = q.Where(l => l.SceneBoardId == sceneBoardId.Value);
        var list = await q.OrderBy(l => l.Kind).ThenBy(l => l.Name).ToListAsync(ct);
        return list.Select(ToLookbookDto).ToList();
    }

    public async Task<Result<LookbookSubjectDto>> CreateLookbookAsync(Guid id, UpsertLookbookSubjectRequest req, CancellationToken ct = default)
    {
        var board = await db.SceneBoards.AsNoTracking().FirstOrDefaultAsync(b => b.Id == id, ct);
        if (board is null) return Result<LookbookSubjectDto>.NotFound("Scene board not found.");
        if (string.IsNullOrWhiteSpace(req.Name))
            return Result<LookbookSubjectDto>.Validation("Lookbook subject Name is required.");

        var kind = "Character";
        if (!string.IsNullOrWhiteSpace(req.Kind))
        {
            var parsed = taxonomy.ResolveCode(TaxonomyGroups.LookbookKind, req.Kind);
            if (parsed is null)
                return Result<LookbookSubjectDto>.Validation($"Invalid LookbookKind '{req.Kind}'.");
            kind = parsed;
        }

        if (req.PrimaryReferenceAssetId.HasValue)
        {
            var exists = await db.Assets.AnyAsync(a => a.Id == req.PrimaryReferenceAssetId.Value && a.DeletedAt == null, ct);
            if (!exists)
                return Result<LookbookSubjectDto>.Validation($"PrimaryReferenceAsset {req.PrimaryReferenceAssetId.Value} not found.");
        }

        var now = timeProvider.GetUtcNow();
        var subject = new LookbookSubject
        {
            Id = Guid.CreateVersion7(),
            ProjectId = board.ProjectId,
            SceneBoardId = id,
            Kind = kind,
            Name = req.Name.Trim(),
            Slug = NormalizeSlug(string.IsNullOrWhiteSpace(req.Slug) ? req.Name : req.Slug),
            PromptAnchorText = (req.PromptAnchorText ?? "").Trim(),
            Notes = NullIfBlank(req.Notes),
            PrimaryReferenceAssetId = req.PrimaryReferenceAssetId,
            CreatedAt = now,
            UpdatedAt = now
        };

        db.LookbookSubjects.Add(subject);
        await db.SaveChangesAsync(ct);

        var reloaded = await db.LookbookSubjects.AsNoTracking()
            .Include(l => l.PrimaryReferenceAsset)
            .FirstAsync(l => l.Id == subject.Id, ct);
        return Result<LookbookSubjectDto>.Ok(ToLookbookDto(reloaded));
    }

    public async Task<Result<LookbookSubjectDto>> UpdateLookbookAsync(Guid subjectId, UpsertLookbookSubjectRequest req, CancellationToken ct = default)
    {
        var subject = await db.LookbookSubjects.FirstOrDefaultAsync(l => l.Id == subjectId, ct);
        if (subject is null) return Result<LookbookSubjectDto>.NotFound("");
        if (string.IsNullOrWhiteSpace(req.Name))
            return Result<LookbookSubjectDto>.Validation("Lookbook subject Name is required.");

        if (!string.IsNullOrWhiteSpace(req.Kind))
        {
            var parsed = taxonomy.ResolveCode(TaxonomyGroups.LookbookKind, req.Kind);
            if (parsed is null)
                return Result<LookbookSubjectDto>.Validation($"Invalid LookbookKind '{req.Kind}'.");
            subject.Kind = parsed;
        }

        if (req.PrimaryReferenceAssetId.HasValue)
        {
            var exists = await db.Assets.AnyAsync(a => a.Id == req.PrimaryReferenceAssetId.Value && a.DeletedAt == null, ct);
            if (!exists)
                return Result<LookbookSubjectDto>.Validation($"PrimaryReferenceAsset {req.PrimaryReferenceAssetId.Value} not found.");
        }

        subject.Name = req.Name.Trim();
        subject.Slug = NormalizeSlug(string.IsNullOrWhiteSpace(req.Slug) ? req.Name : req.Slug);
        subject.PromptAnchorText = (req.PromptAnchorText ?? "").Trim();
        subject.Notes = NullIfBlank(req.Notes);
        subject.PrimaryReferenceAssetId = req.PrimaryReferenceAssetId;
        subject.UpdatedAt = timeProvider.GetUtcNow();

        await db.SaveChangesAsync(ct);

        var reloaded = await db.LookbookSubjects.AsNoTracking()
            .Include(l => l.PrimaryReferenceAsset)
            .FirstAsync(l => l.Id == subject.Id, ct);
        return Result<LookbookSubjectDto>.Ok(ToLookbookDto(reloaded));
    }

    public async Task<Result> DeleteLookbookAsync(Guid subjectId, CancellationToken ct = default)
    {
        var subject = await db.LookbookSubjects.FirstOrDefaultAsync(l => l.Id == subjectId, ct);
        if (subject is null) return Result.NotFound("");
        db.LookbookSubjects.Remove(subject);
        await db.SaveChangesAsync(ct);
        return Result.Ok();
    }

    public async Task<Result<EnqueueSceneExplorationResponse>> EnqueueExplorationAsync(
        Guid id,
        EnqueueSceneExplorationRequest req,
        CancellationToken ct = default)
    {
        var board = await db.SceneBoards.AsNoTracking().FirstOrDefaultAsync(b => b.Id == id, ct);
        if (board is null) return Result<EnqueueSceneExplorationResponse>.NotFound("Scene board not found.");

        var baseTpl = await db.WorkflowTemplates.AsNoTracking().FirstOrDefaultAsync(t => t.Id == req.WorkflowTemplateId, ct);
        if (baseTpl is null) return Result<EnqueueSceneExplorationResponse>.NotFound("Workflow template not found.");

        WorkflowTemplate? i2vTpl = null;
        if (req.I2vTemplateId.HasValue)
        {
            i2vTpl = await db.WorkflowTemplates.AsNoTracking().FirstOrDefaultAsync(t => t.Id == req.I2vTemplateId.Value, ct);
            if (i2vTpl is null) return Result<EnqueueSceneExplorationResponse>.NotFound("I2V template not found.");
        }

        LookbookSubject? lookbook = null;
        if (req.LookbookSubjectId.HasValue)
        {
            lookbook = await db.LookbookSubjects.AsNoTracking()
                .Include(l => l.PrimaryReferenceAsset)
                .FirstOrDefaultAsync(l => l.Id == req.LookbookSubjectId.Value, ct);
            if (lookbook is null) return Result<EnqueueSceneExplorationResponse>.NotFound("Lookbook subject not found.");
        }

        Asset? refAsset = null;
        if (req.UseLookbookReference)
        {
            if (lookbook?.PrimaryReferenceAsset is not null && lookbook.PrimaryReferenceAsset.DeletedAt is null)
            {
                refAsset = lookbook.PrimaryReferenceAsset;
            }
            else
            {
                refAsset = await db.Assets.AsNoTracking()
                    .Where(a => a.DeletedAt == null && a.SceneBoardId == id && a.MediaType == MediaType.Image)
                    .OrderByDescending(a => a.CreatedAt)
                    .FirstOrDefaultAsync(ct);
            }
        }

        var presetKeys = req.PresetKeys?.Where(k => !string.IsNullOrWhiteSpace(k)).Distinct(StringComparer.OrdinalIgnoreCase).ToList() ?? [];
        var presets = presetKeys.Count > 0
            ? await db.PromptPresets.AsNoTracking().Where(p => presetKeys.Contains(p.Key)).OrderBy(p => p.SortOrder).ToListAsync(ct)
            : [];

        var promptLines = (req.Prompts ?? [])
            .Select(p => p.Trim())
            .Where(p => p.Length > 0)
            .ToList();
        if (promptLines.Count == 0)
        {
            promptLines.Add(string.IsNullOrWhiteSpace(board.Synopsis) ? board.Title : board.Synopsis);
        }

        var seedsPerPrompt = Math.Clamp(req.SeedsPerPrompt, 1, 20);
        var totalDesired = promptLines.Count * seedsPerPrompt;
        if (totalDesired > queueOpts.Value.MaxBatchSize)
            return Result<EnqueueSceneExplorationResponse>.Validation($"Exploration expands to {totalDesired} jobs, exceeding MaxBatchSize ({queueOpts.Value.MaxBatchSize}).");

        var baseDesc = JsonSerializer.Deserialize<WorkflowTemplateDescriptor>(baseTpl.DescriptorJson, TemplateJsonOptions.Default)!;
        var i2vDesc = i2vTpl is not null
            ? JsonSerializer.Deserialize<WorkflowTemplateDescriptor>(i2vTpl.DescriptorJson, TemplateJsonOptions.Default)!
            : null;

        var useDedicatedI2v = i2vTpl is not null && refAsset is not null;
        var chosenTpl = useDedicatedI2v ? i2vTpl! : baseTpl;
        var chosenDesc = useDedicatedI2v ? i2vDesc! : baseDesc;
        var chosenWfJson = JsonNode.Parse(chosenTpl.WorkflowJson)!.AsObject();

        var mediaBinding = chosenDesc.Bindings.FirstOrDefault(b =>
            b.Type == "media" && (b.Media?.Accepts.Contains("Image", StringComparer.OrdinalIgnoreCase) ?? true));
        var bindRefAsset = refAsset is not null && mediaBinding is not null ? refAsset : null;

        var maxOrder = await db.Jobs.MaxAsync(j => (long?)j.QueueOrder, ct) ?? 0L;
        var now = timeProvider.GetUtcNow();
        var createdJobs = new List<Job>(totalDesired);
        var presetSuffix = presets.Count > 0 ? string.Join(", ", presets.Select(p => p.PromptFragment)) : "";
        var anchor = lookbook is not null && !string.IsNullOrWhiteSpace(lookbook.PromptAnchorText)
            ? lookbook.PromptAnchorText.Trim()
            : "";
        var shotCode = NullIfBlank(req.ShotCode) ?? board.SceneNumber;
        var aspect = NullIfBlank(req.AspectRatio) ?? board.DefaultOutputProfile;
        var presetKeysJson = presets.Count > 0 ? JsonSerializer.Serialize(presets.Select(p => p.Key).ToArray()) : null;

        foreach (var rawPrompt in promptLines)
        {
            var parts = new List<string>();
            if (!string.IsNullOrEmpty(anchor)) parts.Add(anchor);
            parts.Add(rawPrompt);
            if (!string.IsNullOrEmpty(presetSuffix)) parts.Add(presetSuffix);
            var fullPrompt = string.Join(", ", parts);

            for (var s = 0; s < seedsPerPrompt; s++)
            {
                var seed = Random.Shared.NextInt64(1, 9_007_199_254_740_991L);
                var paramDict = new Dictionary<string, JsonNode?>(StringComparer.Ordinal);
                if (chosenDesc.Bindings.Any(b => b.Name == "prompt"))
                    paramDict["prompt"] = JsonValue.Create(fullPrompt);
                if (chosenDesc.Bindings.Any(b => b.Type == "seed"))
                    paramDict["seed"] = JsonValue.Create(seed);

                var aspectBinding = chosenDesc.Bindings.FirstOrDefault(b => b.Name == "aspect_ratio");
                if (aspectBinding is not null &&
                    (aspectBinding.Constraints?.Values?.Any(v => v.ToString() == aspect) ?? true))
                {
                    paramDict["aspect_ratio"] = JsonValue.Create(aspect);
                }

                var mediaRefs = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
                if (bindRefAsset is not null && mediaBinding is not null)
                    mediaRefs[mediaBinding.Name] = [$"{bindRefAsset.Id:N}.png"];

                try
                {
                    TemplateBinder.Bind(chosenWfJson, chosenDesc, paramDict, mediaRefs);
                }
                catch (TemplateBindException ex)
                {
                    return Result<EnqueueSceneExplorationResponse>.Validation($"Template bind failed: {ex.Message}");
                }

                maxOrder += 1024L;
                var job = new Job
                {
                    Id = Guid.CreateVersion7(),
                    ProjectId = board.ProjectId,
                    TemplateId = chosenTpl.Id,
                    ParamsJson = JsonSerializer.Serialize(paramDict),
                    Label = $"{shotCode} · {(rawPrompt.Length > 36 ? rawPrompt[..36] + "…" : rawPrompt)}",
                    State = JobState.Pending,
                    QueueOrder = maxOrder,
                    MaxAttempts = queueOpts.Value.MaxAttempts,
                    SceneBoardId = board.Id,
                    LookbookSubjectId = lookbook?.Id,
                    ShotCode = shotCode,
                    VisualCueSummary = rawPrompt,
                    PresetKeysJson = presetKeysJson,
                    CreatedAt = now,
                    UpdatedAt = now
                };
                if (bindRefAsset is not null && mediaBinding is not null)
                {
                    job.Assets.Add(new JobAsset
                    {
                        JobId = job.Id,
                        Role = mediaBinding.Name,
                        Ordinal = 0,
                        AssetId = bindRefAsset.Id
                    });
                }
                createdJobs.Add(job);
            }
        }

        db.Jobs.AddRange(createdJobs);
        await db.SaveChangesAsync(ct);

        wakeup.Wake();
        foreach (var j in createdJobs)
        {
            await bus.PublishJobChangedAsync(new JobChangedEvent(
                bus.NextSeq(), j.Id, j.BatchId, j.State.ToString(), j.AttemptCount, null, null, j.QueueOrder), ct);
        }

        var i2vCount = bindRefAsset is not null ? createdJobs.Count : 0;
        var t2vCount = createdJobs.Count - i2vCount;

        return Result<EnqueueSceneExplorationResponse>.Ok(new EnqueueSceneExplorationResponse(
            createdJobs.Count,
            i2vCount,
            t2vCount,
            createdJobs.Select(j => j.Id).ToList()));
    }

    private static SceneBoardDto ToBoardDto(SceneBoard b, int totalClips, int imageCount, int videoCount, int assetCount, int lookbookCount) => new(
        b.Id,
        b.ProjectId,
        b.Title,
        b.SceneNumber,
        b.Slug,
        b.Synopsis,
        b.LocationNotes,
        b.TimeOfDay,
        b.MoodPaletteNotes,
        b.DefaultOutputProfile,
        b.TargetFps,
        b.CreatedAt,
        b.UpdatedAt,
        totalClips,
        imageCount,
        videoCount,
        assetCount,
        lookbookCount);

    private static LookbookSubjectDto ToLookbookDto(LookbookSubject l) => new(
        l.Id,
        l.ProjectId,
        l.SceneBoardId,
        l.Kind.ToString(),
        l.Name,
        l.Slug,
        l.PromptAnchorText,
        l.Notes,
        l.PrimaryReferenceAssetId,
        l.PrimaryReferenceAsset?.ThumbPath != null ? $"/api/assets/{l.PrimaryReferenceAssetId}/thumb" : null,
        l.CreatedAt,
        l.UpdatedAt);

    private static string? NullIfBlank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private string NormalizeSlug(string input)
    {
        var slug = SlugRegex().Replace(input.Trim().ToLowerInvariant(), "-").Trim('-');
        return string.IsNullOrWhiteSpace(slug) ? $"scene-{Guid.NewGuid():N}"[..16] : slug;
    }

    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex SlugRegex();
}
