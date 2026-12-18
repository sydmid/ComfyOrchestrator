using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using ComfyOrchestrator.Api.Features.Assets;
using ComfyOrchestrator.Api.Features.Queue;
using ComfyOrchestrator.Infrastructure.Media;
using ComfyOrchestrator.Infrastructure.Persistence;
using ComfyOrchestrator.Application.Abstractions.Events;
using ComfyOrchestrator.Application.Abstractions.Media;
using ComfyOrchestrator.Application.Features.Templates;
using ComfyOrchestrator.Application.Options;
using ComfyOrchestrator.Infrastructure.Queue;
using ComfyOrchestrator.Domain.Entities;
using ComfyOrchestrator.Domain.Enums;
using ComfyOrchestrator.Domain.Services;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ComfyOrchestrator.Api.Features.Clips;

public sealed record PatchClipRequest(
    string? Status = null,
    string? Note = null,
    string? PublishedUrl = null,
    List<string>? Tags = null,
    Guid? MaterialKitId = null,
    bool ClearMaterialKit = false,
    string? ShotArchetype = null,
    bool ClearShotArchetype = false,
    string? VisualCueSummary = null,
    Guid? SceneBoardId = null,
    bool ClearSceneBoard = false,
    Guid? LookbookSubjectId = null,
    bool ClearLookbookSubject = false,
    string? ShotCode = null);

public sealed record BulkClipsRequest(
    List<Guid> Ids,
    string? Status = null,
    string? AddTag = null,
    Guid? CollectionId = null);

public sealed record RerunClipRequest(
    string? Seed = "new",
    Dictionary<string, JsonNode?>? Overrides = null);

public sealed record ClipExtractFrameRequest(int AtMs = 0);

public sealed record ClipPageResponse(
    IReadOnlyList<object> Items,
    string? NextCursor,
    bool HasMore);

public static class ClipEndpoints
{
    public static IEndpointRouteBuilder MapClipEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/clips");

        group.MapGet("/", async (
            StudioDbContext db,
            string? status,
            string? mediaType,
            string? tag,
            Guid? collection,
            Guid? project,
            string? templateKey,
            Guid? materialKitId,
            Guid? sceneBoardId,
            string? shotArchetype,
            string? q,
            string? sort,
            Guid? cursor,
            int? limit,
            CancellationToken ct) =>
        {
            var take = Math.Clamp(limit ?? 48, 1, 200);
            var query = ApplyClipFilters(
                db.OutputClips.AsNoTracking().Where(c => c.DeletedAt == null),
                db,
                status,
                mediaType,
                tag,
                collection,
                project,
                templateKey,
                materialKitId,
                sceneBoardId,
                shotArchetype,
                q);

            if (cursor.HasValue)
                query = query.Where(c => c.Id.CompareTo(cursor.Value) < 0);

            query = string.Equals(sort, "statusChanged", StringComparison.OrdinalIgnoreCase)
                ? query.OrderByDescending(c => c.StatusChangedAt).ThenByDescending(c => c.Id)
                : query.OrderByDescending(c => c.Id);

            var items = await query.Take(take + 1).ToListAsync(ct);
            var hasMore = items.Count > take;
            if (hasMore) items.RemoveAt(items.Count - 1);

            var ids = items.Select(c => c.Id).ToList();
            var tagMap = await db.ClipTags
                .Where(x => ids.Contains(x.ClipId))
                .Join(db.Tags, x => x.TagId, t => t.Id, (x, t) => new { x.ClipId, t.Name })
                .GroupBy(x => x.ClipId)
                .ToDictionaryAsync(g => g.Key, g => g.Select(x => x.Name).ToList(), ct);

            // Status counts across all non-deleted clips
            var statusCounts = await db.OutputClips.AsNoTracking()
                .Where(c => c.DeletedAt == null)
                .GroupBy(c => c.Status)
                .Select(g => new { status = g.Key.ToString(), count = g.Count() })
                .ToDictionaryAsync(x => x.status, x => x.count, ct);

            var nextCursor = hasMore ? items[^1].Id : (Guid?)null;
            return Results.Ok(new
            {
                items = items.Select(c => ToDto(c, tagMap.GetValueOrDefault(c.Id) ?? [])),
                nextCursor,
                statusCounts
            });
        });

