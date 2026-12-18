using ComfyOrchestrator.Infrastructure.Media;
using ComfyOrchestrator.Infrastructure.Persistence;
using ComfyOrchestrator.Application.Abstractions.Media;
using ComfyOrchestrator.Application.Options;
using ComfyOrchestrator.Domain.Entities;
using ComfyOrchestrator.Domain.Enums;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ComfyOrchestrator.Api.Features.Assets;

public sealed record PatchAssetRequest(
    string? Label = null,
    List<string>? Tags = null,
    Guid? MaterialKitId = null,
    bool ClearMaterialKit = false,
    string? SuggestedArchetype = null,
    bool ClearSuggestedArchetype = false,
    bool? IsReusableMotionRef = null,
    Guid? SceneBoardId = null,
    bool ClearSceneBoard = false,
    Guid? LookbookSubjectId = null,
    bool ClearLookbookSubject = false,
    string? ShotCode = null);
public sealed record ExtractFrameRequest(Guid ClipId, int AtMs = 0);

public static class AssetEndpoints
{
    public static IEndpointRouteBuilder MapAssetEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/assets");

        group.MapPost("/", async (
            HttpRequest req,
            AssetService assetService,
            StudioDbContext db,
            CancellationToken ct) =>
        {
            var maxFeature = req.HttpContext.Features.Get<IHttpMaxRequestBodySizeFeature>();
            if (maxFeature is { IsReadOnly: false })
                maxFeature.MaxRequestBodySize = 512L * 1024 * 1024; // 512 MB for Phase-2 video refs

            if (!req.HasFormContentType)
                return Results.BadRequest(new { error = "Expected multipart/form-data." });

            var form = await req.ReadFormAsync(ct);
            var files = form.Files;
            if (files.Count == 0)
                return Results.BadRequest(new { error = "No file uploaded." });

            Guid? projectId = null;
            if (Guid.TryParse(form["projectId"].FirstOrDefault(), out var pid))
                projectId = pid;

            Guid? materialKitId = null;
            if (Guid.TryParse(form["materialKitId"].FirstOrDefault(), out var mkid))
                materialKitId = mkid;

            ShotArchetype? suggestedArchetype = null;
            if (Enum.TryParse<ShotArchetype>(form["suggestedArchetype"].FirstOrDefault(), true, out var arch))
                suggestedArchetype = arch;

            var isReusableMotionRef = string.Equals(form["isReusableMotionRef"].FirstOrDefault(), "true", StringComparison.OrdinalIgnoreCase);

            Guid? sceneBoardId = null;
            if (Guid.TryParse(form["sceneBoardId"].FirstOrDefault(), out var sbid))
                sceneBoardId = sbid;

            Guid? lookbookSubjectId = null;
            if (Guid.TryParse(form["lookbookSubjectId"].FirstOrDefault(), out var lbid))
                lookbookSubjectId = lbid;

            var shotCode = form["shotCode"].FirstOrDefault();
            if (string.IsNullOrWhiteSpace(shotCode)) shotCode = null;

            var created = new List<object>();
            foreach (var file in files)
            {
                await using var stream = file.OpenReadStream();
                var asset = await assetService.SaveStreamAsync(
                    stream,
                    file.FileName,
                    file.ContentType ?? "application/octet-stream",
                    projectId,
                    AssetOrigin.Upload,
                    ct: ct);
                if (materialKitId.HasValue || suggestedArchetype.HasValue || isReusableMotionRef || sceneBoardId.HasValue || lookbookSubjectId.HasValue || shotCode is not null)
                {
                    await db.Assets
                        .Where(x => x.Id == asset.Id)
                        .ExecuteUpdateAsync(s => s
                            .SetProperty(x => x.MaterialKitId, materialKitId ?? asset.MaterialKitId)
                            .SetProperty(x => x.SuggestedArchetype, suggestedArchetype ?? asset.SuggestedArchetype)
                            .SetProperty(x => x.IsReusableMotionRef, isReusableMotionRef || asset.IsReusableMotionRef)
                            .SetProperty(x => x.SceneBoardId, sceneBoardId ?? asset.SceneBoardId)
                            .SetProperty(x => x.LookbookSubjectId, lookbookSubjectId ?? asset.LookbookSubjectId)
                            .SetProperty(x => x.ShotCode, shotCode ?? asset.ShotCode), ct);
                    asset.MaterialKitId = materialKitId ?? asset.MaterialKitId;
                    asset.SuggestedArchetype = suggestedArchetype ?? asset.SuggestedArchetype;
                    asset.IsReusableMotionRef = isReusableMotionRef || asset.IsReusableMotionRef;
                    asset.SceneBoardId = sceneBoardId ?? asset.SceneBoardId;
                    asset.LookbookSubjectId = lookbookSubjectId ?? asset.LookbookSubjectId;
                    asset.ShotCode = shotCode ?? asset.ShotCode;
                }
                created.Add(ToDto(asset, []));
            }

            return created.Count == 1
                ? Results.Created($"/api/assets/{((dynamic)created[0]).Id}", created[0])
                : Results.Ok(created);
        }).DisableAntiforgery();

