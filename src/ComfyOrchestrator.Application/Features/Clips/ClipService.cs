using System.Buffers.Text;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using ComfyOrchestrator.Application.Abstractions.Events;
using ComfyOrchestrator.Application.Abstractions.Media;
using ComfyOrchestrator.Application.Abstractions.Persistence;
using ComfyOrchestrator.Application.Abstractions.Queue;
using ComfyOrchestrator.Application.Abstractions.Storage;
using ComfyOrchestrator.Application.Abstractions.Taxonomies;
using ComfyOrchestrator.Application.Common;
using ComfyOrchestrator.Application.Features.Assets;
using ComfyOrchestrator.Application.Features.Queue;
using ComfyOrchestrator.Application.Features.Templates;
using ComfyOrchestrator.Application.Options;
using ComfyOrchestrator.Domain.Entities;
using ComfyOrchestrator.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ComfyOrchestrator.Application.Features.Clips;

public sealed class ClipService(
    IStudioDbContext db,
    IMediaTool mediaTool,
    AssetService assetService,
    IQueueWakeupSignal wakeup,
    IStudioEventBus bus,
    IBlobStorage blobStorage,
    IOptions<QueueOptions> queueOpts,
    ITaxonomyRegistry taxonomy,
    TimeProvider timeProvider)
{
    public async Task<ClipListResponse> ListAsync(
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
        CancellationToken ct = default)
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

        var statusCounts = await db.OutputClips.AsNoTracking()
            .Where(c => c.DeletedAt == null)
            .GroupBy(c => c.Status)
            .Select(g => new { status = g.Key.ToString(), count = g.Count() })
            .ToDictionaryAsync(x => x.status, x => x.count, ct);

        var nextCursor = hasMore ? items[^1].Id : (Guid?)null;
        return new ClipListResponse(
            items.Select(c => ToDto(c, tagMap.GetValueOrDefault(c.Id) ?? [])).ToList(),
            nextCursor,
            statusCounts);
    }

    public async Task<Result<ClipPageResponse>> ListPagedAsync(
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
        CancellationToken ct = default)
    {
        var take = Math.Clamp(limit ?? 48, 1, 100);
        DateTimeOffset? cursorTs = null;
        Guid? cursorId = null;

        if (!string.IsNullOrWhiteSpace(cursor))
        {
            if (!TryDecodeCursor(cursor, out var parsedTs, out var parsedId))
                return Result<ClipPageResponse>.Validation("Invalid pagination cursor.");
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
        return Result<ClipPageResponse>.Ok(new ClipPageResponse(dtos, nextCursor, hasMore));
    }

    public async Task<Result<ClipDetailResponse>> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        var c = await db.OutputClips.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && x.DeletedAt == null, ct);
        if (c is null) return Result<ClipDetailResponse>.NotFound("");

        var tags = await db.ClipTags
            .Where(x => x.ClipId == id)
            .Join(db.Tags, x => x.TagId, t => t.Id, (_, t) => t.Name)
            .ToListAsync(ct);

        var children = await db.OutputClips.AsNoTracking()
            .Where(x => x.ParentClipId == id && x.DeletedAt == null)
            .Select(x => new ClipChildDto(x.Id, x.Seed, $"/api/clips/{x.Id}/poster", x.IngestedAt))
            .ToListAsync(ct);

        return Result<ClipDetailResponse>.Ok(new ClipDetailResponse(ToDto(c, tags), children));
    }

    public async Task<Result<ClipDto>> PatchAsync(Guid id, PatchClipRequest req, CancellationToken ct = default)
    {
        var c = await db.OutputClips.FirstOrDefaultAsync(x => x.Id == id && x.DeletedAt == null, ct);
        if (c is null) return Result<ClipDto>.NotFound("");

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
        else if (!string.IsNullOrWhiteSpace(req.ShotArchetype) && taxonomy.ResolveCode(TaxonomyGroups.ShotArchetype, req.ShotArchetype) is { } arch) c.ShotArchetype = arch;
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
        return Result<ClipDto>.Ok(ToDto(c, tags));
    }

    public Task<BulkClipsResponse> BulkUpdateAsync(BulkClipsRequest req, CancellationToken ct = default) =>
        BatchPatchAsync(new BatchPatchClipsRequest(
            Ids: req.Ids,
            Status: req.Status,
            AddTag: req.AddTag,
            CollectionId: req.CollectionId), ct);

    public async Task<BulkClipsResponse> BatchPatchAsync(BatchPatchClipsRequest req, CancellationToken ct = default)
    {
        if (req.Ids is null || req.Ids.Count == 0) return new BulkClipsResponse(0);
        var distinctIds = req.Ids.Distinct().ToList();
        var fetched = await db.OutputClips
            .Where(c => distinctIds.Contains(c.Id) && c.DeletedAt == null)
            .ToDictionaryAsync(c => c.Id, ct);

        // Preserve caller-supplied ordering so sequential ShotCode auto-numbering is deterministic
        var clips = distinctIds
            .Where(fetched.ContainsKey)
            .Select(id => fetched[id])
            .ToList();

        if (clips.Count == 0) return new BulkClipsResponse(0);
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

        if (req.ClearSceneBoard)
        {
            foreach (var c in clips) c.SceneBoardId = null;
        }
        else if (req.SceneBoardId.HasValue)
        {
            foreach (var c in clips) c.SceneBoardId = req.SceneBoardId.Value;
        }

        if (!string.IsNullOrWhiteSpace(req.AutoNumberPrefix))
        {
            var prefix = req.AutoNumberPrefix.Trim().TrimEnd('_');
            var start = req.AutoNumberStart > 0 ? req.AutoNumberStart : 10;
            var step = req.AutoNumberStep > 0 ? req.AutoNumberStep : 10;
            for (var i = 0; i < clips.Count; i++)
            {
                clips[i].ShotCode = $"{prefix}_{(start + i * step):D3}";
            }
        }
        else if (req.ShotCode is not null)
        {
            var normalizedCode = string.IsNullOrWhiteSpace(req.ShotCode) ? null : req.ShotCode.Trim();
            foreach (var c in clips) c.ShotCode = normalizedCode;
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
                .Where(x => x.TagId == tag.Id && distinctIds.Contains(x.ClipId))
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
                .Where(cc => cc.CollectionId == req.CollectionId.Value && distinctIds.Contains(cc.ClipId))
                .Select(cc => cc.ClipId)
                .ToHashSetAsync(ct);
            foreach (var c in clips)
            {
                if (!existingInCol.Contains(c.Id))
                    db.CollectionClips.Add(new CollectionClip { CollectionId = req.CollectionId.Value, ClipId = c.Id, AddedAt = now });
            }
        }

        await db.SaveChangesAsync(ct);
        return new BulkClipsResponse(clips.Count);
    }

    public async Task<Result> DeleteAsync(Guid id, CancellationToken ct = default)
    {
        var c = await db.OutputClips.FirstOrDefaultAsync(x => x.Id == id && x.DeletedAt == null, ct);
        if (c is null) return Result.NotFound("");
        c.DeletedAt = timeProvider.GetUtcNow();
        await db.SaveChangesAsync(ct);
        return Result.Ok();
    }

    public async Task<Result<StoredFileResponse>> GetMediaFileAsync(Guid id, CancellationToken ct = default)
    {
        var c = await db.OutputClips.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && x.DeletedAt == null, ct);
        if (c is null) return Result<StoredFileResponse>.NotFound("");
        var key = BlobKeys.Normalize(c.StoragePath);
        if (!await blobStorage.ExistsAsync(key, ct)) return Result<StoredFileResponse>.NotFound("");
        return Result<StoredFileResponse>.Ok(new StoredFileResponse(key, ResolveMimeType(c), EnableRangeProcessing: true, AbsolutePath: blobStorage.TryGetLocalPath(key)));
    }

    public async Task<Result<StoredFileResponse>> GetPosterFileAsync(Guid id, CancellationToken ct = default)
    {
        var c = await db.OutputClips.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && x.DeletedAt == null, ct);
        if (c is null) return Result<StoredFileResponse>.NotFound("");
        var key = BlobKeys.Normalize(c.PosterPath);
        if (!await blobStorage.ExistsAsync(key, ct)) return Result<StoredFileResponse>.NotFound("");
        return Result<StoredFileResponse>.Ok(new StoredFileResponse(key, "image/jpeg", AbsolutePath: blobStorage.TryGetLocalPath(key)));
    }

    public async Task<Result<ClipProvenanceResponse>> GetProvenanceAsync(Guid id, CancellationToken ct = default)
    {
        var c = await db.OutputClips.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && x.DeletedAt == null, ct);
        if (c is null) return Result<ClipProvenanceResponse>.NotFound("");

        var job = await db.Jobs.AsNoTracking()
            .Include(j => j.Assets).ThenInclude(ja => ja.Asset)
            .FirstOrDefaultAsync(j => j.Id == c.JobId, ct);
        var run = await db.JobRuns.AsNoTracking().FirstOrDefaultAsync(r => r.Id == c.JobRunId, ct);

        return Result<ClipProvenanceResponse>.Ok(new ClipProvenanceResponse(
            c.Id,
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
            job is not null ? JsonNode.Parse(job.ParamsJson) : null,
            job?.Assets.Select(a => new ProvenanceInputAssetDto(
                a.Role,
                a.Ordinal,
                a.AssetId,
                a.Asset?.OriginalFileName,
                a.Asset?.ThumbPath != null ? $"/api/assets/{a.AssetId}/thumb" : null)).ToList(),
            run is not null ? new ProvenanceMetricsDto(run.PromptId, run.QueueWaitMs, run.ExecMs, run.ComfyVersion) : null,
            run is not null ? JsonNode.Parse(run.ResolvedWorkflowJson) : null));
    }

    public async Task<Result<JobSummaryDto>> RerunAsync(Guid id, RerunClipRequest? req, CancellationToken ct = default)
    {
        var clip = await db.OutputClips.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && x.DeletedAt == null, ct);
        if (clip is null) return Result<JobSummaryDto>.NotFound("");
        if (string.Equals(clip.TemplateKey, TemplateService.ExternalImportTemplateKey, StringComparison.Ordinal))
            return Result<JobSummaryDto>.Validation("External imported takes cannot be re-run on ComfyUI.");

        var origJob = await db.Jobs.AsNoTracking()
            .Include(j => j.Assets)
            .FirstOrDefaultAsync(j => j.Id == clip.JobId, ct);
        if (origJob is null) return Result<JobSummaryDto>.NotFound("Original job not found.");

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
            SceneBoardId = clip.SceneBoardId ?? origJob.SceneBoardId,
            LookbookSubjectId = clip.LookbookSubjectId ?? origJob.LookbookSubjectId,
            LookbookSubjectIdsJson = clip.LookbookSubjectIdsJson ?? origJob.LookbookSubjectIdsJson,
            ShotCode = clip.ShotCode ?? origJob.ShotCode,
            PresetKeysJson = clip.PresetKeysJson ?? origJob.PresetKeysJson,
            CameraMetaJson = clip.CameraMetaJson ?? origJob.CameraMetaJson,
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

        return Result<JobSummaryDto>.Ok(QueueService.ToJobSummaryDto(newJob));
    }

    public async Task<Result<AssetDto>> ExtractFrameAsync(Guid id, ClipExtractFrameRequest? req, CancellationToken ct = default)
    {
        var clip = await db.OutputClips.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id && c.DeletedAt == null, ct);
        if (clip is null) return Result<AssetDto>.NotFound("");
        if (clip.MediaType != MediaType.Video)
            return Result<AssetDto>.Validation("Frame extraction is only supported for video clips. Use /promote-asset for still images.");

        var clipKey = BlobKeys.Normalize(clip.StoragePath);
        if (!await blobStorage.ExistsAsync(clipKey, ct)) return Result<AssetDto>.NotFound("Video file missing.");

        var atMs = Math.Max(0, req?.AtMs ?? 0);
        var tmpPng = blobStorage.CreateTempFilePath(".png");
        try
        {
            await using var videoLease = await blobStorage.MaterializeToTempFileAsync(clipKey, ct);
            await mediaTool.ExtractFrameAsync(videoLease.FilePath, atMs, tmpPng, ct);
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
            return Result<AssetDto>.Ok(AssetService.ToDto(asset, []));
        }
        finally
        {
            try { if (File.Exists(tmpPng)) File.Delete(tmpPng); } catch { /* ignore */ }
        }
    }

    public async Task<Result<AssetDto>> PromoteAssetAsync(Guid id, CancellationToken ct = default)
    {
        var clip = await db.OutputClips.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id && c.DeletedAt == null, ct);
        if (clip is null) return Result<AssetDto>.NotFound("");

        var clipKey = BlobKeys.Normalize(clip.StoragePath);
        if (!await blobStorage.ExistsAsync(clipKey, ct)) return Result<AssetDto>.NotFound("Clip media file missing.");

        var mime = ResolveMimeType(clip);
        var ext = Path.GetExtension(clip.StoragePath);
        if (string.IsNullOrEmpty(ext)) ext = clip.MediaType == MediaType.Image ? ".png" : ".mp4";

        await using var stream = await blobStorage.OpenReadAsync(clipKey, ct);
        var asset = await assetService.SaveStreamAsync(
            stream,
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

        return Result<AssetDto>.Ok(AssetService.ToDto(asset, []));
    }

    private IQueryable<OutputClip> ApplyClipFilters(
        IQueryable<OutputClip> query,
        IStudioDbContext db,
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

        if (!string.IsNullOrWhiteSpace(shotArchetype) && taxonomy.ResolveCode(TaxonomyGroups.ShotArchetype, shotArchetype) is { } sa)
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

    public static string EncodeCursor(DateTimeOffset ingestedAt, Guid id)
    {
        var raw = $"{ingestedAt.UtcTicks}|{id:D}";
        return Base64Url.EncodeToString(Encoding.UTF8.GetBytes(raw));
    }

    public static bool TryDecodeCursor(string cursor, out DateTimeOffset ingestedAt, out Guid id)
    {
        ingestedAt = default;
        id = default;
        try
        {
            var bytes = Base64Url.DecodeFromChars(cursor.Trim());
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

    public static string ResolveMimeType(OutputClip c)
    {
        if (!string.IsNullOrWhiteSpace(c.MimeType))
            return c.MimeType;
        return MediaTypeDetector.DetectMediaInfo(c.StoragePath).MimeType;
    }

    public static ClipDto ToDto(OutputClip c, IReadOnlyList<string> tags) => new(
        c.Id,
        c.JobId,
        c.JobRunId,
        c.ProjectId,
        c.Status.ToString(),
        c.MediaType.ToString(),
        ResolveMimeType(c),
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
        c.ShotArchetype?.ToString(),
        c.VisualCueSummary,
        c.SceneBoardId,
        c.LookbookSubjectId,
        c.ShotCode,
        string.IsNullOrWhiteSpace(c.PresetKeysJson)
            ? Array.Empty<string>()
            : (JsonSerializer.Deserialize<string[]>(c.PresetKeysJson) ?? Array.Empty<string>()),
        c.CameraMetaJson,
        c.UpscaleStatus.ToString(),
        c.UpscaledWidth,
        c.UpscaledHeight,
        c.IngestedAt,
        $"/api/clips/{c.Id}/video",
        $"/api/clips/{c.Id}/media",
        $"/api/clips/{c.Id}/poster",
        tags,
        ParseLookbookIds(c));

    private static IReadOnlyList<Guid> ParseLookbookIds(OutputClip c)
    {
        if (!string.IsNullOrWhiteSpace(c.LookbookSubjectIdsJson))
        {
            try
            {
                var parsed = JsonSerializer.Deserialize<List<Guid>>(c.LookbookSubjectIdsJson);
                if (parsed is { Count: > 0 }) return parsed;
            }
            catch { /* ignore */ }
        }
        return c.LookbookSubjectId.HasValue ? [c.LookbookSubjectId.Value] : [];
    }
}