        group.MapGet("/paged", async (
            StudioDbContext db,
            string? status,
            string? mediaType,
            string? tag,
            Guid? collection,
            Guid? collectionId,
            Guid? project,
            string? templateKey,
            Guid? materialKitId,
            Guid? sceneBoardId,
            string? shotArchetype,
            string? q,
            string? cursor,
            int? limit,
            CancellationToken ct) =>
        {
            var take = Math.Clamp(limit ?? 48, 1, 100);
            DateTimeOffset? cursorTs = null;
            Guid? cursorId = null;

            if (!string.IsNullOrWhiteSpace(cursor))
            {
                if (!TryDecodeCursor(cursor, out var parsedTs, out var parsedId))
                    return Results.BadRequest(new { error = "Invalid pagination cursor." });
                cursorTs = parsedTs;
                cursorId = parsedId;
            }

            var query = ApplyClipFilters(
                db.OutputClips.AsNoTracking().Where(c => c.DeletedAt == null),
                db,
                status,
                mediaType,
                tag,
                collection ?? collectionId,
                project,
                templateKey,
                materialKitId,
                sceneBoardId,
                shotArchetype,
                q);

            if (cursorTs.HasValue && cursorId.HasValue)
            {
                var ts = cursorTs.Value;
                var cid = cursorId.Value;
                query = query.Where(c => c.IngestedAt < ts || (c.IngestedAt == ts && c.Id.CompareTo(cid) < 0));
            }

            query = query.OrderByDescending(c => c.IngestedAt).ThenByDescending(c => c.Id);

            var items = await query.Take(take + 1).ToListAsync(ct);
            var hasMore = items.Count > take;
            if (hasMore) items.RemoveAt(items.Count - 1);

            var ids = items.Select(c => c.Id).ToList();
            var tagMap = await db.ClipTags
                .Where(x => ids.Contains(x.ClipId))
                .Join(db.Tags, x => x.TagId, t => t.Id, (x, t) => new { x.ClipId, t.Name })
                .GroupBy(x => x.ClipId)
                .ToDictionaryAsync(g => g.Key, g => g.Select(x => x.Name).ToList(), ct);

            var nextCursor = hasMore ? EncodeCursor(items[^1].IngestedAt, items[^1].Id) : null;
            var dtos = items.Select(c => ToDto(c, tagMap.GetValueOrDefault(c.Id) ?? [])).ToList();
            return Results.Ok(new ClipPageResponse(dtos, nextCursor, hasMore));
        });

