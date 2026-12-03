using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using ComfyOrchestrator.Api.Features.Assets;
using ComfyOrchestrator.Api.Features.Clips;
using ComfyOrchestrator.Api.Features.Hub;
using ComfyOrchestrator.Api.Features.Queue;
using ComfyOrchestrator.Api.Features.Reels;
using ComfyOrchestrator.Api.Features.Templates;
using ComfyOrchestrator.Api.Infrastructure.Options;
using ComfyOrchestrator.Api.Infrastructure.Persistence;
using ComfyOrchestrator.Api.Infrastructure.Storage;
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
    List<string>? Archetypes = null);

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

            var assetCounts = await db.Assets.AsNoTracking()
                .Where(a => a.DeletedAt == null && a.MaterialKitId != null && kitIds.Contains(a.MaterialKitId.Value))
                .GroupBy(a => a.MaterialKitId!.Value)
                .Select(g => new { KitId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.KitId, x => x.Count, ct);

            var result = kits.Select(k =>
            {
                var cov = CreateEmptyCoverage();
                foreach (var cc in clipCounts.Where(x => x.KitId == k.Id))
                    cov[cc.Archetype.ToString()] = cc.Count;
                return ToDto(k, cov, assetCounts.GetValueOrDefault(k.Id));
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

        group.MapDelete("/{id:guid}", async (Guid id, StudioDbContext db, CancellationToken ct) =>
        {
            var kit = await db.MaterialKits.FirstOrDefaultAsync(k => k.Id == id, ct);
            if (kit is null) return Results.NotFound();

            db.MaterialKits.Remove(kit);
            await db.SaveChangesAsync(ct);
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

            var tpl = await db.WorkflowTemplates.AsNoTracking().FirstOrDefaultAsync(t => t.Id == req.WorkflowTemplateId, ct);
            if (tpl is null) return Results.NotFound(new { error = "Workflow template not found." });

            var desc = JsonSerializer.Deserialize<WorkflowTemplateDescriptor>(tpl.DescriptorJson, TemplateJsonOptions.Default)!;
            var mediaBinding = desc.Bindings.FirstOrDefault(b => b.Type == "media");
            var requiresMedia = mediaBinding is not null && mediaBinding.Required;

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
            var hasSeedBinding = desc.Bindings.Any(b => b.Type == "seed");

            var targetArchetypes = ResolveTargetArchetypes(kit, req.RecipeId, req.Archetypes);

            foreach (var arch in targetArchetypes)
            {
                if (req.OnlyMissingArchetypes && existingClipArchetypes.Contains(arch))
                {
                    skippedArchetypes.Add(arch.ToString());
                    continue;
                }

                var archAssets = kitAssets.Where(a => a.SuggestedArchetype == arch).ToList();
                if (archAssets.Count == 0 && kitAssets.Count > 0)
                    archAssets = [kitAssets[0]];

                if (requiresMedia && archAssets.Count == 0)
                {
                    skippedArchetypes.Add(arch.ToString());
                    continue;
                }

                var generated = ArchetypePromptLibrary.Generate(kit, arch);
                var customPrompt = req.ArchetypePrompts?.GetValueOrDefault(arch.ToString());
                var prompt = !string.IsNullOrWhiteSpace(customPrompt) ? customPrompt.Trim() : generated.Prompt;
                var visualCue = !string.IsNullOrWhiteSpace(customPrompt) ? customPrompt.Trim() : generated.VisualCueSummary;

                var targetsForArch = archAssets.Count > 0 ? archAssets : [null!];
                foreach (var asset in targetsForArch)
                {
                    for (var s = 0; s < seedsCount; s++)
                    {
                        var resolvedParams = new Dictionary<string, JsonNode?>(StringComparer.Ordinal)
                        {
                            ["prompt"] = JsonValue.Create(prompt)
                        };

                        if (hasSeedBinding)
                            resolvedParams["seed"] = JsonValue.Create(Random.Shared.NextInt64(1, 9_007_199_254_740_991L));

                        var mediaRefs = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
                        if (mediaBinding is not null && asset is not null)
                            mediaRefs[mediaBinding.Name] = [$"{asset.Id:N}.png"];

                        try
                        {
                            TemplateBinder.Bind(JsonNode.Parse(tpl.WorkflowJson)!.AsObject(), desc, resolvedParams, mediaRefs);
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
                            TemplateId = tpl.Id,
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

                        if (mediaBinding is not null && asset is not null)
                        {
                            job.Assets.Add(new JobAsset
                            {
                                JobId = job.Id,
                                Role = mediaBinding.Name,
                                Ordinal = 0,
                                AssetId = asset.Id
                            });
                        }

                        db.Jobs.Add(job);
                        jobIds.Add(job.Id);
                    }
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
                jobIds,
                skippedArchetypes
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

    internal static object ToDto(MaterialKit k, Dictionary<string, int> coverage, int assetCount)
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
            assetCount
        };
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
