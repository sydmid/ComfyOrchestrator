using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using ComfyOrchestrator.Api.Features.Assets;
using ComfyOrchestrator.Api.Features.Clips;
using ComfyOrchestrator.Api.Features.Queue;
using ComfyOrchestrator.Api.Features.Reels;
using ComfyOrchestrator.Infrastructure.Persistence;
using ComfyOrchestrator.Infrastructure.Storage;
using ComfyOrchestrator.Application.Abstractions.Events;
using ComfyOrchestrator.Application.Features.MaterialKits;
using ComfyOrchestrator.Application.Features.Templates;
using ComfyOrchestrator.Application.Options;
using ComfyOrchestrator.Infrastructure.Queue;
using ComfyOrchestrator.Domain.Catalogs;
using ComfyOrchestrator.Domain.Entities;
using ComfyOrchestrator.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ComfyOrchestrator.Api.Features.MaterialKits;

public sealed record UpsertMaterialKitRequest(
    string NameEn,
    string NameFa,
    string? Slug = null,
    List<string>? SellingPoints = null,
    string? CtaTextFa = null,
    string? DefaultAspectRatio = "9:16",
    string? Category = null,
    string? PreferredRecipeId = null,
    string? HookClaimFa = null,
    string? DurabilityClaimFa = null,
    string? UseCaseClaimFa = null,
    string? LuxuryClaimFa = null,
    string? ComparisonClaimFa = null);

public sealed record EnqueueKitRequest(
    Guid WorkflowTemplateId,
    int SeedsPerArchetype = 1,
    Dictionary<string, string>? ArchetypePrompts = null,
    bool OnlyMissingArchetypes = true,
    Guid? ProjectId = null,
    string? RecipeId = null,
    List<string>? Archetypes = null,
    Guid? I2vTemplateId = null,
    bool I2vFallbackToAnyKitImage = false);

public sealed record EnqueueBulkKitsRequest(
    List<Guid> KitIds,
    Guid WorkflowTemplateId,
    int SeedsPerArchetype = 1,
    int MaxTotalJobs = 100,
    bool OnlyMissingArchetypes = true,
    Guid? ProjectId = null,
    Guid? I2vTemplateId = null,
    bool I2vFallbackToAnyKitImage = false);

public sealed record ImportCsvBodyRequest(string CsvText);

public static partial class MaterialKitEndpoints
{
    public static readonly ShotArchetype[] AllArchetypes =
    [
        ShotArchetype.HookMacro,
        ShotArchetype.HeroLuxury,
        ShotArchetype.PovDemo,
        ShotArchetype.EdgeStrength,
        ShotArchetype.SwatchGrid,
        ShotArchetype.AmbientCloser,
        ShotArchetype.DramaticReveal,
        ShotArchetype.TortureTest,
        ShotArchetype.MaterialCompare,
        ShotArchetype.BeforeAfterSpace,
        ShotArchetype.HandPickSwatch,
        ShotArchetype.DetailInstall
    ];

    public static IEndpointRouteBuilder MapMaterialKitEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/material-kits");