        group.MapGet("/{id:guid}", async (Guid id, StudioDbContext db, CancellationToken ct) =>
        {
            var c = await db.OutputClips.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && x.DeletedAt == null, ct);
            if (c is null) return Results.NotFound();

            var tags = await db.ClipTags
                .Where(x => x.ClipId == id)
                .Join(db.Tags, x => x.TagId, t => t.Id, (_, t) => t.Name)
                .ToListAsync(ct);

            var children = await db.OutputClips.AsNoTracking()
                .Where(x => x.ParentClipId == id && x.DeletedAt == null)
                .Select(x => new { x.Id, x.Seed, posterUrl = $"/api/clips/{x.Id}/poster", x.IngestedAt })
                .ToListAsync(ct);

            return Results.Ok(new
            {
                clip = ToDto(c, tags),
                children
            });
        });

        group.MapPatch("/{id:guid}", async (Guid id, PatchClipRequest req, StudioDbContext db, TimeProvider timeProvider, CancellationToken ct) =>
        {
            var c = await db.OutputClips.FirstOrDefaultAsync(x => x.Id == id && x.DeletedAt == null, ct);
            if (c is null) return Results.NotFound();

            var now = timeProvider.GetUtcNow();
            if (!string.IsNullOrWhiteSpace(req.Status) && Enum.TryParse<ClipStatus>(req.Status, true, out var st))
            {
                c.Status = st;
                c.StatusChangedAt = now;
                if (st == ClipStatus.Published && c.PublishedAt is null)
                    c.PublishedAt = now;
            }

            if (req.Note is not null) c.Note = req.Note;
            if (req.PublishedUrl is not null) c.PublishedUrl = req.PublishedUrl;
            if (req.ClearMaterialKit) c.MaterialKitId = null;
            else if (req.MaterialKitId.HasValue) c.MaterialKitId = req.MaterialKitId.Value;
            if (req.ClearShotArchetype) c.ShotArchetype = null;
            else if (!string.IsNullOrWhiteSpace(req.ShotArchetype) && Enum.TryParse<ShotArchetype>(req.ShotArchetype, true, out var arch)) c.ShotArchetype = arch;
            if (req.VisualCueSummary is not null) c.VisualCueSummary = req.VisualCueSummary;
            if (req.ClearSceneBoard) c.SceneBoardId = null;
            else if (req.SceneBoardId.HasValue) c.SceneBoardId = req.SceneBoardId.Value;
            if (req.ClearLookbookSubject) c.LookbookSubjectId = null;
            else if (req.LookbookSubjectId.HasValue) c.LookbookSubjectId = req.LookbookSubjectId.Value;
            if (req.ShotCode is not null) c.ShotCode = string.IsNullOrWhiteSpace(req.ShotCode) ? null : req.ShotCode.Trim();

            if (req.Tags is not null)
            {
                var existing = await db.ClipTags.Where(x => x.ClipId == id).ToListAsync(ct);
                db.ClipTags.RemoveRange(existing);
                foreach (var name in req.Tags.Select(t => t.Trim()).Where(t => t.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    var tag = await db.Tags.FirstOrDefaultAsync(t => t.Name == name, ct);
                    if (tag is null)
                    {
                        tag = new Tag { Id = Guid.CreateVersion7(), Name = name };
                        db.Tags.Add(tag);
                    }
                    db.ClipTags.Add(new ClipTag { ClipId = id, TagId = tag.Id });
                }
            }

            await db.SaveChangesAsync(ct);
            var tags = await db.ClipTags.Where(x => x.ClipId == id).Join(db.Tags, x => x.TagId, t => t.Id, (_, t) => t.Name).ToListAsync(ct);
            return Results.Ok(ToDto(c, tags));
        });

        group.MapPost("/bulk", async (BulkClipsRequest req, StudioDbContext db, TimeProvider timeProvider, CancellationToken ct) =>
        {
            if (req.Ids.Count == 0) return Results.Ok(new { updated = 0 });
            var clips = await db.OutputClips.Where(c => req.Ids.Contains(c.Id) && c.DeletedAt == null).ToListAsync(ct);
            var now = timeProvider.GetUtcNow();

            if (!string.IsNullOrWhiteSpace(req.Status) && Enum.TryParse<ClipStatus>(req.Status, true, out var st))
            {
                foreach (var c in clips)
                {
                    c.Status = st;
                    c.StatusChangedAt = now;
                    if (st == ClipStatus.Published && c.PublishedAt is null)
                        c.PublishedAt = now;
                }
            }

            if (!string.IsNullOrWhiteSpace(req.AddTag))
            {
                var tagName = req.AddTag.Trim();
                var tag = await db.Tags.FirstOrDefaultAsync(t => t.Name == tagName, ct);
                if (tag is null)
                {
                    tag = new Tag { Id = Guid.CreateVersion7(), Name = tagName };
                    db.Tags.Add(tag);
                }
                var existingClipIds = await db.ClipTags
                    .Where(x => x.TagId == tag.Id && req.Ids.Contains(x.ClipId))
                    .Select(x => x.ClipId)
                    .ToHashSetAsync(ct);
                foreach (var c in clips)
                {
                    if (!existingClipIds.Contains(c.Id))
                        db.ClipTags.Add(new ClipTag { ClipId = c.Id, TagId = tag.Id });
                }
            }

            if (req.CollectionId.HasValue)
            {
                var existingInCol = await db.CollectionClips
                    .Where(cc => cc.CollectionId == req.CollectionId.Value && req.Ids.Contains(cc.ClipId))
                    .Select(cc => cc.ClipId)
                    .ToHashSetAsync(ct);
                foreach (var c in clips)
                {
                    if (!existingInCol.Contains(c.Id))
                        db.CollectionClips.Add(new CollectionClip { CollectionId = req.CollectionId.Value, ClipId = c.Id, AddedAt = now });
                }
            }

            await db.SaveChangesAsync(ct);
            return Results.Ok(new { updated = clips.Count });
        });

        group.MapDelete("/{id:guid}", async (Guid id, StudioDbContext db, TimeProvider timeProvider, CancellationToken ct) =>
        {
            var c = await db.OutputClips.FirstOrDefaultAsync(x => x.Id == id && x.DeletedAt == null, ct);
            if (c is null) return Results.NotFound();
            c.DeletedAt = timeProvider.GetUtcNow();
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        group.MapGet("/{id:guid}/video", async (Guid id, StudioDbContext db, IOptions<StorageOptions> storage, CancellationToken ct) =>
        {
            var c = await db.OutputClips.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && x.DeletedAt == null, ct);
            if (c is null) return Results.NotFound();
            var abs = Path.Combine(Path.GetFullPath(storage.Value.MediaRoot), c.StoragePath);
            if (!File.Exists(abs)) return Results.NotFound();
            return Results.File(abs, ResolveMimeType(c), enableRangeProcessing: true);
        });

        group.MapGet("/{id:guid}/media", async (Guid id, StudioDbContext db, IOptions<StorageOptions> storage, CancellationToken ct) =>
        {
            var c = await db.OutputClips.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && x.DeletedAt == null, ct);
            if (c is null) return Results.NotFound();
            var abs = Path.Combine(Path.GetFullPath(storage.Value.MediaRoot), c.StoragePath);
            if (!File.Exists(abs)) return Results.NotFound();
            return Results.File(abs, ResolveMimeType(c), enableRangeProcessing: true);
        });

        group.MapGet("/{id:guid}/poster", async (Guid id, StudioDbContext db, IOptions<StorageOptions> storage, CancellationToken ct) =>
        {
            var c = await db.OutputClips.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && x.DeletedAt == null, ct);
            if (c is null) return Results.NotFound();
            var abs = Path.Combine(Path.GetFullPath(storage.Value.MediaRoot), c.PosterPath);
            if (!File.Exists(abs)) return Results.NotFound();
            return Results.File(abs, "image/jpeg");
        });

        group.MapGet("/{id:guid}/provenance", async (Guid id, StudioDbContext db, CancellationToken ct) =>
        {
            var c = await db.OutputClips.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && x.DeletedAt == null, ct);
            if (c is null) return Results.NotFound();

            var job = await db.Jobs.AsNoTracking()
                .Include(j => j.Assets).ThenInclude(ja => ja.Asset)
                .FirstOrDefaultAsync(j => j.Id == c.JobId, ct);
            var run = await db.JobRuns.AsNoTracking().FirstOrDefaultAsync(r => r.Id == c.JobRunId, ct);

            return Results.Ok(new
            {
                clipId = c.Id,
                c.TemplateKey,
                c.TemplateVersion,
                c.Prompt,
                c.Seed,
                c.SourceFile,
                c.Sha256,
                c.SizeBytes,
                c.Width,
                c.Height,
                c.DurationMs,
                c.Fps,
                c.VideoCodec,
                c.HasAudio,
                c.AudioCodec,
                c.AudioChannels,
                c.ParentClipId,
                c.IngestedAt,
                @params = job is not null ? JsonNode.Parse(job.ParamsJson) : null,
                inputAssets = job?.Assets.Select(a => new
                {
                    a.Role,
                    a.Ordinal,
                    a.AssetId,
                    originalFileName = a.Asset?.OriginalFileName,
                    thumbUrl = a.Asset?.ThumbPath != null ? $"/api/assets/{a.AssetId}/thumb" : null
                }),
                metrics = run is not null ? new { run.PromptId, run.QueueWaitMs, run.ExecMs, run.ComfyVersion } : null,
                resolvedWorkflow = run is not null ? JsonNode.Parse(run.ResolvedWorkflowJson) : null
            });
        });

        group.MapPost("/{id:guid}/rerun", async (
            Guid id,
            RerunClipRequest? req,
            StudioDbContext db,
            QueueWakeupSignal wakeup,
            IStudioEventBus bus,
            IOptions<QueueOptions> queueOpts,
            TimeProvider timeProvider,
            CancellationToken ct) =>
        {
            var clip = await db.OutputClips.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && x.DeletedAt == null, ct);
            if (clip is null) return Results.NotFound();

            var origJob = await db.Jobs.AsNoTracking()
                .Include(j => j.Assets)
                .FirstOrDefaultAsync(j => j.Id == clip.JobId, ct);
            if (origJob is null) return Results.NotFound(new { error = "Original job not found." });

            var paramsObj = JsonNode.Parse(origJob.ParamsJson)?.AsObject() ?? new JsonObject();
            if (req?.Overrides is not null)
            {
                foreach (var (k, v) in req.Overrides)
                    paramsObj[k] = v?.DeepClone();
            }

            if (string.IsNullOrEmpty(req?.Seed) || req.Seed.Equals("new", StringComparison.OrdinalIgnoreCase))
            {
                paramsObj["seed"] = JsonValue.Create(Random.Shared.NextInt64(1, 9_007_199_254_740_991L));
            }
            else if (long.TryParse(req.Seed, out var explicitSeed))
            {
                paramsObj["seed"] = JsonValue.Create(explicitSeed);
            }

            var maxOrder = await db.Jobs.MaxAsync(j => (long?)j.QueueOrder, ct) ?? 0L;
            var now = timeProvider.GetUtcNow();

            var newJob = new Job
            {
                Id = Guid.CreateVersion7(),
                ProjectId = origJob.ProjectId,
                TemplateId = origJob.TemplateId,
                ParamsJson = paramsObj.ToJsonString(),
                Label = origJob.Label,
                State = JobState.Pending,
                QueueOrder = maxOrder + 1024L,
                MaxAttempts = queueOpts.Value.MaxAttempts,
                ParentClipId = clip.Id,
                MaterialKitId = clip.MaterialKitId ?? origJob.MaterialKitId,
                ShotArchetype = clip.ShotArchetype ?? origJob.ShotArchetype,
                VisualCueSummary = clip.VisualCueSummary ?? origJob.VisualCueSummary,
                CreatedAt = now,
                UpdatedAt = now
            };

            foreach (var ja in origJob.Assets)
                newJob.Assets.Add(new JobAsset { JobId = newJob.Id, Role = ja.Role, Ordinal = ja.Ordinal, AssetId = ja.AssetId });

            db.Jobs.Add(newJob);
            await db.SaveChangesAsync(ct);

            wakeup.Wake();
            await bus.PublishJobChangedAsync(new JobChangedEvent(
                bus.NextSeq(), newJob.Id, newJob.BatchId, newJob.State.ToString(), newJob.AttemptCount, null, null, newJob.QueueOrder), ct);

            return Results.Created($"/api/jobs/{newJob.Id}", QueueEndpoints.ToJobSummaryDto(newJob));
        });

        group.MapPost("/{id:guid}/extract-frame", async (
            Guid id,
            ClipExtractFrameRequest? req,
            StudioDbContext db,
            IMediaTool mediaTool,
            AssetService assetService,
            IOptions<StorageOptions> storage,
            CancellationToken ct) =>
        {
            var clip = await db.OutputClips.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id && c.DeletedAt == null, ct);
            if (clip is null) return Results.NotFound();
            if (clip.MediaType != MediaType.Video)
                return Results.BadRequest(new { error = "Frame extraction is only supported for video clips. Use /promote-asset for still images." });

            var root = Path.GetFullPath(storage.Value.MediaRoot);
            var videoAbs = Path.Combine(root, clip.StoragePath);
            if (!File.Exists(videoAbs)) return Results.NotFound(new { error = "Video file missing." });

            var atMs = Math.Max(0, req?.AtMs ?? 0);
            var tmpPng = Path.Combine(root, "tmp", $"{Guid.NewGuid():N}.png");
            try
            {
                await mediaTool.ExtractFrameAsync(videoAbs, atMs, tmpPng, ct);
                await using var fs = File.OpenRead(tmpPng);
                var asset = await assetService.SaveStreamAsync(
                    fs,
                    $"frame_{clip.Id:N}_{atMs}ms.png",
                    "image/png",
                    clip.ProjectId,
                    AssetOrigin.ExtractedFromClip,
                    clip.Id,
                    atMs,
                    ct);
                return Results.Created($"/api/assets/{asset.Id}", AssetEndpoints.ToDto(asset, []));
            }
            finally
            {
                try { if (File.Exists(tmpPng)) File.Delete(tmpPng); } catch { /* ignore */ }
            }
        });

        group.MapPost("/{id:guid}/promote-asset", async (
            Guid id,
            StudioDbContext db,
            AssetService assetService,
            IOptions<StorageOptions> storage,
            CancellationToken ct) =>
        {
            var clip = await db.OutputClips.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id && c.DeletedAt == null, ct);
            if (clip is null) return Results.NotFound();

            var root = Path.GetFullPath(storage.Value.MediaRoot);
            var abs = Path.Combine(root, clip.StoragePath);
            if (!File.Exists(abs)) return Results.NotFound(new { error = "Clip media file missing." });

            var mime = ResolveMimeType(clip);
            var ext = Path.GetExtension(clip.StoragePath);
            if (string.IsNullOrEmpty(ext)) ext = clip.MediaType == MediaType.Image ? ".png" : ".mp4";

            await using var fs = File.OpenRead(abs);
            var asset = await assetService.SaveStreamAsync(
                fs,
                $"clip_{clip.Id:N}{ext}",
                mime,
                clip.ProjectId,
                AssetOrigin.ExtractedFromClip,
                clip.Id,
                0,
                ct);

            if (clip.MaterialKitId.HasValue && asset.MaterialKitId is null)
            {
                await db.Assets.Where(a => a.Id == asset.Id)
                    .ExecuteUpdateAsync(s => s.SetProperty(a => a.MaterialKitId, clip.MaterialKitId), ct);
                asset.MaterialKitId = clip.MaterialKitId;
            }

            return Results.Created($"/api/assets/{asset.Id}", AssetEndpoints.ToDto(asset, []));
        });

        return app;
    }

    internal static IQueryable<OutputClip> ApplyClipFilters(
        IQueryable<OutputClip> query,
        StudioDbContext db,
        string? status,
        string? mediaType,
        string? tag,
        Guid? collection,
        Guid? project,
        string? templateKey,
        Guid? materialKitId,
        Guid? sceneBoardId,
        string? shotArchetype,
        string? q)
    {
        if (!string.IsNullOrWhiteSpace(status) && Enum.TryParse<ClipStatus>(status, true, out var st))
            query = query.Where(c => c.Status == st);

        if (!string.IsNullOrWhiteSpace(mediaType) && Enum.TryParse<MediaType>(mediaType, true, out var mt))
            query = query.Where(c => c.MediaType == mt);

        if (project.HasValue)
            query = query.Where(c => c.ProjectId == project.Value);

        if (!string.IsNullOrWhiteSpace(templateKey))
            query = query.Where(c => c.TemplateKey == templateKey);

        if (materialKitId.HasValue)
            query = query.Where(c => c.MaterialKitId == materialKitId.Value);

        if (sceneBoardId.HasValue)
            query = query.Where(c => c.SceneBoardId == sceneBoardId.Value);

        if (!string.IsNullOrWhiteSpace(shotArchetype) && Enum.TryParse<ShotArchetype>(shotArchetype, true, out var sa))
            query = query.Where(c => c.ShotArchetype == sa);

        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim();
            query = query.Where(c => c.Prompt.Contains(term) || (c.Note != null && c.Note.Contains(term)));
        }

        if (!string.IsNullOrWhiteSpace(tag))
        {
            var tagIds = db.Tags.Where(t => t.Name == tag).Select(t => t.Id);
            var clipIds = db.ClipTags.Where(ct2 => tagIds.Contains(ct2.TagId)).Select(ct2 => ct2.ClipId);
            query = query.Where(c => clipIds.Contains(c.Id));
        }

        if (collection.HasValue)
        {
            var clipIds = db.CollectionClips.Where(cc => cc.CollectionId == collection.Value).Select(cc => cc.ClipId);
            query = query.Where(c => clipIds.Contains(c.Id));
        }

        return query;
    }

    internal static string EncodeCursor(DateTimeOffset ingestedAt, Guid id)
    {
        var raw = $"{ingestedAt.UtcTicks}|{id:D}";
        return WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(raw));
    }

    internal static bool TryDecodeCursor(string cursor, out DateTimeOffset ingestedAt, out Guid id)
    {
        ingestedAt = default;
        id = default;
        try
        {
            var bytes = WebEncoders.Base64UrlDecode(cursor.Trim());
            var raw = Encoding.UTF8.GetString(bytes);
            var parts = raw.Split('|');
            if (parts.Length != 2) return false;
            if (!long.TryParse(parts[0], out var ticks)) return false;
            if (ticks < DateTimeOffset.MinValue.UtcTicks || ticks > DateTimeOffset.MaxValue.UtcTicks) return false;
            if (!Guid.TryParse(parts[1], out id)) return false;
            ingestedAt = new DateTimeOffset(ticks, TimeSpan.Zero);
            return true;
        }
        catch
        {
            return false;
        }
    }

    internal static string ResolveMimeType(OutputClip c)
    {
        if (!string.IsNullOrWhiteSpace(c.MimeType))
            return c.MimeType;
        return IngestPipeline.DetectMediaInfo(c.StoragePath).MimeType;
    }

    internal static object ToDto(OutputClip c, List<string> tags) => new
    {
        c.Id,
        c.JobId,
        c.JobRunId,
        c.ProjectId,
        status = c.Status.ToString(),
        mediaType = c.MediaType.ToString(),
        mimeType = ResolveMimeType(c),
        c.StatusChangedAt,
        c.Note,
        c.PublishedAt,
        c.PublishedUrl,
        c.SizeBytes,
        c.DurationMs,
        c.Width,
        c.Height,
        c.Fps,
        c.VideoCodec,
        c.HasAudio,
        c.AudioCodec,
        c.AudioChannels,
        c.Prompt,
        c.Seed,
        c.TemplateKey,
        c.TemplateVersion,
        c.ParentClipId,
        c.MaterialKitId,
        shotArchetype = c.ShotArchetype?.ToString(),
        c.VisualCueSummary,
        c.SceneBoardId,
        c.LookbookSubjectId,
        c.ShotCode,
        presetKeys = string.IsNullOrWhiteSpace(c.PresetKeysJson)
            ? Array.Empty<string>()
            : (JsonSerializer.Deserialize<string[]>(c.PresetKeysJson) ?? Array.Empty<string>()),
        c.CameraMetaJson,
        upscaleStatus = c.UpscaleStatus.ToString(),
        c.UpscaledWidth,
        c.UpscaledHeight,
        c.IngestedAt,
        videoUrl = $"/api/clips/{c.Id}/video",
        mediaUrl = $"/api/clips/{c.Id}/media",
        posterUrl = $"/api/clips/{c.Id}/poster",
        tags
    };
}
