using System.Text.Json;
using System.Text.Json.Nodes;
using ComfyOrchestrator.Application.Abstractions.Events;
using ComfyOrchestrator.Application.Abstractions.Persistence;
using ComfyOrchestrator.Application.Abstractions.Queue;
using ComfyOrchestrator.Application.Abstractions.Storage;
using ComfyOrchestrator.Application.Abstractions.Taxonomies;
using ComfyOrchestrator.Application.Common;
using ComfyOrchestrator.Application.Features.MaterialKits;
using ComfyOrchestrator.Application.Features.Templates;
using ComfyOrchestrator.Application.Options;
using ComfyOrchestrator.Domain.Catalogs;
using ComfyOrchestrator.Domain.Entities;
using ComfyOrchestrator.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ComfyOrchestrator.Application.Features.Reels;

public sealed class ReelService(
    IStudioDbContext db,
    ReelAssemblerService assembler,
    ReelCueSheetGenerator cueGen,
    IQueueWakeupSignal wakeup,
    IStudioEventBus bus,
    IBlobStorage blobStorage,
    IOptions<QueueOptions> queueOpts,
    ITaxonomyRegistry taxonomy,
    TimeProvider timeProvider)
{
    private static readonly JsonSerializerOptions RecipeJsonOpts = new(JsonSerializerDefaults.Web);

    public async Task<IReadOnlyList<ReelRecipeDto>> GetRecipesAsync(CancellationToken ct = default)
    {
        var rows = await db.ReelRecipes.AsNoTracking()
            .Where(r => r.IsActive)
            .OrderBy(r => r.SortOrder)
            .ThenBy(r => r.Name)
            .ToListAsync(ct);

        if (rows.Count == 0)
        {
            return ReelRecipeCatalog.All.Select(r => new ReelRecipeDto(
                r.Id,
                r.Name,
                r.Description,
                r.TotalDurationSec,
                r.Steps.Select(s => new ReelRecipeStepDto(s.Archetype, s.DurationSec)).ToList())).ToList();
        }

        return rows.Select(ToRecipeDto).ToList();
    }

    public async Task<Result<ReelRecipeDto>> CreateRecipeAsync(UpsertReelRecipeRequest req, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(req.Name))
            return Result<ReelRecipeDto>.Validation("Recipe Name is required.");
        if (req.Steps is null || req.Steps.Count == 0)
            return Result<ReelRecipeDto>.Validation("Recipe must contain at least one step.");

        var resolvedSteps = new List<ReelRecipeStep>(req.Steps.Count);
        for (var i = 0; i < req.Steps.Count; i++)
        {
            var s = req.Steps[i];
            var arch = taxonomy.ResolveCode(TaxonomyGroups.ShotArchetype, s.Archetype);
            if (arch is null)
                return Result<ReelRecipeDto>.Validation($"Invalid ShotArchetype '{s.Archetype}' on step {i}.");
            if (s.DurationSec is <= 0 or > 30)
                return Result<ReelRecipeDto>.Validation($"Step {i} durationSec must be between 0.1 and 30.");
            resolvedSteps.Add(new ReelRecipeStep(arch, Math.Round(s.DurationSec, 2)));
        }

        var slug = NormalizeRecipeSlug(string.IsNullOrWhiteSpace(req.Slug) ? req.Name : req.Slug);
        if (await db.ReelRecipes.AnyAsync(r => r.Slug == slug, ct))
            return Result<ReelRecipeDto>.Conflict($"Reel recipe '{slug}' already exists.");

        var maxSort = await db.ReelRecipes.MaxAsync(r => (int?)r.SortOrder, ct) ?? 0;
        var now = timeProvider.GetUtcNow();
        var desc = string.IsNullOrWhiteSpace(req.Description)
            ? string.Join(" → ", resolvedSteps.Select(s => s.Archetype))
            : req.Description.Trim();

        var entity = new ReelRecipeEntity
        {
            Id = Guid.CreateVersion7(),
            Slug = slug,
            Name = req.Name.Trim(),
            Description = desc,
            StepsJson = JsonSerializer.Serialize(resolvedSteps, RecipeJsonOpts),
            SortOrder = req.SortOrder ?? (maxSort + 10),
            IsSystem = false,
            IsActive = req.IsActive ?? true,
            CreatedAt = now,
            UpdatedAt = now
        };

        db.ReelRecipes.Add(entity);
        await db.SaveChangesAsync(ct);
        return Result<ReelRecipeDto>.Ok(ToRecipeDto(entity));
    }

    public async Task<Result<ReelRecipeDto>> UpdateRecipeAsync(string slug, UpsertReelRecipeRequest req, CancellationToken ct = default)
    {
        var entity = await db.ReelRecipes.FirstOrDefaultAsync(r => r.Slug == slug, ct);
        if (entity is null) return Result<ReelRecipeDto>.NotFound("Reel recipe not found.");

        if (string.IsNullOrWhiteSpace(req.Name))
            return Result<ReelRecipeDto>.Validation("Recipe Name is required.");
        if (req.Steps is null || req.Steps.Count == 0)
            return Result<ReelRecipeDto>.Validation("Recipe must contain at least one step.");

        var resolvedSteps = new List<ReelRecipeStep>(req.Steps.Count);
        for (var i = 0; i < req.Steps.Count; i++)
        {
            var s = req.Steps[i];
            var arch = taxonomy.ResolveCode(TaxonomyGroups.ShotArchetype, s.Archetype);
            if (arch is null)
                return Result<ReelRecipeDto>.Validation($"Invalid ShotArchetype '{s.Archetype}' on step {i}.");
            if (s.DurationSec is <= 0 or > 30)
                return Result<ReelRecipeDto>.Validation($"Step {i} durationSec must be between 0.1 and 30.");
            resolvedSteps.Add(new ReelRecipeStep(arch, Math.Round(s.DurationSec, 2)));
        }

        entity.Name = req.Name.Trim();
        entity.Description = string.IsNullOrWhiteSpace(req.Description)
            ? string.Join(" → ", resolvedSteps.Select(s => s.Archetype))
            : req.Description.Trim();
        entity.StepsJson = JsonSerializer.Serialize(resolvedSteps, RecipeJsonOpts);
        if (req.SortOrder.HasValue) entity.SortOrder = req.SortOrder.Value;
        if (req.IsActive.HasValue) entity.IsActive = req.IsActive.Value;
        entity.UpdatedAt = timeProvider.GetUtcNow();

        await db.SaveChangesAsync(ct);
        return Result<ReelRecipeDto>.Ok(ToRecipeDto(entity));
    }

    public async Task<Result> DeleteRecipeAsync(string slug, CancellationToken ct = default)
    {
        var entity = await db.ReelRecipes.FirstOrDefaultAsync(r => r.Slug == slug, ct);
        if (entity is null) return Result.NotFound("Reel recipe not found.");
        if (entity.IsSystem) return Result.Validation("System default recipes cannot be deleted; deactivate instead.");

        db.ReelRecipes.Remove(entity);
        await db.SaveChangesAsync(ct);
        return Result.Ok();
    }

    private async Task<ReelRecipe> ResolveRecipeAsync(string? recipeId, CancellationToken ct)
    {
        var targetSlug = recipeId?.Trim();
        ReelRecipeEntity? row = null;
        if (!string.IsNullOrWhiteSpace(targetSlug))
            row = await db.ReelRecipes.AsNoTracking().FirstOrDefaultAsync(r => r.Slug == targetSlug && r.IsActive, ct);

        row ??= await db.ReelRecipes.AsNoTracking().Where(r => r.IsActive).OrderBy(r => r.SortOrder).FirstOrDefaultAsync(ct);
        if (row is not null)
        {
            var steps = JsonSerializer.Deserialize<List<ReelRecipeStep>>(row.StepsJson, RecipeJsonOpts) ?? [];
            if (steps.Count > 0)
                return new ReelRecipe(row.Slug, row.Name, row.Description, steps);
        }
        return ReelRecipeCatalog.GetOrDefault(recipeId);
    }

    private static ReelRecipeDto ToRecipeDto(ReelRecipeEntity r)
    {
        var steps = JsonSerializer.Deserialize<List<ReelRecipeStep>>(r.StepsJson, RecipeJsonOpts) ?? [];
        var total = Math.Round(steps.Sum(s => s.DurationSec), 2);
        return new ReelRecipeDto(
            r.Slug,
            r.Name,
            r.Description,
            total,
            steps.Select(s => new ReelRecipeStepDto(s.Archetype, s.DurationSec)).ToList());
    }

    private static string NormalizeRecipeSlug(string input)
    {
        var clean = new string(input.Trim().ToLowerInvariant().Select(ch => char.IsLetterOrDigit(ch) ? ch : '-').ToArray()).Trim('-');
        while (clean.Contains("--", StringComparison.Ordinal))
            clean = clean.Replace("--", "-", StringComparison.Ordinal);
        return string.IsNullOrEmpty(clean) ? $"recipe-{Guid.NewGuid():N}"[..14] : clean;
    }

    public async Task<Result<ReelDetailDto>> AutoDraftAsync(AutoDraftReelRequest req, CancellationToken ct = default)
    {
        var kit = await db.MaterialKits.AsNoTracking().FirstOrDefaultAsync(k => k.Id == req.MaterialKitId, ct);
        if (kit is null) return Result<ReelDetailDto>.NotFound("Material kit not found.");

        var clips = await db.OutputClips.AsNoTracking()
            .Where(c => c.DeletedAt == null && c.MaterialKitId == req.MaterialKitId && c.ShotArchetype != null && c.DurationMs > 0)
            .ToListAsync(ct);

        var recipe = await ResolveRecipeAsync(req.RecipeId ?? kit.PreferredRecipeId, ct);
        var selected = new List<(string Arch, OutputClip Clip, double DesiredSec)>();
        var usedClipIds = new HashSet<Guid>();

        foreach (var step in recipe.Steps)
        {
            var candidates = clips
                .Where(c => string.Equals(c.ShotArchetype, step.Archetype, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(c => StatusRank(c.Status))
                .ThenByDescending(c => c.Id)
                .ToList();

            var pick = candidates.FirstOrDefault(c => !usedClipIds.Contains(c.Id)) ?? candidates.FirstOrDefault();
            if (pick is not null)
            {
                usedClipIds.Add(pick.Id);
                selected.Add((step.Archetype, pick, step.DurationSec));
            }
        }

        if (selected.Count == 0)
        {
            foreach (var item in taxonomy.GetGroup(TaxonomyGroups.ShotArchetype))
            {
                var best = clips
                    .Where(c => string.Equals(c.ShotArchetype, item.Code, StringComparison.OrdinalIgnoreCase))
                    .OrderByDescending(c => StatusRank(c.Status))
                    .ThenByDescending(c => c.Id)
                    .FirstOrDefault();
                if (best is not null)
                    selected.Add((item.Code, best, 2.5));
            }
        }

        if (selected.Count == 0)
            return Result<ReelDetailDto>.Validation("No categorized clips found for this Material Kit.");

        var targetDur = Math.Clamp(req.TargetDurationSec, 2.0, 60.0);
        var wordsPerSec = Math.Clamp(req.FarsiWordsPerSec, 1.0, 5.0);
        var totalAvailSec = selected.Sum(x => x.Clip.DurationMs / 1000.0);

        var now = timeProvider.GetUtcNow();
        var reel = new ReelDraft
        {
            Id = Guid.CreateVersion7(),
            MaterialKitId = kit.Id,
            Title = string.IsNullOrWhiteSpace(req.Title) ? $"{kit.NameEn} — {recipe.Name}" : req.Title.Trim(),
            TargetDurationSec = targetDur,
            FarsiWordsPerSec = wordsPerSec,
            Status = ReelDraftStatus.Draft,
            CreatedAt = now,
            UpdatedAt = now
        };

        var durations = new double[selected.Count];
        var maxDurs = selected.Select(x => Math.Round(x.Clip.DurationMs / 1000.0, 3)).ToArray();
        var desiredSum = selected.Sum(x => x.DesiredSec);

        if (totalAvailSec <= targetDur)
        {
            for (var i = 0; i < selected.Count; i++)
                durations[i] = maxDurs[i];
        }
        else
        {
            var scale = desiredSum > 0 ? targetDur / desiredSum : 1.0;
            for (var i = 0; i < selected.Count; i++)
                durations[i] = Math.Min(maxDurs[i], Math.Round(selected[i].DesiredSec * scale, 3));
        }

        for (var i = 0; i < selected.Count; i++)
        {
            var (arch, clip, _) = selected[i];
            var trimEnd = Math.Max(0.1, Math.Min(maxDurs[i], Math.Round(durations[i], 3)));
            reel.Slots.Add(new ReelSlot
            {
                Id = Guid.CreateVersion7(),
                ReelDraftId = reel.Id,
                OrderIndex = i,
                OutputClipId = clip.Id,
                ShotArchetype = arch,
                TrimStartSec = 0,
                TrimEndSec = trimEnd,
                VisualCueOverride = clip.VisualCueSummary,
                SellingPointIndex = i
            });
        }

        db.ReelDrafts.Add(reel);
        await db.SaveChangesAsync(ct);

        return Result<ReelDetailDto>.Ok((await LoadReelDetailAsync(reel.Id, ct))!);
    }

    public async Task<IReadOnlyList<ReelSummaryDto>> ListAsync(Guid? materialKitId, CancellationToken ct = default)
    {
        var query = db.ReelDrafts.AsNoTracking()
            .Include(r => r.MaterialKit)
            .Include(r => r.Slots)
            .AsQueryable();

        if (materialKitId.HasValue)
            query = query.Where(r => r.MaterialKitId == materialKitId.Value);

        var reels = await query.OrderByDescending(r => r.CreatedAt).ToListAsync(ct);
        return reels.Select(r => new ReelSummaryDto(
            r.Id,
            r.MaterialKitId,
            r.MaterialKit?.NameEn,
            r.MaterialKit?.NameFa,
            r.Title,
            r.TargetDurationSec,
            r.FarsiWordsPerSec,
            r.Status.ToString(),
            r.ActualDurationSec,
            r.ErrorMessage,
            r.Slots.Count,
            Math.Round(r.Slots.Sum(s => Math.Max(0, s.TrimEndSec - s.TrimStartSec)), 3),
            r.Status == ReelDraftStatus.Ready ? $"/api/reels/{r.Id}/video" : null,
            r.CreatedAt,
            r.UpdatedAt)).ToList();
    }

    public async Task<Result<ReelDetailDto>> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        var detail = await LoadReelDetailAsync(id, ct);
        return detail is null ? Result<ReelDetailDto>.NotFound("") : Result<ReelDetailDto>.Ok(detail);
    }

    public async Task<Result<ReelDetailDto>> UpdateSlotsAsync(Guid id, UpdateReelSlotsRequest req, CancellationToken ct = default)
    {
        var reel = await db.ReelDrafts.Include(r => r.Slots).FirstOrDefaultAsync(r => r.Id == id, ct);
        if (reel is null) return Result<ReelDetailDto>.NotFound("");

        if (!string.IsNullOrWhiteSpace(req.Title))
            reel.Title = req.Title.Trim();
        if (req.TargetDurationSec.HasValue)
            reel.TargetDurationSec = Math.Clamp(req.TargetDurationSec.Value, 2.0, 60.0);
        if (req.FarsiWordsPerSec.HasValue)
            reel.FarsiWordsPerSec = Math.Clamp(req.FarsiWordsPerSec.Value, 1.0, 5.0);

        if (req.Slots is not null)
        {
            if (req.Slots.Count == 0)
                return Result<ReelDetailDto>.Validation("Slots cannot be empty.");

            var clipIds = req.Slots.Select(s => s.OutputClipId).Distinct().ToList();
            var clips = await db.OutputClips.AsNoTracking()
                .Where(c => clipIds.Contains(c.Id) && c.DeletedAt == null)
                .ToDictionaryAsync(c => c.Id, ct);

            for (var i = 0; i < req.Slots.Count; i++)
            {
                var s = req.Slots[i];
                if (!clips.TryGetValue(s.OutputClipId, out var clip))
                    return Result<ReelDetailDto>.Validation($"Clip {s.OutputClipId} not found.");

                var maxSec = clip.DurationMs / 1000.0;
                if (s.TrimStartSec < 0 || s.TrimEndSec <= s.TrimStartSec || (maxSec > 0 && s.TrimEndSec > maxSec + 0.05))
                    return Result<ReelDetailDto>.Validation($"Invalid trim range on slot {i} ({s.TrimStartSec:0.###}..{s.TrimEndSec:0.###}s, clip duration {maxSec:0.###}s).");
            }

            db.ReelSlots.RemoveRange(reel.Slots);
            reel.Slots.Clear();

            for (var i = 0; i < req.Slots.Count; i++)
            {
                var s = req.Slots[i];
                var arch = taxonomy.ResolveCode(TaxonomyGroups.ShotArchetype, s.ShotArchetype);
                if (arch is null)
                    return Result<ReelDetailDto>.Validation($"Invalid ShotArchetype '{s.ShotArchetype}' on slot {i}.");

                var slot = new ReelSlot
                {
                    Id = Guid.CreateVersion7(),
                    ReelDraftId = reel.Id,
                    OrderIndex = i,
                    OutputClipId = s.OutputClipId,
                    ShotArchetype = arch,
                    TrimStartSec = Math.Round(s.TrimStartSec, 3),
                    TrimEndSec = Math.Round(s.TrimEndSec, 3),
                    VisualCueOverride = s.VisualCueOverride,
                    SellingPointIndex = s.SellingPointIndex
                };
                db.ReelSlots.Add(slot);
            }

            reel.Status = ReelDraftStatus.Draft;
            reel.ErrorMessage = null;
            foreach (var rel in new[] { reel.OutputMp4Path, reel.CueSheetJsonPath, reel.ElevenLabsPromptPath })
            {
                if (!string.IsNullOrWhiteSpace(rel))
                {
                    try { await blobStorage.DeleteAsync(BlobKeys.Normalize(rel), ct); } catch { /* ignore */ }
                }
            }
            reel.OutputMp4Path = null;
            reel.CueSheetJsonPath = null;
            reel.ElevenLabsPromptPath = null;
            reel.ActualDurationSec = null;
        }

        reel.UpdatedAt = timeProvider.GetUtcNow();
        await db.SaveChangesAsync(ct);

        return Result<ReelDetailDto>.Ok((await LoadReelDetailAsync(id, ct))!);
    }

    public async Task<Result> DeleteAsync(Guid id, CancellationToken ct = default)
    {
        var reel = await db.ReelDrafts.FirstOrDefaultAsync(r => r.Id == id, ct);
        if (reel is null) return Result.NotFound("");

        db.ReelDrafts.Remove(reel);
        await db.SaveChangesAsync(ct);

        await blobStorage.DeletePrefixAsync($"reels/{id:N}/", ct);

        return Result.Ok();
    }

    public async Task<Result<UpscaleReelClipsResponse>> UpscaleClipsAsync(Guid id, UpscaleReelClipsRequest req, CancellationToken ct = default)
    {
        var reel = await db.ReelDrafts
            .Include(r => r.Slots)
                .ThenInclude(s => s.OutputClip)
            .FirstOrDefaultAsync(r => r.Id == id, ct);
        if (reel is null) return Result<UpscaleReelClipsResponse>.NotFound("Reel draft not found.");

        var tpl = await db.WorkflowTemplates.AsNoTracking().FirstOrDefaultAsync(t => t.Id == req.UpscaleTemplateId, ct);
        if (tpl is null) return Result<UpscaleReelClipsResponse>.NotFound("Upscale workflow template not found.");

        var desc = JsonSerializer.Deserialize<WorkflowTemplateDescriptor>(tpl.DescriptorJson, TemplateJsonOptions.Default)!;
        var mediaBinding = desc.Bindings.FirstOrDefault(b => b.Type == "media");
        var hasPromptBinding = desc.Bindings.Any(b => b.Name == "prompt");
        var hasSeedBinding = desc.Bindings.Any(b => b.Type == "seed");
        var hasVideoPathBinding = desc.Bindings.Any(b => b.Name == "video_path");

        var uniqueClips = reel.Slots
            .Where(s => s.OutputClip is not null && s.OutputClip.DeletedAt == null)
            .Select(s => s.OutputClip!)
            .DistinctBy(c => c.Id)
            .ToList();

        var maxOrder = await db.Jobs.MaxAsync(j => (long?)j.QueueOrder, ct) ?? 0L;
        var now = timeProvider.GetUtcNow();
        var jobIds = new List<Guid>();
        var skippedCount = 0;
        var pendingAssetsBySha = new Dictionary<string, Asset>(StringComparer.OrdinalIgnoreCase);

        foreach (var clip in uniqueClips)
        {
            if (clip.UpscaleStatus is ClipUpscaleStatus.Ready or ClipUpscaleStatus.Queued or ClipUpscaleStatus.Running)
            {
                skippedCount++;
                continue;
            }

            Asset? boundAsset = null;
            if (mediaBinding is not null)
            {
                if (!pendingAssetsBySha.TryGetValue(clip.Sha256, out boundAsset))
                {
                    boundAsset = await db.Assets.IgnoreQueryFilters().FirstOrDefaultAsync(a => a.Sha256 == clip.Sha256, ct);
                    if (boundAsset is not null && boundAsset.DeletedAt is not null)
                    {
                        boundAsset.DeletedAt = null;
                        boundAsset.MaterialKitId ??= clip.MaterialKitId;
                        boundAsset.SuggestedArchetype ??= clip.ShotArchetype;
                        pendingAssetsBySha[clip.Sha256] = boundAsset;
                    }
                }
                if (boundAsset is null)
                {
                    boundAsset = new Asset
                    {
                        Id = Guid.CreateVersion7(),
                        ProjectId = clip.ProjectId,
                        MediaType = MediaType.Video,
                        OriginalFileName = clip.SourceFile,
                        StoragePath = clip.StoragePath,
                        Sha256 = clip.Sha256,
                        SizeBytes = clip.SizeBytes,
                        MimeType = "video/mp4",
                        Width = clip.Width,
                        Height = clip.Height,
                        DurationMs = clip.DurationMs,
                        Fps = clip.Fps,
                        HasAudio = clip.HasAudio,
                        ThumbPath = clip.PosterPath,
                        Origin = AssetOrigin.Generated,
                        DerivedFromClipId = clip.Id,
                        Label = $"Upscale source {clip.Id:N}",
                        MaterialKitId = clip.MaterialKitId,
                        SuggestedArchetype = clip.ShotArchetype,
                        CreatedAt = now
                    };
                    db.Assets.Add(boundAsset);
                    pendingAssetsBySha[clip.Sha256] = boundAsset;
                }
            }

            var resolvedParams = new Dictionary<string, JsonNode?>(StringComparer.Ordinal);
            if (hasPromptBinding) resolvedParams["prompt"] = JsonValue.Create(clip.Prompt);
            if (hasSeedBinding) resolvedParams["seed"] = JsonValue.Create(clip.Seed ?? 42L);
            if (hasVideoPathBinding) resolvedParams["video_path"] = JsonValue.Create(clip.StoragePath);

            var mediaRefs = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
            if (mediaBinding is not null && boundAsset is not null)
                mediaRefs[mediaBinding.Name] = [$"{boundAsset.Id:N}.mp4"];

            try
            {
                TemplateBinder.Bind(JsonNode.Parse(tpl.WorkflowJson)!.AsObject(), desc, resolvedParams, mediaRefs);
            }
            catch (TemplateBindException ex)
            {
                return Result<UpscaleReelClipsResponse>.Validation($"Upscale template bind failed: {ex.Message}");
            }

            maxOrder += 1024L;
            var job = new Job
            {
                Id = Guid.CreateVersion7(),
                ProjectId = clip.ProjectId,
                TemplateId = tpl.Id,
                ParamsJson = JsonSerializer.Serialize(resolvedParams),
                Label = $"Upscale · {clip.ShotArchetype?.ToString() ?? clip.Id.ToString("N")[..8]}",
                State = JobState.Pending,
                QueueOrder = maxOrder,
                MaxAttempts = queueOpts.Value.MaxAttempts,
                MaterialKitId = clip.MaterialKitId,
                ShotArchetype = clip.ShotArchetype,
                VisualCueSummary = clip.VisualCueSummary,
                SourceClipIdForUpscale = clip.Id,
                CreatedAt = now,
                UpdatedAt = now
            };
            if (mediaBinding is not null && boundAsset is not null)
                job.Assets.Add(new JobAsset { JobId = job.Id, Role = mediaBinding.Name, Ordinal = 0, AssetId = boundAsset.Id });

            db.Jobs.Add(job);
            clip.UpscaleStatus = ClipUpscaleStatus.Queued;
            clip.UpscaleJobId = job.Id;
            jobIds.Add(job.Id);
        }

        await db.SaveChangesAsync(ct);
        if (jobIds.Count > 0)
            wakeup.Wake();

        foreach (var jid in jobIds)
        {
            await bus.PublishJobChangedAsync(new JobChangedEvent(
                bus.NextSeq(), jid, null, JobState.Pending.ToString(), 0, null, null, maxOrder), ct);
        }

        return Result<UpscaleReelClipsResponse>.Ok(new UpscaleReelClipsResponse(jobIds.Count, skippedCount, jobIds));
    }

    public async Task<Result<ReelDetailDto>> AssembleAsync(Guid id, AssembleReelRequest? req, CancellationToken ct = default)
    {
        var reel = await db.ReelDrafts
            .Include(r => r.MaterialKit)
            .Include(r => r.Slots)
                .ThenInclude(s => s.OutputClip)
            .FirstOrDefaultAsync(r => r.Id == id, ct);
        if (reel is null) return Result<ReelDetailDto>.NotFound("");
        if (reel.MaterialKit is null) return Result<ReelDetailDto>.Validation("Material kit missing.");
        if (reel.Status == ReelDraftStatus.Assembling)
            return Result<ReelDetailDto>.Conflict("Reel assembly is already in progress.");

        var orderedSlots = reel.Slots.OrderBy(s => s.OrderIndex).ToList();
        reel.Status = ReelDraftStatus.Assembling;
        reel.ErrorMessage = null;
        reel.UpdatedAt = timeProvider.GetUtcNow();
        await db.SaveChangesAsync(ct);

        try
        {
            var preferUpscaled = req?.PreferUpscaled ?? true;
            var assembly = await assembler.AssembleSilentReelAsync(reel, orderedSlots, preferUpscaled, ct);
            var cue = await cueGen.GenerateAsync(reel, reel.MaterialKit, orderedSlots, ct);

            reel.Status = ReelDraftStatus.Ready;
            reel.OutputMp4Path = assembly.RelMp4Path;
            reel.CueSheetJsonPath = cue.RelCueSheetJsonPath;
            reel.ElevenLabsPromptPath = cue.RelElevenLabsPromptPath;
            reel.ActualDurationSec = assembly.ActualDurationSec;
            reel.ErrorMessage = null;
            reel.UpdatedAt = timeProvider.GetUtcNow();
            await db.SaveChangesAsync(ct);

            var videoUrl = $"/api/reels/{reel.Id}/video";
            await bus.PublishReelAssembledAsync(new ReelAssembledEvent(
                bus.NextSeq(), reel.Id, reel.MaterialKitId, reel.Status.ToString(), reel.ActualDurationSec, videoUrl), ct);

            return Result<ReelDetailDto>.Ok((await LoadReelDetailAsync(reel.Id, ct))!);
        }
        catch (Exception ex)
        {
            reel.Status = ReelDraftStatus.Failed;
            reel.ErrorMessage = ex.Message;
            reel.UpdatedAt = timeProvider.GetUtcNow();
            await db.SaveChangesAsync(ct);

            await bus.PublishReelAssemblyFailedAsync(new ReelAssemblyFailedEvent(
                bus.NextSeq(), reel.Id, reel.MaterialKitId, ex.Message), ct);

            return Result<ReelDetailDto>.Problem("Reel assembly failed", ex.Message);
        }
    }

    public async Task<Result<(StoredFileResponse File, string DownloadName)>> GetVideoFileAsync(Guid id, CancellationToken ct = default)
    {
        var reel = await db.ReelDrafts.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id, ct);
        if (reel is null || string.IsNullOrWhiteSpace(reel.OutputMp4Path))
            return Result<(StoredFileResponse, string)>.NotFound("");

        var key = BlobKeys.Normalize(reel.OutputMp4Path);
        if (!await blobStorage.ExistsAsync(key, ct)) return Result<(StoredFileResponse, string)>.NotFound("");

        return Result<(StoredFileResponse, string)>.Ok((
            new StoredFileResponse(key, "video/mp4", EnableRangeProcessing: true, AbsolutePath: blobStorage.TryGetLocalPath(key)),
            $"{reel.Id:N}_silent_reel.mp4"));
    }

    public async Task<Result<ReelCueSheetResponse>> GetCueSheetAsync(Guid id, CancellationToken ct = default)
    {
        var reel = await db.ReelDrafts.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id, ct);
        if (reel is null || string.IsNullOrWhiteSpace(reel.CueSheetJsonPath) || string.IsNullOrWhiteSpace(reel.ElevenLabsPromptPath))
            return Result<ReelCueSheetResponse>.NotFound("");

        var jsonKey = BlobKeys.Normalize(reel.CueSheetJsonPath);
        var mdKey = BlobKeys.Normalize(reel.ElevenLabsPromptPath);
        if (!await blobStorage.ExistsAsync(jsonKey, ct) || !await blobStorage.ExistsAsync(mdKey, ct))
            return Result<ReelCueSheetResponse>.NotFound("");

        JsonNode? jsonNode;
        await using (var js = await blobStorage.OpenReadAsync(jsonKey, ct))
            jsonNode = await JsonNode.ParseAsync(js, cancellationToken: ct);

        string mdText;
        await using (var ms = await blobStorage.OpenReadAsync(mdKey, ct))
        using (var sr = new StreamReader(ms, System.Text.Encoding.UTF8))
            mdText = await sr.ReadToEndAsync(ct);

        return Result<ReelCueSheetResponse>.Ok(new ReelCueSheetResponse(jsonNode, mdText));
    }

    private async Task<ReelDetailDto?> LoadReelDetailAsync(Guid id, CancellationToken ct)
    {
        var r = await db.ReelDrafts.AsNoTracking()
            .Include(x => x.MaterialKit)
            .Include(x => x.Slots)
                .ThenInclude(s => s.OutputClip)
            .FirstOrDefaultAsync(x => x.Id == id, ct);
        if (r is null) return null;

        var orderedSlots = r.Slots.OrderBy(s => s.OrderIndex).ToList();
        return new ReelDetailDto(
            r.Id,
            r.MaterialKitId,
            r.MaterialKit is null ? null : new ReelMaterialKitDto(
                r.MaterialKit.Id,
                r.MaterialKit.NameEn,
                r.MaterialKit.NameFa,
                r.MaterialKit.Slug,
                r.MaterialKit.CtaTextFa,
                JsonSerializer.Deserialize<List<string>>(r.MaterialKit.SellingPointsJson) ?? []),
            r.Title,
            r.TargetDurationSec,
            r.FarsiWordsPerSec,
            r.Status.ToString(),
            r.ActualDurationSec,
            r.ErrorMessage,
            Math.Round(orderedSlots.Sum(s => Math.Max(0, s.TrimEndSec - s.TrimStartSec)), 3),
            r.Status == ReelDraftStatus.Ready ? $"/api/reels/{r.Id}/video" : null,
            r.Status == ReelDraftStatus.Ready ? $"/api/reels/{r.Id}/cue-sheet" : null,
            r.CreatedAt,
            r.UpdatedAt,
            orderedSlots.Select(s => new ReelSlotDto(
                s.Id,
                s.OrderIndex,
                s.OutputClipId,
                s.ShotArchetype.ToString(),
                s.TrimStartSec,
                s.TrimEndSec,
                s.VisualCueOverride,
                s.SellingPointIndex,
                s.OutputClip is null ? null : new ReelSlotClipDto(
                    s.OutputClip.Id,
                    s.OutputClip.Prompt,
                    s.OutputClip.DurationMs,
                    s.OutputClip.Width,
                    s.OutputClip.Height,
                    s.OutputClip.Status.ToString(),
                    s.OutputClip.UpscaleStatus.ToString(),
                    s.OutputClip.UpscaledWidth,
                    s.OutputClip.UpscaledHeight,
                    $"/api/clips/{s.OutputClip.Id}/video",
                    $"/api/clips/{s.OutputClip.Id}/poster"))).ToList());
    }

    private static int StatusRank(ClipStatus status) => status switch
    {
        ClipStatus.Approved => 3,
        ClipStatus.Starred => 2,
        ClipStatus.Inbox => 1,
        _ => 0
    };
}