        group.MapPost("/", async (
            UpsertMaterialKitRequest req,
            StudioDbContext db,
            TimeProvider timeProvider,
            CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(req.NameEn))
                return Results.BadRequest(new { error = "NameEn is required." });

            var slug = NormalizeSlug(string.IsNullOrWhiteSpace(req.Slug) ? req.NameEn : req.Slug);
            if (await db.MaterialKits.AnyAsync(k => k.Slug == slug, ct))
                return Results.Conflict(new { error = $"Material kit with slug '{slug}' already exists." });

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
            return Results.Created($"/api/material-kits/{kit.Id}", ToDto(kit, CreateEmptyCoverage(), 0));
        });

        group.MapGet("/", async (StudioDbContext db, CancellationToken ct) =>
        {
            var kits = await db.MaterialKits.AsNoTracking()
                .OrderByDescending(k => k.CreatedAt)
                .ToListAsync(ct);

            var kitIds = kits.Select(k => k.Id).ToList();

            var clipCounts = await db.OutputClips.AsNoTracking()
                .Where(c => c.DeletedAt == null && c.MaterialKitId != null && c.ShotArchetype != null && kitIds.Contains(c.MaterialKitId.Value))
                .GroupBy(c => new { KitId = c.MaterialKitId!.Value, Archetype = c.ShotArchetype!.Value })
                .Select(g => new { g.Key.KitId, g.Key.Archetype, Count = g.Count() })
                .ToListAsync(ct);

            var assetGroups = await db.Assets.AsNoTracking()
                .Where(a => a.DeletedAt == null && a.MaterialKitId != null && kitIds.Contains(a.MaterialKitId.Value))
                .Select(a => new { KitId = a.MaterialKitId!.Value, a.MediaType, a.SuggestedArchetype })
                .ToListAsync(ct);

            var result = kits.Select(k =>
            {
                var cov = CreateEmptyCoverage();
                foreach (var cc in clipCounts.Where(x => x.KitId == k.Id))
                    cov[cc.Archetype.ToString()] = cc.Count;
                var kitAssetRows = assetGroups.Where(a => a.KitId == k.Id).ToList();
                var i2vReady = kitAssetRows
                    .Where(a => a.MediaType == MediaType.Image && a.SuggestedArchetype.HasValue)
                    .Select(a => a.SuggestedArchetype!.Value.ToString())
                    .Distinct()
                    .ToList();
                return ToDto(k, cov, kitAssetRows.Count, i2vReady);
            });

            return Results.Ok(result);
        });

        group.MapGet("/{id:guid}", async (Guid id, StudioDbContext db, CancellationToken ct) =>
        {
            var kit = await db.MaterialKits.AsNoTracking().FirstOrDefaultAsync(k => k.Id == id, ct);
            if (kit is null) return Results.NotFound();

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
                if (c.ShotArchetype.HasValue)
                    cov[c.ShotArchetype.Value.ToString()] = cov.GetValueOrDefault(c.ShotArchetype.Value.ToString()) + 1;
            }

            return Results.Ok(new
            {
                kit = ToDto(kit, cov, assets.Count),
                assets = assets.Select(a => AssetEndpoints.ToDto(a, [])),
                clips = clips.Select(c => ClipEndpoints.ToDto(c, []))
            });
        });

        group.MapPut("/{id:guid}", async (
            Guid id,
            UpsertMaterialKitRequest req,
            StudioDbContext db,
            TimeProvider timeProvider,
            CancellationToken ct) =>
        {
            var kit = await db.MaterialKits.FirstOrDefaultAsync(k => k.Id == id, ct);
            if (kit is null) return Results.NotFound();

            if (string.IsNullOrWhiteSpace(req.NameEn))
                return Results.BadRequest(new { error = "NameEn is required." });

            var newSlug = NormalizeSlug(string.IsNullOrWhiteSpace(req.Slug) ? req.NameEn : req.Slug);
            if (newSlug != kit.Slug && await db.MaterialKits.AnyAsync(k => k.Slug == newSlug && k.Id != id, ct))
                return Results.Conflict(new { error = $"Material kit with slug '{newSlug}' already exists." });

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
                .GroupBy(c => c.ShotArchetype!.Value)
                .Select(g => new { Archetype = g.Key, Count = g.Count() })
                .ToListAsync(ct);
            var cov = CreateEmptyCoverage();
            foreach (var c in clips) cov[c.Archetype.ToString()] = c.Count;
            var assetCount = await db.Assets.AsNoTracking().CountAsync(a => a.DeletedAt == null && a.MaterialKitId == id, ct);

            return Results.Ok(ToDto(kit, cov, assetCount));
        });

        group.MapDelete("/{id:guid}", async (Guid id, StudioDbContext db, IOptions<StorageOptions> storage, CancellationToken ct) =>
        {
            var kit = await db.MaterialKits.FirstOrDefaultAsync(k => k.Id == id, ct);
            if (kit is null) return Results.NotFound();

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
            return Results.NoContent();
        });

        group.MapPost("/{id:guid}/enqueue-kit", async (
            Guid id,
            EnqueueKitRequest req,
            StudioDbContext db,
            QueueWakeupSignal wakeup,
            IStudioEventBus bus,
            IOptions<QueueOptions> queueOpts,
            TimeProvider timeProvider,
            CancellationToken ct) =>
        {
            var kit = await db.MaterialKits.AsNoTracking().FirstOrDefaultAsync(k => k.Id == id, ct);
            if (kit is null) return Results.NotFound(new { error = "Material kit not found." });

            var t2vTpl = await db.WorkflowTemplates.AsNoTracking().FirstOrDefaultAsync(t => t.Id == req.WorkflowTemplateId, ct);
            if (t2vTpl is null) return Results.NotFound(new { error = "Workflow template not found." });

            WorkflowTemplate? i2vTpl = null;
            WorkflowTemplateDescriptor? i2vDesc = null;
            if (req.I2vTemplateId.HasValue)
            {
                i2vTpl = await db.WorkflowTemplates.AsNoTracking().FirstOrDefaultAsync(t => t.Id == req.I2vTemplateId.Value, ct);
                if (i2vTpl is null) return Results.NotFound(new { error = "I2V workflow template not found." });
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
                .Select(c => c.ShotArchetype!.Value)
                .Distinct()
                .ToHashSetAsync(ct);

            var seedsCount = Math.Clamp(req.SeedsPerArchetype, 1, 20);
            var projectId = req.ProjectId ?? StorageInitializer.DefaultProjectId;
            var now = timeProvider.GetUtcNow();
            var maxOrder = await db.Jobs.MaxAsync(j => (long?)j.QueueOrder, ct) ?? 0L;

            var jobIds = new List<Guid>();
            var skippedArchetypes = new List<string>();
            var i2vCount = 0;
            var t2vCount = 0;

            var targetArchetypes = ResolveTargetArchetypes(kit, req.RecipeId, req.Archetypes);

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

                var generated = ArchetypePromptLibrary.Generate(kit, arch);
                var customPrompt = req.ArchetypePrompts?.GetValueOrDefault(arch.ToString());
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
                        try
                        {
                            TemplateBinder.Bind(JsonNode.Parse(activeTpl.WorkflowJson)!.AsObject(), activeDesc, resolvedParams, mediaRefs);
                        }
                        catch (TemplateBindException ex)
                        {
                            return Results.BadRequest(new { error = ex.Message });
                        }
                    }
                    catch (TemplateBindException ex)
                    {
                        return Results.BadRequest(new { error = $"Template bind failed for {arch}: {ex.Message}" });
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

            return Results.Ok(new
            {
                enqueuedCount = jobIds.Count,
                i2vCount,
                t2vCount,
                jobIds,
                skippedArchetypes
            });
        });

        group.MapGet("/import-template.csv", () =>
        {
            var bytes = MaterialKitCsvHelper.BuildTemplateCsvBytes();
            return Results.File(bytes, "text/csv; charset=utf-8", "material-kits-template.csv");
        });

        group.MapPost("/import-csv", async (
            HttpRequest req,
            StudioDbContext db,
            TimeProvider timeProvider,
            CancellationToken ct) =>
        {
            string csvContent;
            if (req.HasFormContentType)
            {
                var form = await req.ReadFormAsync(ct);
                var file = form.Files.FirstOrDefault();
                if (file is null)
                    return Results.BadRequest(new { error = "Missing CSV file in multipart form." });
                using var reader = new StreamReader(file.OpenReadStream(), System.Text.Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
                csvContent = await reader.ReadToEndAsync(ct);
            }
            else if (req.ContentType?.Contains("application/json", StringComparison.OrdinalIgnoreCase) == true)
            {
                var body = await req.ReadFromJsonAsync<ImportCsvBodyRequest>(ct);
                csvContent = body?.CsvText ?? "";
            }
            else
            {
                using var reader = new StreamReader(req.Body, System.Text.Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
                csvContent = await reader.ReadToEndAsync(ct);
            }

            if (string.IsNullOrWhiteSpace(csvContent))
                return Results.BadRequest(new { error = "CSV content is empty." });

            var rows = MaterialKitCsvHelper.ParseCsv(csvContent);
            if (rows.Count < 2)
                return Results.BadRequest(new { error = "CSV must contain a header row and at least one data row." });

            var headers = rows[0].Select(h => h.Trim()).ToList();
            var colIndex = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < headers.Count; i++)
            {
                if (!string.IsNullOrEmpty(headers[i]) && !colIndex.ContainsKey(headers[i]))
                    colIndex[headers[i]] = i;
            }

            if (!colIndex.ContainsKey("NameEn"))
                return Results.BadRequest(new { error = "CSV header must include 'NameEn'." });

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
            return Results.Ok(new { createdCount, updatedCount, skippedCount, errors });
        }).DisableAntiforgery();

        group.MapPost("/enqueue-bulk", async (
            EnqueueBulkKitsRequest req,
            StudioDbContext db,
            QueueWakeupSignal wakeup,
            IStudioEventBus bus,
            IOptions<QueueOptions> queueOpts,
            TimeProvider timeProvider,
            CancellationToken ct) =>
        {
            if (req.KitIds is null || req.KitIds.Count == 0)
                return Results.BadRequest(new { error = "KitIds must contain at least one kit." });

            var t2vTpl = await db.WorkflowTemplates.AsNoTracking().FirstOrDefaultAsync(t => t.Id == req.WorkflowTemplateId, ct);
            if (t2vTpl is null) return Results.NotFound(new { error = "Workflow template not found." });

            WorkflowTemplate? i2vTpl = null;
            WorkflowTemplateDescriptor? i2vDesc = null;
            if (req.I2vTemplateId.HasValue)
            {
                i2vTpl = await db.WorkflowTemplates.AsNoTracking().FirstOrDefaultAsync(t => t.Id == req.I2vTemplateId.Value, ct);
                if (i2vTpl is null) return Results.NotFound(new { error = "I2V workflow template not found." });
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
                .Select(c => new { KitId = c.MaterialKitId!.Value, Arch = c.ShotArchetype!.Value })
                .ToListAsync(ct);

            var cap = Math.Clamp(req.MaxTotalJobs, 1, 500);
            var seedsCount = Math.Clamp(req.SeedsPerArchetype, 1, 10);
            var projectId = req.ProjectId ?? StorageInitializer.DefaultProjectId;
            var now = timeProvider.GetUtcNow();
            var maxOrder = await db.Jobs.MaxAsync(j => (long?)j.QueueOrder, ct) ?? 0L;

            var jobIds = new List<Guid>();
            var perKitSummary = new List<object>();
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
                var targetArchetypes = ResolveTargetArchetypes(kit, null, null);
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

                    var generated = ArchetypePromptLibrary.Generate(kit, arch);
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
                            return Results.BadRequest(new { error = ex.Message });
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

                perKitSummary.Add(new { kitId = kit.Id, kit.NameEn, enqueued = enqueuedForKit });
            }

            await db.SaveChangesAsync(ct);
            if (jobIds.Count > 0)
                wakeup.Wake();

            foreach (var jid in jobIds)
            {
                await bus.PublishJobChangedAsync(new JobChangedEvent(
                    bus.NextSeq(), jid, null, JobState.Pending.ToString(), 0, null, null, maxOrder), ct);
            }

            return Results.Ok(new
            {
                enqueuedCount = jobIds.Count,
                i2vCount,
                t2vCount,
                cappedByLimit,
                jobIds,
                perKitSummary
            });
        });

        return app;
    }

    internal static Dictionary<string, int> CreateEmptyCoverage()
    {
        var dict = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var arch in AllArchetypes)
            dict[arch.ToString()] = 0;
        return dict;
    }

    internal static object ToDto(MaterialKit k, Dictionary<string, int> coverage, int assetCount, IReadOnlyList<string>? i2vReadyArchetypes = null)
    {
        var sellingPoints = JsonSerializer.Deserialize<List<string>>(k.SellingPointsJson) ?? [];
        var coveredArchetypes = coverage.Values.Count(v => v > 0);
        return new
        {
            k.Id,
            k.NameEn,
            k.NameFa,
            k.Slug,
            category = k.Category.ToString(),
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
            totalArchetypes = AllArchetypes.Length,
            totalClips = coverage.Values.Sum(),
            assetCount,
            i2vReadyArchetypes = i2vReadyArchetypes ?? []
        };
    }

    internal const string I2vAnchorPrefix =
        "Preserve the exact material texture, color, and pattern from the input reference image without altering surface details. ";

    internal static Asset? ResolveShowroomImageForArchetype(
        IReadOnlyList<Asset> kitAssets,
        ShotArchetype targetArchetype,
        bool fallbackToAnyKitImage)
    {
        var images = kitAssets.Where(a => a.MediaType == MediaType.Image).ToList();
        if (images.Count == 0) return null;

        var exact = images.FirstOrDefault(a => a.SuggestedArchetype == targetArchetype);
        if (exact is not null) return exact;

        if (!fallbackToAnyKitImage) return null;

        return images.FirstOrDefault(a => a.SuggestedArchetype == null || a.SuggestedArchetype == ShotArchetype.HookMacro);
    }

    internal static IReadOnlyList<ShotArchetype> ResolveTargetArchetypes(
        MaterialKit kit,
        string? recipeId,
        IReadOnlyList<string>? explicitArchetypes)
    {
        if (explicitArchetypes is { Count: > 0 })
        {
            var parsed = new List<ShotArchetype>();
            foreach (var item in explicitArchetypes)
            {
                if (Enum.TryParse<ShotArchetype>(item, true, out var arch) && !parsed.Contains(arch))
                    parsed.Add(arch);
            }
            if (parsed.Count > 0) return parsed;
        }

        var recipe = ReelRecipeCatalog.GetOrDefault(recipeId ?? kit.PreferredRecipeId);
        return recipe.Steps.Select(s => s.Archetype).Distinct().ToList();
    }

    internal static MaterialCategory ParseCategory(string? value)
    {
        if (!string.IsNullOrWhiteSpace(value) && Enum.TryParse<MaterialCategory>(value.Trim(), true, out var cat))
            return cat;
        return MaterialCategory.Other;
    }

    internal static string? NullIfBlank(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string NormalizeSlug(string input)
    {
        var lower = input.Trim().ToLowerInvariant();
        var slug = SlugInvalidCharsRegex().Replace(lower, "-").Trim('-');
        return string.IsNullOrEmpty(slug) ? $"kit-{Guid.NewGuid():N}"[..12] : slug;
    }

    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex SlugInvalidCharsRegex();
}