        group.MapGet("/", async (
            StudioDbContext db,
            string? mediaType,
            Guid? materialKitId,
            Guid? sceneBoardId,
            string? q,
            string? tag,
            Guid? cursor,
            int? limit,
            CancellationToken ct) =>
        {
            var take = Math.Clamp(limit ?? 60, 1, 200);
            var query = db.Assets.AsNoTracking().Where(a => a.DeletedAt == null);

            if (!string.IsNullOrWhiteSpace(mediaType) && Enum.TryParse<MediaType>(mediaType, true, out var mt))
                query = query.Where(a => a.MediaType == mt);

            if (materialKitId.HasValue)
                query = query.Where(a => a.MaterialKitId == materialKitId.Value);

            if (sceneBoardId.HasValue)
                query = query.Where(a => a.SceneBoardId == sceneBoardId.Value);

            if (!string.IsNullOrWhiteSpace(q))
            {
                var term = q.Trim();
                query = query.Where(a => a.OriginalFileName.Contains(term) || (a.Label != null && a.Label.Contains(term)));
            }

            if (!string.IsNullOrWhiteSpace(tag))
            {
                var tagIds = db.Tags.Where(t => t.Name == tag).Select(t => t.Id);
                var assetIds = db.AssetTags.Where(at => tagIds.Contains(at.TagId)).Select(at => at.AssetId);
                query = query.Where(a => assetIds.Contains(a.Id));
            }

            if (cursor.HasValue)
                query = query.Where(a => a.Id.CompareTo(cursor.Value) < 0);

            var items = await query.OrderByDescending(a => a.Id).Take(take + 1).ToListAsync(ct);
            var hasMore = items.Count > take;
            if (hasMore) items.RemoveAt(items.Count - 1);

            var ids = items.Select(i => i.Id).ToList();
            var tagMap = await db.AssetTags
                .Where(at => ids.Contains(at.AssetId))
                .Join(db.Tags, at => at.TagId, t => t.Id, (at, t) => new { at.AssetId, t.Name })
                .GroupBy(x => x.AssetId)
                .ToDictionaryAsync(g => g.Key, g => g.Select(x => x.Name).ToList(), ct);

            var nextCursor = hasMore ? items[^1].Id : (Guid?)null;
            return Results.Ok(new
            {
                items = items.Select(a => ToDto(a, tagMap.GetValueOrDefault(a.Id) ?? [])),
                nextCursor
            });
        });

