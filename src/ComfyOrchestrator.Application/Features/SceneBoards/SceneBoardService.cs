using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using ComfyOrchestrator.Application.Abstractions.Events;
using ComfyOrchestrator.Application.Abstractions.Media;
using ComfyOrchestrator.Application.Abstractions.Persistence;
using ComfyOrchestrator.Application.Abstractions.Queue;
using ComfyOrchestrator.Application.Abstractions.Storage;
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
    IMediaTool mediaTool,
    IBlobStorage blobStorage,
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

        var defaultSeeds = Math.Clamp(req.SeedsPerPrompt, 1, 20);
        var defaultPresetKeys = req.PresetKeys?.Where(k => !string.IsNullOrWhiteSpace(k)).Distinct(StringComparer.OrdinalIgnoreCase).ToList() ?? [];
        var defaultLookbookIds = req.LookbookSubjectId.HasValue ? new List<Guid> { req.LookbookSubjectId.Value } : new List<Guid>();
        var startNum = Math.Max(1, req.StartShotNumber);
        var stepNum = Math.Max(1, req.ShotStep);
        var baseShotPrefix = NullIfBlank(req.ShotCode) ?? board.SceneNumber;

        var resolvedBeats = new List<(string ShotCode, string RawPrompt, List<Guid> LookbookIds, List<string> PresetKeys, int Seeds, Guid? ExplicitRefAssetId)>();

        if (req.Beats is { Count: > 0 })
        {
            for (var idx = 0; idx < req.Beats.Count; idx++)
            {
                var b = req.Beats[idx];
                var prompt = (b.Prompt ?? "").Trim();
                if (prompt.Length == 0)
                    prompt = string.IsNullOrWhiteSpace(board.Synopsis) ? board.Title : board.Synopsis!;

                var beatShot = NullIfBlank(b.ShotCode)
                    ?? (req.AutoIncrementShotCodes || req.Beats.Count > 1
                        ? $"{board.SceneNumber}_{startNum + idx * stepNum:D3}"
                        : baseShotPrefix);
                var lbIds = b.LookbookSubjectIds is { Count: > 0 }
                    ? b.LookbookSubjectIds.Distinct().ToList()
                    : defaultLookbookIds;
                var pKeys = b.PresetKeys is not null
                    ? b.PresetKeys.Where(k => !string.IsNullOrWhiteSpace(k)).Distinct(StringComparer.OrdinalIgnoreCase).ToList()
                    : defaultPresetKeys;
                var seeds = Math.Clamp(b.SeedsPerBeat ?? defaultSeeds, 1, 20);
                resolvedBeats.Add((beatShot, prompt, lbIds, pKeys, seeds, b.ReferenceAssetId));
            }
        }
        else
        {
            var promptLines = (req.Prompts ?? [])
                .Select(p => p.Trim())
                .Where(p => p.Length > 0)
                .ToList();
            if (promptLines.Count == 0)
                promptLines.Add(string.IsNullOrWhiteSpace(board.Synopsis) ? board.Title : board.Synopsis!);

            for (var idx = 0; idx < promptLines.Count; idx++)
            {
                var beatShot = req.AutoIncrementShotCodes
                    ? $"{board.SceneNumber}_{startNum + idx * stepNum:D3}"
                    : baseShotPrefix;
                resolvedBeats.Add((beatShot, promptLines[idx], defaultLookbookIds, defaultPresetKeys, defaultSeeds, null));
            }
        }

        var totalDesired = resolvedBeats.Sum(b => b.Seeds);
        if (totalDesired > queueOpts.Value.MaxBatchSize)
            return Result<EnqueueSceneExplorationResponse>.Validation($"Exploration expands to {totalDesired} jobs, exceeding MaxBatchSize ({queueOpts.Value.MaxBatchSize}).");

        // Preload all referenced lookbooks, presets, and assets in batch
        var allLbIds = resolvedBeats.SelectMany(b => b.LookbookIds).Distinct().ToList();
        var lookbooksById = allLbIds.Count > 0
            ? await db.LookbookSubjects.AsNoTracking()
                .Include(l => l.PrimaryReferenceAsset)
                .Where(l => allLbIds.Contains(l.Id))
                .ToDictionaryAsync(l => l.Id, ct)
            : new Dictionary<Guid, LookbookSubject>();

        foreach (var lbid in allLbIds)
        {
            if (!lookbooksById.ContainsKey(lbid))
                return Result<EnqueueSceneExplorationResponse>.NotFound($"Lookbook subject {lbid} not found.");
        }

        var allExplicitAssetIds = resolvedBeats.Where(b => b.ExplicitRefAssetId.HasValue).Select(b => b.ExplicitRefAssetId!.Value).Distinct().ToList();
        var explicitAssetsById = allExplicitAssetIds.Count > 0
            ? await db.Assets.AsNoTracking()
                .Where(a => allExplicitAssetIds.Contains(a.Id) && a.DeletedAt == null)
                .ToDictionaryAsync(a => a.Id, ct)
            : new Dictionary<Guid, Asset>();

        foreach (var aid in allExplicitAssetIds)
        {
            if (!explicitAssetsById.ContainsKey(aid))
                return Result<EnqueueSceneExplorationResponse>.Validation($"Reference asset {aid} not found.");
        }

        var fallbackBoardRefAsset = req.UseLookbookReference
            ? await db.Assets.AsNoTracking()
                .Where(a => a.DeletedAt == null && a.SceneBoardId == id && a.MediaType == MediaType.Image)
                .OrderByDescending(a => a.CreatedAt)
                .FirstOrDefaultAsync(ct)
            : null;

        var allPresetKeys = resolvedBeats.SelectMany(b => b.PresetKeys).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var presetsByKey = allPresetKeys.Count > 0
            ? (await db.PromptPresets.AsNoTracking().Where(p => allPresetKeys.Contains(p.Key)).OrderBy(p => p.SortOrder).ToListAsync(ct))
                .ToDictionary(p => p.Key, StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, PromptPreset>(StringComparer.OrdinalIgnoreCase);

        var baseDesc = JsonSerializer.Deserialize<WorkflowTemplateDescriptor>(baseTpl.DescriptorJson, TemplateJsonOptions.Default)!;
        var baseWfJson = JsonNode.Parse(baseTpl.WorkflowJson)!.AsObject();
        var i2vDesc = i2vTpl is not null
            ? JsonSerializer.Deserialize<WorkflowTemplateDescriptor>(i2vTpl.DescriptorJson, TemplateJsonOptions.Default)!
            : null;
        var i2vWfJson = i2vTpl is not null
            ? JsonNode.Parse(i2vTpl.WorkflowJson)!.AsObject()
            : null;

        var maxOrder = await db.Jobs.MaxAsync(j => (long?)j.QueueOrder, ct) ?? 0L;
        var now = timeProvider.GetUtcNow();
        var createdJobs = new List<Job>(totalDesired);
        var i2vCount = 0;
        var aspect = NullIfBlank(req.AspectRatio) ?? board.DefaultOutputProfile;

        foreach (var beat in resolvedBeats)
        {
            var beatLookbooks = beat.LookbookIds
                .Where(lookbooksById.ContainsKey)
                .Select(lid => lookbooksById[lid])
                .ToList();

            Asset? refAsset = null;
            if (beat.ExplicitRefAssetId.HasValue && explicitAssetsById.TryGetValue(beat.ExplicitRefAssetId.Value, out var explicitAsset))
            {
                refAsset = explicitAsset;
            }
            else if (req.UseLookbookReference)
            {
                refAsset = beatLookbooks
                    .Select(l => l.PrimaryReferenceAsset)
                    .FirstOrDefault(a => a is not null && a.DeletedAt is null)
                    ?? fallbackBoardRefAsset;
            }

            var useDedicatedI2v = i2vTpl is not null && refAsset is not null;
            var chosenTpl = useDedicatedI2v ? i2vTpl! : baseTpl;
            var chosenDesc = useDedicatedI2v ? i2vDesc! : baseDesc;
            var chosenWfJson = useDedicatedI2v ? i2vWfJson! : baseWfJson;

            var mediaBinding = chosenDesc.Bindings.FirstOrDefault(b =>
                b.Type == "media" && (b.Media?.Accepts.Contains("Image", StringComparer.OrdinalIgnoreCase) ?? true));
            var bindRefAsset = refAsset is not null && mediaBinding is not null ? refAsset : null;

            var anchors = beatLookbooks
                .Where(l => !string.IsNullOrWhiteSpace(l.PromptAnchorText))
                .Select(l => l.PromptAnchorText.Trim())
                .ToList();
            var matchedPresets = beat.PresetKeys
                .Where(presetsByKey.ContainsKey)
                .Select(k => presetsByKey[k])
                .ToList();

            var parts = new List<string>();
            parts.AddRange(anchors);
            parts.Add(beat.RawPrompt);
            if (matchedPresets.Count > 0)
                parts.AddRange(matchedPresets.Select(p => p.PromptFragment));
            var fullPrompt = string.Join(", ", parts);

            var presetKeysJson = matchedPresets.Count > 0
                ? JsonSerializer.Serialize(matchedPresets.Select(p => p.Key).ToArray())
                : null;
            var primaryLbId = beatLookbooks.FirstOrDefault()?.Id;
            var lbIdsJson = beatLookbooks.Count > 0
                ? JsonSerializer.Serialize(beatLookbooks.Select(l => l.Id).ToArray())
                : null;

            for (var s = 0; s < beat.Seeds; s++)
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
                    Label = $"{beat.ShotCode} · {(beat.RawPrompt.Length > 36 ? beat.RawPrompt[..36] + "…" : beat.RawPrompt)}",
                    State = JobState.Pending,
                    QueueOrder = maxOrder,
                    MaxAttempts = queueOpts.Value.MaxAttempts,
                    SceneBoardId = board.Id,
                    LookbookSubjectId = primaryLbId,
                    LookbookSubjectIdsJson = lbIdsJson,
                    ShotCode = beat.ShotCode,
                    VisualCueSummary = beat.RawPrompt,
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
                    i2vCount++;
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
                bus.NextSeq(), j.Id, j.BatchId, j.State.ToString(), j.AttemptCount,
                null, null, j.QueueOrder, j.SceneBoardId, j.ShotCode, j.Label), ct);
        }

        var t2vCount = createdJobs.Count - i2vCount;

        return Result<EnqueueSceneExplorationResponse>.Ok(new EnqueueSceneExplorationResponse(
            createdJobs.Count,
            i2vCount,
            t2vCount,
            createdJobs.Select(j => j.Id).ToList()));
    }

    public async Task<Result<ClipDto>> ImportExternalTakeAsync(
        Guid id,
        Stream content,
        string originalFileName,
        ImportExternalTakeMetadata meta,
        CancellationToken ct = default)
    {
        var board = await db.SceneBoards.AsNoTracking().FirstOrDefaultAsync(b => b.Id == id, ct);
        if (board is null) return Result<ClipDto>.NotFound("Scene board not found.");

        if (string.IsNullOrWhiteSpace(originalFileName))
            return Result<ClipDto>.Validation("File name is required.");

        var ext = Path.GetExtension(originalFileName).ToLowerInvariant();
        if (ext is not (".png" or ".jpg" or ".jpeg" or ".webp" or ".mp4" or ".webm" or ".mov" or ".mkv"))
            return Result<ClipDto>.Validation($"Unsupported media extension '{ext}'. Upload PNG/JPG/WebP stills or MP4/MOV/WebM video clips.");

        var (mediaType, mimeType, defaultExt) = MediaTypeDetector.DetectMediaInfo(originalFileName);
        if (mediaType == MediaType.Audio)
            return Result<ClipDto>.Validation("Audio-only files cannot be imported as visual scene takes.");

        var clipStatus = ClipStatus.Approved;
        if (!string.IsNullOrWhiteSpace(meta.Status))
        {
            if (!Enum.TryParse<ClipStatus>(meta.Status.Trim(), ignoreCase: true, out clipStatus))
                return Result<ClipDto>.Validation($"Invalid clip status '{meta.Status}'.");
        }

        Guid? validLookbookId = null;
        if (meta.LookbookSubjectId.HasValue)
        {
            var lbExists = await db.LookbookSubjects.AnyAsync(l => l.Id == meta.LookbookSubjectId.Value, ct);
            if (!lbExists)
                return Result<ClipDto>.Validation($"Lookbook subject {meta.LookbookSubjectId.Value} not found.");
            validLookbookId = meta.LookbookSubjectId.Value;
        }

        var tmpPart = blobStorage.CreateTempFilePath($"{defaultExt}.part");
        string? tmpPoster = null;

        var clipId = Guid.CreateVersion7();
        var now = timeProvider.GetUtcNow();
        var relClipDir = BlobKeys.Combine("clips", now.ToString("yyyy"), now.ToString("MM"), clipId.ToString("N"));

        try
        {
            string sha256;
            long sizeBytes;
            using (var hasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256))
            {
                await using var fs = new FileStream(tmpPart, FileMode.Create, FileAccess.Write, FileShare.None, 64 * 1024, useAsync: true);
                var buf = new byte[64 * 1024];
                int read;
                long total = 0;
                while ((read = await content.ReadAsync(buf, ct)) > 0)
                {
                    hasher.AppendData(buf, 0, read);
                    await fs.WriteAsync(buf.AsMemory(0, read), ct);
                    total += read;
                }
                sizeBytes = total;
                sha256 = Convert.ToHexStringLower(hasher.GetHashAndReset());
            }

            if (sizeBytes == 0)
                return Result<ClipDto>.Validation("Uploaded media file is empty.");

            var probe = await mediaTool.ProbeAsync(tmpPart, ct);
            if (probe.Width <= 0 || probe.Height <= 0)
                return Result<ClipDto>.Validation("Uploaded file does not contain a valid image or video stream.");

            var relPosterPath = BlobKeys.Combine(relClipDir, "poster.jpg");
            tmpPoster = blobStorage.CreateTempFilePath(".jpg");
            if (mediaType == MediaType.Image)
            {
                await mediaTool.ExtractImageThumbAsync(tmpPart, tmpPoster, ct);
            }
            else
            {
                var midSec = probe.DurationMs > 0 ? probe.DurationMs / 2000.0 : 0.0;
                await mediaTool.ExtractPosterAsync(tmpPart, midSec, tmpPoster, ct);
            }

            var finalExt = string.IsNullOrEmpty(ext) ? defaultExt : ext;
            var relStoragePath = BlobKeys.Combine(relClipDir, $"clip{finalExt}");
            await blobStorage.PutFileAsync(relStoragePath, tmpPart, mimeType, ct);
            await blobStorage.PutFileAsync(relPosterPath, tmpPoster, "image/jpeg", ct);
            await using (var probeStream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(probe.RawJson)))
                await blobStorage.PutAsync(BlobKeys.Combine(relClipDir, "probe.json"), probeStream, "application/json; charset=utf-8", ct);

            // Ensure idempotent inactive system provenance template (__external-import)
            var sysTpl = await db.WorkflowTemplates
                .FirstOrDefaultAsync(t => t.Key == TemplateService.ExternalImportTemplateKey, ct);
            if (sysTpl is null)
            {
                sysTpl = new WorkflowTemplate
                {
                    Id = Guid.CreateVersion7(),
                    Key = TemplateService.ExternalImportTemplateKey,
                    Version = 1,
                    Kind = TemplateKind.Other,
                    DisplayName = "External Media Import",
                    WorkflowJson = "{}",
                    WorkflowSha256 = "external-import",
                    DescriptorJson = "{}",
                    DescriptorSchemaVersion = 1,
                    IsActive = false,
                    Notes = "System provenance record for user-imported external takes",
                    CreatedAt = now
                };
                db.WorkflowTemplates.Add(sysTpl);
            }

            var resolvedShotCode = NullIfBlank(meta.ShotCode) ?? $"{board.SceneNumber}_010";
            var resolvedPrompt = NullIfBlank(meta.Prompt) ?? Path.GetFileNameWithoutExtension(originalFileName);
            var maxOrder = await db.Jobs.MaxAsync(j => (long?)j.QueueOrder, ct) ?? 0L;

            var job = new Job
            {
                Id = Guid.CreateVersion7(),
                ProjectId = board.ProjectId,
                TemplateId = sysTpl.Id,
                ParamsJson = JsonSerializer.Serialize(new { prompt = resolvedPrompt, source = "external-import", originalFileName }),
                Label = $"Import · {resolvedShotCode} · {originalFileName}",
                State = JobState.Completed,
                QueueOrder = maxOrder + 1024L,
                AttemptCount = 1,
                MaxAttempts = 1,
                SceneBoardId = board.Id,
                LookbookSubjectId = validLookbookId,
                LookbookSubjectIdsJson = validLookbookId.HasValue ? JsonSerializer.Serialize(new[] { validLookbookId.Value }) : null,
                ShotCode = resolvedShotCode,
                VisualCueSummary = resolvedPrompt,
                StartedAt = now,
                CompletedAt = now,
                CreatedAt = now,
                UpdatedAt = now
            };

            var run = new JobRun
            {
                Id = Guid.CreateVersion7(),
                JobId = job.Id,
                AttemptNo = 1,
                ServerKey = "external-import",
                ClientId = "external-import",
                PromptId = $"import-{clipId:N}",
                State = JobRunState.Succeeded,
                ResolvedWorkflowJson = "{}",
                SubmittedAt = now,
                StartedAt = now,
                FinishedAt = now,
                QueueWaitMs = 0,
                ExecMs = 0
            };

            var clip = new OutputClip
            {
                Id = clipId,
                JobId = job.Id,
                JobRunId = run.Id,
                ProjectId = board.ProjectId,
                Status = clipStatus,
                StatusChangedAt = now,
                Note = NullIfBlank(meta.Note),
                StoragePath = relStoragePath,
                PosterPath = relPosterPath,
                MediaType = mediaType,
                MimeType = mimeType,
                Sha256 = sha256,
                SizeBytes = sizeBytes,
                DurationMs = mediaType == MediaType.Image ? 0 : probe.DurationMs,
                Width = probe.Width,
                Height = probe.Height,
                Fps = probe.Fps,
                VideoCodec = probe.VideoCodec,
                HasAudio = probe.HasAudio,
                AudioCodec = probe.AudioCodec,
                AudioChannels = probe.AudioChannels,
                ProbeJson = probe.RawJson,
                Prompt = resolvedPrompt,
                TemplateKey = sysTpl.Key,
                TemplateVersion = sysTpl.Version,
                SourceFile = originalFileName,
                VisualCueSummary = resolvedPrompt,
                SceneBoardId = board.Id,
                LookbookSubjectId = validLookbookId,
                LookbookSubjectIdsJson = job.LookbookSubjectIdsJson,
                ShotCode = resolvedShotCode,
                IngestedAt = now
            };

            db.Jobs.Add(job);
            db.JobRuns.Add(run);
            db.OutputClips.Add(clip);
            await db.SaveChangesAsync(ct);

            await bus.PublishClipReadyAsync(new ClipReadyEvent(
                bus.NextSeq(),
                clip.Id,
                job.Id,
                $"/api/clips/{clip.Id}/poster",
                clip.SceneBoardId,
                clip.ShotCode,
                clip.MediaType.ToString()), ct);

            return Result<ClipDto>.Ok(ClipService.ToDto(clip, []));
        }
        catch (Exception)
        {
            await blobStorage.DeletePrefixAsync(relClipDir + "/", CancellationToken.None);
            throw;
        }
        finally
        {
            if (File.Exists(tmpPart)) { try { File.Delete(tmpPart); } catch { /* ignore */ } }
            if (tmpPoster is not null && File.Exists(tmpPoster)) { try { File.Delete(tmpPoster); } catch { /* ignore */ } }
        }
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
