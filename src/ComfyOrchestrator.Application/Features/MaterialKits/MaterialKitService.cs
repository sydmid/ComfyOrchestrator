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
using ComfyOrchestrator.Domain.Catalogs;
using ComfyOrchestrator.Domain.Entities;
using ComfyOrchestrator.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ComfyOrchestrator.Application.Features.MaterialKits;

public sealed partial class MaterialKitService(
    IStudioDbContext db,
    IQueueWakeupSignal wakeup,
    IStudioEventBus bus,
    IOptions<QueueOptions> queueOpts,
    IOptions<StorageOptions> storage,
    ITaxonomyRegistry taxonomy,
    TimeProvider timeProvider)
{
    public const string I2vAnchorPrefix =
        "Preserve the exact material texture, color, and pattern from the input reference image without altering surface details. ";

    public async Task<Result<MaterialKitDto>> CreateAsync(UpsertMaterialKitRequest req, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(req.NameEn))
            return Result<MaterialKitDto>.Validation("NameEn is required.");

        var slug = NormalizeSlug(string.IsNullOrWhiteSpace(req.Slug) ? req.NameEn : req.Slug);
        if (await db.MaterialKits.AnyAsync(k => k.Slug == slug, ct))
            return Result<MaterialKitDto>.Conflict($"Material kit with slug '{slug}' already exists.");

        var now = timeProvider.GetUtcNow();
        var category = ParseCategory(req.Category);
        var kit = new MaterialKit
        {
            Id = Guid.CreateVersion7(),
            NameEn = req.NameEn.Trim(),
            NameFa = (req.NameFa ?? "").Trim(),
            Slug = slug,
            Category = category,
            PreferredRecipeId = string.IsNullOrWhiteSpace(req.PreferredRecipeId) ? null : req.PreferredRecipeId.Trim(),
            SellingPointsJson = JsonSerializer.Serialize(req.SellingPoints ?? []),
            HookClaimFa = NullIfBlank(req.HookClaimFa),
            DurabilityClaimFa = NullIfBlank(req.DurabilityClaimFa),
            UseCaseClaimFa = NullIfBlank(req.UseCaseClaimFa),
            LuxuryClaimFa = NullIfBlank(req.LuxuryClaimFa),
            ComparisonClaimFa = NullIfBlank(req.ComparisonClaimFa),
            CtaTextFa = string.IsNullOrWhiteSpace(req.CtaTextFa) ? null : req.CtaTextFa.Trim(),
            DefaultAspectRatio = string.IsNullOrWhiteSpace(req.DefaultAspectRatio) ? "9:16" : req.DefaultAspectRatio.Trim(),
            CreatedAt = now,
            UpdatedAt = now
        };

        db.MaterialKits.Add(kit);
        await db.SaveChangesAsync(ct);
        return Result<MaterialKitDto>.Ok(ToDto(kit, CreateEmptyCoverage(), 0));
    }

    public async Task<IReadOnlyList<MaterialKitDto>> ListAsync(CancellationToken ct = default)
    {
        var kits = await db.MaterialKits.AsNoTracking()
            .OrderByDescending(k => k.CreatedAt)
            .ToListAsync(ct);

        var kitIds = kits.Select(k => k.Id).ToList();

        var clipCounts = await db.OutputClips.AsNoTracking()
            .Where(c => c.DeletedAt == null && c.MaterialKitId != null && c.ShotArchetype != null && kitIds.Contains(c.MaterialKitId.Value))
            .GroupBy(c => new { KitId = c.MaterialKitId!.Value, Archetype = c.ShotArchetype! })
            .Select(g => new { g.Key.KitId, g.Key.Archetype, Count = g.Count() })
            .ToListAsync(ct);

        var assetGroups = await db.Assets.AsNoTracking()
            .Where(a => a.DeletedAt == null && a.MaterialKitId != null && kitIds.Contains(a.MaterialKitId.Value))
            .Select(a => new { KitId = a.MaterialKitId!.Value, a.MediaType, a.SuggestedArchetype })
            .ToListAsync(ct);

        return kits.Select(k =>
        {
            var cov = CreateEmptyCoverage();
            foreach (var cc in clipCounts.Where(x => x.KitId == k.Id))
                cov[cc.Archetype] = cc.Count;
            var kitAssetRows = assetGroups.Where(a => a.KitId == k.Id).ToList();
            var i2vReady = kitAssetRows
                .Where(a => a.MediaType == MediaType.Image && !string.IsNullOrWhiteSpace(a.SuggestedArchetype))
                .Select(a => a.SuggestedArchetype!)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            return ToDto(k, cov, kitAssetRows.Count, i2vReady);
        }).ToList();
    }

    public async Task<Result<MaterialKitDetailResponse>> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        var kit = await db.MaterialKits.AsNoTracking().FirstOrDefaultAsync(k => k.Id == id, ct);
        if (kit is null) return Result<MaterialKitDetailResponse>.NotFound("");

        var assets = await db.Assets.AsNoTracking()
            .Where(a => a.DeletedAt == null && a.MaterialKitId == id)
            .OrderByDescending(a => a.CreatedAt)
            .ToListAsync(ct);

        var clips = await db.OutputClips.AsNoTracking()
            .Where(c => c.DeletedAt == null && c.MaterialKitId == id)
            .OrderByDescending(c => c.Id)
            .ToListAsync(ct);

        var cov = CreateEmptyCoverage();
        foreach (var c in clips)
        {
            if (!string.IsNullOrWhiteSpace(c.ShotArchetype))
                cov[c.ShotArchetype] = cov.GetValueOrDefault(c.ShotArchetype) + 1;
        }

        return Result<MaterialKitDetailResponse>.Ok(new MaterialKitDetailResponse(
            ToDto(kit, cov, assets.Count),
            assets.Select(a => AssetService.ToDto(a, [])).ToList(),
            clips.Select(c => ClipService.ToDto(c, [])).ToList()));
    }

    public async Task<Result<MaterialKitDto>> UpdateAsync(Guid id, UpsertMaterialKitRequest req, CancellationToken ct = default)
    {
        var kit = await db.MaterialKits.FirstOrDefaultAsync(k => k.Id == id, ct);
        if (kit is null) return Result<MaterialKitDto>.NotFound("");

        if (string.IsNullOrWhiteSpace(req.NameEn))
            return Result<MaterialKitDto>.Validation("NameEn is required.");

        var newSlug = NormalizeSlug(string.IsNullOrWhiteSpace(req.Slug) ? req.NameEn : req.Slug);
        if (newSlug != kit.Slug && await db.MaterialKits.AnyAsync(k => k.Slug == newSlug && k.Id != id, ct))
            return Result<MaterialKitDto>.Conflict($"Material kit with slug '{newSlug}' already exists.");

        kit.NameEn = req.NameEn.Trim();
        kit.NameFa = (req.NameFa ?? "").Trim();
        kit.Slug = newSlug;
        if (!string.IsNullOrWhiteSpace(req.Category))
            kit.Category = ParseCategory(req.Category);
        if (req.PreferredRecipeId is not null)
            kit.PreferredRecipeId = NullIfBlank(req.PreferredRecipeId);
        if (req.SellingPoints is not null)
            kit.SellingPointsJson = JsonSerializer.Serialize(req.SellingPoints);
        if (req.HookClaimFa is not null) kit.HookClaimFa = NullIfBlank(req.HookClaimFa);
        if (req.DurabilityClaimFa is not null) kit.DurabilityClaimFa = NullIfBlank(req.DurabilityClaimFa);
        if (req.UseCaseClaimFa is not null) kit.UseCaseClaimFa = NullIfBlank(req.UseCaseClaimFa);
        if (req.LuxuryClaimFa is not null) kit.LuxuryClaimFa = NullIfBlank(req.LuxuryClaimFa);
        if (req.ComparisonClaimFa is not null) kit.ComparisonClaimFa = NullIfBlank(req.ComparisonClaimFa);
        kit.CtaTextFa = string.IsNullOrWhiteSpace(req.CtaTextFa) ? null : req.CtaTextFa.Trim();
        kit.DefaultAspectRatio = string.IsNullOrWhiteSpace(req.DefaultAspectRatio) ? "9:16" : req.DefaultAspectRatio.Trim();
        kit.UpdatedAt = timeProvider.GetUtcNow();

        await db.SaveChangesAsync(ct);

        var clips = await db.OutputClips.AsNoTracking()
            .Where(c => c.DeletedAt == null && c.MaterialKitId == id && c.ShotArchetype != null)
            .GroupBy(c => c.ShotArchetype!)
            .Select(g => new { Archetype = g.Key, Count = g.Count() })
            .ToListAsync(ct);
        var cov = CreateEmptyCoverage();
        foreach (var c in clips) cov[c.Archetype] = c.Count;
        var assetCount = await db.Assets.AsNoTracking().CountAsync(a => a.DeletedAt == null && a.MaterialKitId == id, ct);

        return Result<MaterialKitDto>.Ok(ToDto(kit, cov, assetCount));
    }

    public async Task<Result> DeleteAsync(Guid id, CancellationToken ct = default)
    {
        var kit = await db.MaterialKits.FirstOrDefaultAsync(k => k.Id == id, ct);
        if (kit is null) return Result.NotFound("");

        var reelIds = await db.ReelDrafts.AsNoTracking()
            .Where(r => r.MaterialKitId == id)
            .Select(r => r.Id)
            .ToListAsync(ct);

        db.MaterialKits.Remove(kit);
        await db.SaveChangesAsync(ct);

        var mediaRoot = Path.GetFullPath(storage.Value.MediaRoot);
        foreach (var reelId in reelIds)
        {
            var reelDir = Path.Combine(mediaRoot, "reels", reelId.ToString("N"));
            try { if (Directory.Exists(reelDir)) Directory.Delete(reelDir, recursive: true); } catch { /* best-effort */ }
        }
        return Result.Ok();
    }

    public async Task<Result<EnqueueKitResponse>> EnqueueKitAsync(Guid id, EnqueueKitRequest req, CancellationToken ct = default)
    {
        var kit = await db.MaterialKits.AsNoTracking().FirstOrDefaultAsync(k => k.Id == id, ct);
        if (kit is null) return Result<EnqueueKitResponse>.NotFound("Material kit not found.");

        var t2vTpl = await db.WorkflowTemplates.AsNoTracking().FirstOrDefaultAsync(t => t.Id == req.WorkflowTemplateId, ct);
        if (t2vTpl is null) return Result<EnqueueKitResponse>.NotFound("Workflow template not found.");

        WorkflowTemplate? i2vTpl = null;
        WorkflowTemplateDescriptor? i2vDesc = null;
        if (req.I2vTemplateId.HasValue)
        {
            i2vTpl = await db.WorkflowTemplates.AsNoTracking().FirstOrDefaultAsync(t => t.Id == req.I2vTemplateId.Value, ct);
            if (i2vTpl is null) return Result<EnqueueKitResponse>.NotFound("I2V workflow template not found.");
            i2vDesc = JsonSerializer.Deserialize<WorkflowTemplateDescriptor>(i2vTpl.DescriptorJson, TemplateJsonOptions.Default)!;
        }

        var t2vDesc = JsonSerializer.Deserialize<WorkflowTemplateDescriptor>(t2vTpl.DescriptorJson, TemplateJsonOptions.Default)!;
        var t2vMediaBinding = t2vDesc.Bindings.FirstOrDefault(b => b.Type == "media");
        var t2vRequiresMedia = t2vMediaBinding is not null && t2vMediaBinding.Required;

        var kitAssets = await db.Assets.AsNoTracking()
            .Where(a => a.DeletedAt == null && a.MaterialKitId == id)
            .OrderByDescending(a => a.CreatedAt)
            .ToListAsync(ct);

        var existingClipArchetypes = await db.OutputClips.AsNoTracking()
            .Where(c => c.DeletedAt == null && c.MaterialKitId == id && c.ShotArchetype != null)
            .Select(c => c.ShotArchetype!)
            .Distinct()
            .ToHashSetAsync(ct);

        var seedsCount = Math.Clamp(req.SeedsPerArchetype, 1, 20);
        var projectId = req.ProjectId ?? StudioDefaults.DefaultProjectId;
        var now = timeProvider.GetUtcNow();
        var maxOrder = await db.Jobs.MaxAsync(j => (long?)j.QueueOrder, ct) ?? 0L;

        var jobIds = new List<Guid>();
        var skippedArchetypes = new List<string>();
        var i2vCount = 0;
        var t2vCount = 0;

        var targetArchetypes = await ResolveTargetArchetypesAsync(kit, req.RecipeId, req.Archetypes, ct);

        foreach (var arch in targetArchetypes)
        {
            if (req.OnlyMissingArchetypes && existingClipArchetypes.Contains(arch))
            {
                skippedArchetypes.Add(arch.ToString());
                continue;
            }

            var matchedI2vAsset = i2vTpl is not null
                ? ResolveShowroomImageForArchetype(kitAssets, arch, req.I2vFallbackToAnyKitImage)
                : null;

            var useI2v = i2vTpl is not null && i2vDesc is not null && matchedI2vAsset is not null;
            var activeTpl = useI2v ? i2vTpl! : t2vTpl;
            var activeDesc = useI2v ? i2vDesc! : t2vDesc;
            var activeMediaBinding = activeDesc.Bindings.FirstOrDefault(b => b.Type == "media");
            var hasSeedBinding = activeDesc.Bindings.Any(b => b.Type == "seed");

            Asset? boundAsset = matchedI2vAsset;
            if (!useI2v && t2vMediaBinding is not null)
            {
                boundAsset = kitAssets.FirstOrDefault(a => a.SuggestedArchetype == arch) ?? kitAssets.FirstOrDefault();
                if (t2vRequiresMedia && boundAsset is null)
                {
                    skippedArchetypes.Add(arch.ToString());
                    continue;
                }
            }

            var generated = ArchetypePromptLibrary.Generate(
                kit,
                arch,
                taxonomy.GetShotArchetypeMeta(arch),
                taxonomy.GetMaterialCategoryMeta(kit.Category));
            var customPrompt = req.ArchetypePrompts?.GetValueOrDefault(arch);
            var basePrompt = !string.IsNullOrWhiteSpace(customPrompt) ? customPrompt.Trim() : generated.Prompt;
            var prompt = useI2v ? $"{I2vAnchorPrefix}{basePrompt}" : basePrompt;
            var visualCue = !string.IsNullOrWhiteSpace(customPrompt) ? customPrompt.Trim() : generated.VisualCueSummary;

            for (var s = 0; s < seedsCount; s++)
            {
                var resolvedParams = new Dictionary<string, JsonNode?>(StringComparer.Ordinal)
                {
                    ["prompt"] = JsonValue.Create(prompt)
                };

                if (hasSeedBinding)
                    resolvedParams["seed"] = JsonValue.Create(Random.Shared.NextInt64(1, 9_007_199_254_740_991L));

                var mediaRefs = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
                if (activeMediaBinding is not null && boundAsset is not null)
                    mediaRefs[activeMediaBinding.Name] = [$"{boundAsset.Id:N}.png"];

                try
                {
                    TemplateBinder.Bind(JsonNode.Parse(activeTpl.WorkflowJson)!.AsObject(), activeDesc, resolvedParams, mediaRefs);
                }
                catch (TemplateBindException ex)
                {
                    return Result<EnqueueKitResponse>.Validation(ex.Message);
                }

                maxOrder += 1024L;
                var job = new Job
                {
                    Id = Guid.CreateVersion7(),
                    ProjectId = projectId,
                    TemplateId = activeTpl.Id,
                    ParamsJson = JsonSerializer.Serialize(resolvedParams),
                    Label = $"{kit.NameEn} · {arch}",
                    State = JobState.Pending,
                    QueueOrder = maxOrder,
                    MaxAttempts = queueOpts.Value.MaxAttempts,
                    MaterialKitId = kit.Id,
                    ShotArchetype = arch,
                    VisualCueSummary = visualCue,
                    CreatedAt = now,
                    UpdatedAt = now
                };

                if (activeMediaBinding is not null && boundAsset is not null)
                {
                    job.Assets.Add(new JobAsset
                    {
                        JobId = job.Id,
                        Role = activeMediaBinding.Name,
                        Ordinal = 0,
                        AssetId = boundAsset.Id
                    });
                }

                db.Jobs.Add(job);
                jobIds.Add(job.Id);
                if (useI2v) i2vCount++; else t2vCount++;
            }
        }

        await db.SaveChangesAsync(ct);
        wakeup.Wake();

        foreach (var jid in jobIds)
        {
            await bus.PublishJobChangedAsync(new JobChangedEvent(
                bus.NextSeq(), jid, null, JobState.Pending.ToString(), 0, null, null, maxOrder), ct);
        }

        return Result<EnqueueKitResponse>.Ok(new EnqueueKitResponse(
            jobIds.Count,
            i2vCount,
            t2vCount,
            jobIds,
            skippedArchetypes));
    }

    public byte[] BuildTemplateCsvBytes() => MaterialKitCsvHelper.BuildTemplateCsvBytes();

    public async Task<Result<ImportCsvResponse>> ImportCsvAsync(string csvContent, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(csvContent))
            return Result<ImportCsvResponse>.Validation("CSV content is empty.");

        var rows = MaterialKitCsvHelper.ParseCsv(csvContent);
        if (rows.Count < 2)
            return Result<ImportCsvResponse>.Validation("CSV must contain a header row and at least one data row.");

        var headers = rows[0].Select(h => h.Trim()).ToList();
        var colIndex = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < headers.Count; i++)
        {
            if (!string.IsNullOrEmpty(headers[i]) && !colIndex.ContainsKey(headers[i]))
                colIndex[headers[i]] = i;
        }

        if (!colIndex.ContainsKey("NameEn"))
            return Result<ImportCsvResponse>.Validation("CSV header must include 'NameEn'.");

        var existingBySlug = await db.MaterialKits.ToDictionaryAsync(k => k.Slug, StringComparer.OrdinalIgnoreCase, ct);
        var now = timeProvider.GetUtcNow();
        int createdCount = 0, updatedCount = 0, skippedCount = 0;
        var errors = new List<string>();

        for (var r = 1; r < rows.Count; r++)
        {
            var row = rows[r];
            string Col(string name) =>
                colIndex.TryGetValue(name, out var idx) && idx < row.Count ? row[idx].Trim() : "";

            var nameEn = Col("NameEn");
            if (string.IsNullOrWhiteSpace(nameEn))
            {
                skippedCount++;
                errors.Add($"Row {r + 1}: NameEn is empty.");
                continue;
            }

            var slug = NormalizeSlug(nameEn);
            var nameFa = Col("NameFa");
            var category = ParseCategory(Col("Category"));
            var preferredRecipeId = NullIfBlank(Col("PreferredRecipeId"));
            var hookClaim = NullIfBlank(Col("HookClaimFa"));
            var durabilityClaim = NullIfBlank(Col("DurabilityClaimFa"));
            var useCaseClaim = NullIfBlank(Col("UseCaseClaimFa"));
            var luxuryClaim = NullIfBlank(Col("LuxuryClaimFa"));
            var comparisonClaim = NullIfBlank(Col("ComparisonClaimFa"));
            var ctaFa = NullIfBlank(Col("CtaTextFa"));

            var explicitSellingPoints = NullIfBlank(Col("SellingPoints"));
            var sellingPoints = explicitSellingPoints is not null
                ? explicitSellingPoints
                    .Split(['|', ';', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Where(x => !string.IsNullOrWhiteSpace(x))
                    .ToList()
                : new[] { hookClaim, durabilityClaim, useCaseClaim, luxuryClaim, comparisonClaim }
                    .Where(x => !string.IsNullOrWhiteSpace(x))
                    .Cast<string>()
                    .ToList();

            if (existingBySlug.TryGetValue(slug, out var existing))
            {
                existing.NameEn = nameEn;
                if (!string.IsNullOrWhiteSpace(nameFa)) existing.NameFa = nameFa;
                if (!string.IsNullOrWhiteSpace(Col("Category"))) existing.Category = category;
                if (preferredRecipeId is not null) existing.PreferredRecipeId = preferredRecipeId;
                if (hookClaim is not null) existing.HookClaimFa = hookClaim;
                if (durabilityClaim is not null) existing.DurabilityClaimFa = durabilityClaim;
                if (useCaseClaim is not null) existing.UseCaseClaimFa = useCaseClaim;
                if (luxuryClaim is not null) existing.LuxuryClaimFa = luxuryClaim;
                if (comparisonClaim is not null) existing.ComparisonClaimFa = comparisonClaim;
                if (ctaFa is not null) existing.CtaTextFa = ctaFa;
                if (sellingPoints.Count > 0) existing.SellingPointsJson = JsonSerializer.Serialize(sellingPoints);
                existing.UpdatedAt = now;
                updatedCount++;
            }
            else
            {
                var kit = new MaterialKit
                {
                    Id = Guid.CreateVersion7(),
                    NameEn = nameEn,
                    NameFa = nameFa,
                    Slug = slug,
                    Category = category,
                    PreferredRecipeId = preferredRecipeId,
                    SellingPointsJson = JsonSerializer.Serialize(sellingPoints),
                    HookClaimFa = hookClaim,
                    DurabilityClaimFa = durabilityClaim,
                    UseCaseClaimFa = useCaseClaim,
                    LuxuryClaimFa = luxuryClaim,
                    ComparisonClaimFa = comparisonClaim,
                    CtaTextFa = ctaFa,
                    DefaultAspectRatio = "9:16",
                    CreatedAt = now,
                    UpdatedAt = now
                };
                db.MaterialKits.Add(kit);
                existingBySlug[slug] = kit;
                createdCount++;
            }
        }

        await db.SaveChangesAsync(ct);
        return Result<ImportCsvResponse>.Ok(new ImportCsvResponse(createdCount, updatedCount, skippedCount, errors));
    }

    public async Task<Result<EnqueueBulkKitsResponse>> EnqueueBulkAsync(EnqueueBulkKitsRequest req, CancellationToken ct = default)
    {
        if (req.KitIds is null || req.KitIds.Count == 0)
            return Result<EnqueueBulkKitsResponse>.Validation("KitIds must contain at least one kit.");

        var t2vTpl = await db.WorkflowTemplates.AsNoTracking().FirstOrDefaultAsync(t => t.Id == req.WorkflowTemplateId, ct);
        if (t2vTpl is null) return Result<EnqueueBulkKitsResponse>.NotFound("Workflow template not found.");

        WorkflowTemplate? i2vTpl = null;
        WorkflowTemplateDescriptor? i2vDesc = null;
        if (req.I2vTemplateId.HasValue)
        {
            i2vTpl = await db.WorkflowTemplates.AsNoTracking().FirstOrDefaultAsync(t => t.Id == req.I2vTemplateId.Value, ct);
            if (i2vTpl is null) return Result<EnqueueBulkKitsResponse>.NotFound("I2V workflow template not found.");
            i2vDesc = JsonSerializer.Deserialize<WorkflowTemplateDescriptor>(i2vTpl.DescriptorJson, TemplateJsonOptions.Default)!;
        }

        var t2vDesc = JsonSerializer.Deserialize<WorkflowTemplateDescriptor>(t2vTpl.DescriptorJson, TemplateJsonOptions.Default)!;
        var t2vMediaBinding = t2vDesc.Bindings.FirstOrDefault(b => b.Type == "media");
        var t2vRequiresMedia = t2vMediaBinding is not null && t2vMediaBinding.Required;

        var kits = await db.MaterialKits.AsNoTracking()
            .Where(k => req.KitIds.Contains(k.Id))
            .ToListAsync(ct);
        var kitMap = kits.ToDictionary(k => k.Id);

        var allAssets = await db.Assets.AsNoTracking()
            .Where(a => a.DeletedAt == null && a.MaterialKitId != null && req.KitIds.Contains(a.MaterialKitId.Value))
            .OrderByDescending(a => a.CreatedAt)
            .ToListAsync(ct);

        var existingClipCov = await db.OutputClips.AsNoTracking()
            .Where(c => c.DeletedAt == null && c.MaterialKitId != null && c.ShotArchetype != null && req.KitIds.Contains(c.MaterialKitId.Value))
            .Select(c => new { KitId = c.MaterialKitId!.Value, Arch = c.ShotArchetype! })
            .ToListAsync(ct);

        var cap = Math.Clamp(req.MaxTotalJobs, 1, 500);
        var seedsCount = Math.Clamp(req.SeedsPerArchetype, 1, 10);
        var projectId = req.ProjectId ?? StudioDefaults.DefaultProjectId;
        var now = timeProvider.GetUtcNow();
        var maxOrder = await db.Jobs.MaxAsync(j => (long?)j.QueueOrder, ct) ?? 0L;

        var jobIds = new List<Guid>();
        var perKitSummary = new List<BulkKitSummaryDto>();
        var cappedByLimit = false;
        var i2vCount = 0;
        var t2vCount = 0;

        foreach (var kitId in req.KitIds)
        {
            if (jobIds.Count >= cap)
            {
                cappedByLimit = true;
                break;
            }
            if (!kitMap.TryGetValue(kitId, out var kit))
                continue;

            var kitAssets = allAssets.Where(a => a.MaterialKitId == kitId).ToList();
            var covered = existingClipCov.Where(x => x.KitId == kitId).Select(x => x.Arch).ToHashSet();
            var targetArchetypes = await ResolveTargetArchetypesAsync(kit, null, null, ct);
            var enqueuedForKit = 0;

            foreach (var arch in targetArchetypes)
            {
                if (jobIds.Count >= cap) { cappedByLimit = true; break; }
                if (req.OnlyMissingArchetypes && covered.Contains(arch)) continue;

                var matchedI2vAsset = i2vTpl is not null
                    ? ResolveShowroomImageForArchetype(kitAssets, arch, req.I2vFallbackToAnyKitImage)
                    : null;
                var useI2v = i2vTpl is not null && i2vDesc is not null && matchedI2vAsset is not null;

                var activeTpl = useI2v ? i2vTpl! : t2vTpl;
                var activeDesc = useI2v ? i2vDesc! : t2vDesc;
                var activeMediaBinding = activeDesc.Bindings.FirstOrDefault(b => b.Type == "media");
                var hasSeedBinding = activeDesc.Bindings.Any(b => b.Type == "seed");

                Asset? boundAsset = matchedI2vAsset;
                if (!useI2v && t2vMediaBinding is not null)
                {
                    boundAsset = kitAssets.FirstOrDefault(a => a.SuggestedArchetype == arch) ?? kitAssets.FirstOrDefault();
                    if (t2vRequiresMedia && boundAsset is null) continue;
                }

                var generated = ArchetypePromptLibrary.Generate(
                    kit,
                    arch,
                    taxonomy.GetShotArchetypeMeta(arch),
                    taxonomy.GetMaterialCategoryMeta(kit.Category));
                var prompt = useI2v ? $"{I2vAnchorPrefix}{generated.Prompt}" : generated.Prompt;

                for (var s = 0; s < seedsCount; s++)
                {
                    if (jobIds.Count >= cap) { cappedByLimit = true; break; }

                    var resolvedParams = new Dictionary<string, JsonNode?>(StringComparer.Ordinal)
                    {
                        ["prompt"] = JsonValue.Create(prompt)
                    };
                    if (hasSeedBinding)
                        resolvedParams["seed"] = JsonValue.Create(Random.Shared.NextInt64(1, 9_007_199_254_740_991L));

                    var mediaRefs = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
                    if (activeMediaBinding is not null && boundAsset is not null)
                        mediaRefs[activeMediaBinding.Name] = [$"{boundAsset.Id:N}.png"];

                    try
                    {
                        TemplateBinder.Bind(JsonNode.Parse(activeTpl.WorkflowJson)!.AsObject(), activeDesc, resolvedParams, mediaRefs);
                    }
                    catch (TemplateBindException ex)
                    {
                        return Result<EnqueueBulkKitsResponse>.Validation(ex.Message);
                    }

                    maxOrder += 1024L;
                    var job = new Job
                    {
                        Id = Guid.CreateVersion7(),
                        ProjectId = projectId,
                        TemplateId = activeTpl.Id,
                        ParamsJson = JsonSerializer.Serialize(resolvedParams),
                        Label = $"{kit.NameEn} · {arch}",
                        State = JobState.Pending,
                        QueueOrder = maxOrder,
                        MaxAttempts = queueOpts.Value.MaxAttempts,
                        MaterialKitId = kit.Id,
                        ShotArchetype = arch,
                        VisualCueSummary = generated.VisualCueSummary,
                        CreatedAt = now,
                        UpdatedAt = now
                    };
                    if (activeMediaBinding is not null && boundAsset is not null)
                        job.Assets.Add(new JobAsset { JobId = job.Id, Role = activeMediaBinding.Name, Ordinal = 0, AssetId = boundAsset.Id });

                    db.Jobs.Add(job);
                    jobIds.Add(job.Id);
                    enqueuedForKit++;
                    if (useI2v) i2vCount++; else t2vCount++;
                }
            }

            perKitSummary.Add(new BulkKitSummaryDto(kit.Id, kit.NameEn, enqueuedForKit));
        }

        await db.SaveChangesAsync(ct);
        if (jobIds.Count > 0)
            wakeup.Wake();

        foreach (var jid in jobIds)
        {
            await bus.PublishJobChangedAsync(new JobChangedEvent(
                bus.NextSeq(), jid, null, JobState.Pending.ToString(), 0, null, null, maxOrder), ct);
        }

        return Result<EnqueueBulkKitsResponse>.Ok(new EnqueueBulkKitsResponse(
            jobIds.Count,
            i2vCount,
            t2vCount,
            cappedByLimit,
            jobIds,
            perKitSummary));
    }

    public Dictionary<string, int> CreateEmptyCoverage()
    {
        var dict = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in taxonomy.GetGroup(TaxonomyGroups.ShotArchetype))
            dict[item.Code] = 0;
        return dict;
    }

    public MaterialKitDto ToDto(MaterialKit k, Dictionary<string, int> coverage, int assetCount, IReadOnlyList<string>? i2vReadyArchetypes = null)
    {
        var sellingPoints = JsonSerializer.Deserialize<List<string>>(k.SellingPointsJson) ?? [];
        var activeArchetypes = taxonomy.GetGroup(TaxonomyGroups.ShotArchetype);
        var coveredArchetypes = coverage.Values.Count(v => v > 0);
        return new MaterialKitDto(
            k.Id,
            k.NameEn,
            k.NameFa,
            k.Slug,
            k.Category,
            k.PreferredRecipeId,
            sellingPoints,
            k.HookClaimFa,
            k.DurabilityClaimFa,
            k.UseCaseClaimFa,
            k.LuxuryClaimFa,
            k.ComparisonClaimFa,
            k.CtaTextFa,
            k.DefaultAspectRatio,
            k.CreatedAt,
            k.UpdatedAt,
            coverage,
            coveredArchetypes,
            activeArchetypes.Count,
            coverage.Values.Sum(),
            assetCount,
            i2vReadyArchetypes ?? []);
    }

    public static Asset? ResolveShowroomImageForArchetype(
        IReadOnlyList<Asset> kitAssets,
        string targetArchetype,
        bool fallbackToAnyKitImage)
    {
        var images = kitAssets.Where(a => a.MediaType == MediaType.Image).ToList();
        if (images.Count == 0) return null;

        var exact = images.FirstOrDefault(a => string.Equals(a.SuggestedArchetype, targetArchetype, StringComparison.OrdinalIgnoreCase));
        if (exact is not null) return exact;

        if (!fallbackToAnyKitImage) return null;

        return images.FirstOrDefault(a => string.IsNullOrWhiteSpace(a.SuggestedArchetype) || string.Equals(a.SuggestedArchetype, "HookMacro", StringComparison.OrdinalIgnoreCase));
    }

    public async Task<IReadOnlyList<string>> ResolveTargetArchetypesAsync(
        MaterialKit kit,
        string? recipeId,
        IReadOnlyList<string>? explicitArchetypes,
        CancellationToken ct = default)
    {
        if (explicitArchetypes is { Count: > 0 })
        {
            var parsed = new List<string>();
            foreach (var item in explicitArchetypes)
            {
                var resolved = taxonomy.ResolveCode(TaxonomyGroups.ShotArchetype, item);
                if (resolved is not null && !parsed.Contains(resolved, StringComparer.OrdinalIgnoreCase))
                    parsed.Add(resolved);
            }
            if (parsed.Count > 0) return parsed;
        }

        var targetSlug = (recipeId ?? kit.PreferredRecipeId)?.Trim();
        ReelRecipeEntity? row = null;
        if (!string.IsNullOrWhiteSpace(targetSlug))
            row = await db.ReelRecipes.AsNoTracking().FirstOrDefaultAsync(r => r.Slug == targetSlug && r.IsActive, ct);
        row ??= await db.ReelRecipes.AsNoTracking().Where(r => r.IsActive).OrderBy(r => r.SortOrder).FirstOrDefaultAsync(ct);

        if (row is not null)
        {
            var steps = JsonSerializer.Deserialize<List<ReelRecipeStep>>(row.StepsJson, new JsonSerializerOptions(JsonSerializerDefaults.Web));
            if (steps is { Count: > 0 })
                return steps.Select(s => s.Archetype).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        var recipe = ReelRecipeCatalog.GetOrDefault(recipeId ?? kit.PreferredRecipeId);
        return recipe.Steps.Select(s => s.Archetype).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    private string ParseCategory(string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
            return taxonomy.ResolveCode(TaxonomyGroups.MaterialCategory, value) ?? "Other";
        return "Other";
    }

    private static string? NullIfBlank(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private string NormalizeSlug(string input)
    {
        var lower = input.Trim().ToLowerInvariant();
        var slug = SlugInvalidCharsRegex().Replace(lower, "-").Trim('-');
        return string.IsNullOrEmpty(slug) ? $"kit-{Guid.NewGuid():N}"[..12] : slug;
    }

    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex SlugInvalidCharsRegex();
}