        group.MapGet("/{id:guid}", async (Guid id, StudioDbContext db, CancellationToken ct) =>
        {
            var a = await db.Assets.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && x.DeletedAt == null, ct);
            if (a is null) return Results.NotFound();
            var tags = await db.AssetTags
                .Where(at => at.AssetId == id)
                .Join(db.Tags, at => at.TagId, t => t.Id, (_, t) => t.Name)
                .ToListAsync(ct);
            return Results.Ok(ToDto(a, tags));
        });

        group.MapPatch("/{id:guid}", async (Guid id, PatchAssetRequest req, StudioDbContext db, CancellationToken ct) =>
        {
            var a = await db.Assets.FirstOrDefaultAsync(x => x.Id == id && x.DeletedAt == null, ct);
            if (a is null) return Results.NotFound();

            if (req.Label is not null) a.Label = req.Label;
            if (req.ClearMaterialKit) a.MaterialKitId = null;
            else if (req.MaterialKitId.HasValue) a.MaterialKitId = req.MaterialKitId.Value;
            if (req.ClearSuggestedArchetype) a.SuggestedArchetype = null;
            else if (!string.IsNullOrWhiteSpace(req.SuggestedArchetype) && Enum.TryParse<ShotArchetype>(req.SuggestedArchetype, true, out var arch)) a.SuggestedArchetype = arch;
            if (req.IsReusableMotionRef.HasValue) a.IsReusableMotionRef = req.IsReusableMotionRef.Value;
            if (req.ClearSceneBoard) a.SceneBoardId = null;
            else if (req.SceneBoardId.HasValue) a.SceneBoardId = req.SceneBoardId.Value;
            if (req.ClearLookbookSubject) a.LookbookSubjectId = null;
            else if (req.LookbookSubjectId.HasValue) a.LookbookSubjectId = req.LookbookSubjectId.Value;
            if (req.ShotCode is not null) a.ShotCode = string.IsNullOrWhiteSpace(req.ShotCode) ? null : req.ShotCode.Trim();

            if (req.Tags is not null)
            {
                var existing = await db.AssetTags.Where(at => at.AssetId == id).ToListAsync(ct);
                db.AssetTags.RemoveRange(existing);

                foreach (var name in req.Tags.Select(t => t.Trim()).Where(t => t.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    var tag = await db.Tags.FirstOrDefaultAsync(t => t.Name == name, ct);
                    if (tag is null)
                    {
                        tag = new Tag { Id = Guid.CreateVersion7(), Name = name };
                        db.Tags.Add(tag);
                    }
                    db.AssetTags.Add(new AssetTag { AssetId = id, TagId = tag.Id });
                }
            }

            await db.SaveChangesAsync(ct);
            var tags = await db.AssetTags.Where(at => at.AssetId == id).Join(db.Tags, at => at.TagId, t => t.Id, (_, t) => t.Name).ToListAsync(ct);
            return Results.Ok(ToDto(a, tags));
        });

        group.MapDelete("/{id:guid}", async (Guid id, StudioDbContext db, TimeProvider timeProvider, CancellationToken ct) =>
        {
            var a = await db.Assets.FirstOrDefaultAsync(x => x.Id == id && x.DeletedAt == null, ct);
            if (a is null) return Results.NotFound();

            var activeStates = new[] { JobState.Pending, JobState.PreparingAssets, JobState.Submitted, JobState.Running, JobState.Ingesting };
            var inUse = await db.JobAssets
                .AnyAsync(ja => ja.AssetId == id && activeStates.Contains(ja.Job!.State), ct);
            if (inUse)
                return Results.Conflict(new { error = "Asset is referenced by an active or pending job." });

            a.DeletedAt = timeProvider.GetUtcNow();
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        group.MapGet("/{id:guid}/content", async (Guid id, StudioDbContext db, IOptions<StorageOptions> storage, CancellationToken ct) =>
        {
            var a = await db.Assets.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && x.DeletedAt == null, ct);
            if (a is null) return Results.NotFound();
            var abs = Path.Combine(Path.GetFullPath(storage.Value.MediaRoot), a.StoragePath);
            if (!File.Exists(abs)) return Results.NotFound();
            return Results.File(abs, a.MimeType, enableRangeProcessing: true);
        });

        group.MapGet("/{id:guid}/thumb", async (Guid id, StudioDbContext db, IOptions<StorageOptions> storage, CancellationToken ct) =>
        {
            var a = await db.Assets.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && x.DeletedAt == null, ct);
            if (a is null || string.IsNullOrEmpty(a.ThumbPath)) return Results.NotFound();
            var abs = Path.Combine(Path.GetFullPath(storage.Value.MediaRoot), a.ThumbPath);
            if (!File.Exists(abs)) return Results.NotFound();
            return Results.File(abs, "image/jpeg");
        });

        group.MapPost("/from-clip", async (
            ExtractFrameRequest req,
            StudioDbContext db,
            IMediaTool mediaTool,
            AssetService assetService,
            IOptions<StorageOptions> storage,
            CancellationToken ct) =>
        {
            var clip = await db.OutputClips.AsNoTracking()
                .FirstOrDefaultAsync(c => c.Id == req.ClipId && c.DeletedAt == null, ct);
            if (clip is null) return Results.NotFound(new { error = "Clip not found." });

            var root = Path.GetFullPath(storage.Value.MediaRoot);
            var videoAbs = Path.Combine(root, clip.StoragePath);
            if (!File.Exists(videoAbs)) return Results.NotFound(new { error = "Clip video file missing." });

            var tmpPng = Path.Combine(root, "tmp", $"{Guid.NewGuid():N}.png");
            try
            {
                await mediaTool.ExtractFrameAsync(videoAbs, Math.Max(0, req.AtMs), tmpPng, ct);
                await using var fs = File.OpenRead(tmpPng);
                var asset = await assetService.SaveStreamAsync(
                    fs,
                    $"frame_{clip.Id:N}_{req.AtMs}ms.png",
                    "image/png",
                    clip.ProjectId,
                    AssetOrigin.ExtractedFromClip,
                    clip.Id,
                    req.AtMs,
                    ct);
                return Results.Created($"/api/assets/{asset.Id}", ToDto(asset, []));
            }
            finally
            {
                try { if (File.Exists(tmpPng)) File.Delete(tmpPng); } catch { /* ignore */ }
            }
        });

        return app;
    }

    internal static object ToDto(Asset a, List<string> tags) => new
    {
        a.Id,
        a.ProjectId,
        mediaType = a.MediaType.ToString(),
        a.OriginalFileName,
        a.Sha256,
        a.SizeBytes,
        a.MimeType,
        a.Width,
        a.Height,
        a.DurationMs,
        a.Fps,
        a.HasAudio,
        a.AudioChannels,
        origin = a.Origin.ToString(),
        a.DerivedFromClipId,
        a.DerivedAtMs,
        a.Label,
        a.MaterialKitId,
        suggestedArchetype = a.SuggestedArchetype?.ToString(),
        a.IsReusableMotionRef,
        a.SceneBoardId,
        a.LookbookSubjectId,
        a.ShotCode,
        a.CreatedAt,
        contentUrl = $"/api/assets/{a.Id}/content",
        thumbUrl = string.IsNullOrEmpty(a.ThumbPath) ? null : $"/api/assets/{a.Id}/thumb",
        tags
    };
}
