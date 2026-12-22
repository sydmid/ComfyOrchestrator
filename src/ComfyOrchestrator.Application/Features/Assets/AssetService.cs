using System.Security.Cryptography;
using System.Text;
using ComfyOrchestrator.Application.Abstractions.Comfy;
using ComfyOrchestrator.Application.Abstractions.Media;
using ComfyOrchestrator.Application.Abstractions.Persistence;
using ComfyOrchestrator.Application.Abstractions.Storage;
using ComfyOrchestrator.Application.Abstractions.Taxonomies;
using ComfyOrchestrator.Application.Common;
using ComfyOrchestrator.Domain.Entities;
using ComfyOrchestrator.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace ComfyOrchestrator.Application.Features.Assets;

public sealed class AssetService(
    IStudioDbContext db,
    IMediaTool mediaTool,
    IBlobStorage blobStorage,
    IComfyGateway comfyGateway,
    IEnumerable<IAssetTransferStrategy> transferStrategies,
    ITaxonomyRegistry taxonomy,
    TimeProvider timeProvider,
    ILogger<AssetService> logger) : IAssetRemoteSyncService
{

    public async Task<AssetDto> SaveUploadedAssetAsync(
        Stream content,
        string originalFileName,
        string mimeType,
        UploadAssetMetadata meta,
        CancellationToken ct = default)
    {
        var asset = await SaveStreamAsync(
            content,
            originalFileName,
            mimeType,
            meta.ProjectId,
            AssetOrigin.Upload,
            ct: ct);

        if (meta.MaterialKitId.HasValue || meta.SuggestedArchetype is not null || meta.IsReusableMotionRef ||
            meta.SceneBoardId.HasValue || meta.LookbookSubjectId.HasValue || meta.ShotCode is not null)
        {
            await db.Assets
                .Where(x => x.Id == asset.Id)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(x => x.MaterialKitId, meta.MaterialKitId ?? asset.MaterialKitId)
                    .SetProperty(x => x.SuggestedArchetype, meta.SuggestedArchetype ?? asset.SuggestedArchetype)
                    .SetProperty(x => x.IsReusableMotionRef, meta.IsReusableMotionRef || asset.IsReusableMotionRef)
                    .SetProperty(x => x.SceneBoardId, meta.SceneBoardId ?? asset.SceneBoardId)
                    .SetProperty(x => x.LookbookSubjectId, meta.LookbookSubjectId ?? asset.LookbookSubjectId)
                    .SetProperty(x => x.ShotCode, meta.ShotCode ?? asset.ShotCode), ct);
            asset.MaterialKitId = meta.MaterialKitId ?? asset.MaterialKitId;
            asset.SuggestedArchetype = meta.SuggestedArchetype ?? asset.SuggestedArchetype;
            asset.IsReusableMotionRef = meta.IsReusableMotionRef || asset.IsReusableMotionRef;
            asset.SceneBoardId = meta.SceneBoardId ?? asset.SceneBoardId;
            asset.LookbookSubjectId = meta.LookbookSubjectId ?? asset.LookbookSubjectId;
            asset.ShotCode = meta.ShotCode ?? asset.ShotCode;
        }

        return ToDto(asset, []);
    }

    public async Task<AssetListResponse> ListAsync(
        string? mediaType,
        Guid? materialKitId,
        Guid? sceneBoardId,
        string? q,
        string? tag,
        Guid? cursor,
        int? limit,
        CancellationToken ct = default)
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
        return new AssetListResponse(
            items.Select(i => ToDto(i, tagMap.GetValueOrDefault(i.Id) ?? [])).ToList(),
            nextCursor);
    }

    public async Task<Result<AssetDto>> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        var a = await db.Assets.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && x.DeletedAt == null, ct);
        if (a is null) return Result<AssetDto>.NotFound("");
        var tags = await db.AssetTags
            .Where(at => at.AssetId == id)
            .Join(db.Tags, at => at.TagId, t => t.Id, (_, t) => t.Name)
            .ToListAsync(ct);
        return Result<AssetDto>.Ok(ToDto(a, tags));
    }

    public async Task<Result<AssetDto>> PatchAsync(Guid id, PatchAssetRequest req, CancellationToken ct = default)
    {
        var a = await db.Assets.FirstOrDefaultAsync(x => x.Id == id && x.DeletedAt == null, ct);
        if (a is null) return Result<AssetDto>.NotFound("");

        if (req.Label is not null) a.Label = req.Label;
        if (req.ClearMaterialKit) a.MaterialKitId = null;
        else if (req.MaterialKitId.HasValue) a.MaterialKitId = req.MaterialKitId.Value;
        if (req.ClearSuggestedArchetype) a.SuggestedArchetype = null;
        else if (!string.IsNullOrWhiteSpace(req.SuggestedArchetype) && taxonomy.ResolveCode(TaxonomyGroups.ShotArchetype, req.SuggestedArchetype) is { } arch) a.SuggestedArchetype = arch;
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
        return Result<AssetDto>.Ok(ToDto(a, tags));
    }

    public async Task<Result> DeleteAsync(Guid id, CancellationToken ct = default)
    {
        var a = await db.Assets.FirstOrDefaultAsync(x => x.Id == id && x.DeletedAt == null, ct);
        if (a is null) return Result.NotFound("");

        var activeStates = new[] { JobState.Pending, JobState.PreparingAssets, JobState.Submitted, JobState.Running, JobState.Ingesting };
        var inUse = await db.JobAssets
            .AnyAsync(ja => ja.AssetId == id && activeStates.Contains(ja.Job!.State), ct);
        if (inUse)
            return Result.Conflict("Asset is referenced by an active or pending job.");

        a.DeletedAt = timeProvider.GetUtcNow();
        await db.SaveChangesAsync(ct);
        return Result.Ok();
    }

    public async Task<Result<StoredFileResponse>> GetContentFileAsync(Guid id, CancellationToken ct = default)
    {
        var a = await db.Assets.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && x.DeletedAt == null, ct);
        if (a is null) return Result<StoredFileResponse>.NotFound("");
        var key = BlobKeys.Normalize(a.StoragePath);
        if (!await blobStorage.ExistsAsync(key, ct)) return Result<StoredFileResponse>.NotFound("");
        return Result<StoredFileResponse>.Ok(new StoredFileResponse(key, a.MimeType, EnableRangeProcessing: true, AbsolutePath: blobStorage.TryGetLocalPath(key)));
    }

    public async Task<Result<StoredFileResponse>> GetThumbFileAsync(Guid id, CancellationToken ct = default)
    {
        var a = await db.Assets.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && x.DeletedAt == null, ct);
        if (a is null || string.IsNullOrEmpty(a.ThumbPath)) return Result<StoredFileResponse>.NotFound("");
        var key = BlobKeys.Normalize(a.ThumbPath);
        if (!await blobStorage.ExistsAsync(key, ct)) return Result<StoredFileResponse>.NotFound("");
        return Result<StoredFileResponse>.Ok(new StoredFileResponse(key, "image/jpeg", AbsolutePath: blobStorage.TryGetLocalPath(key)));
    }

    public async Task<Result<AssetDto>> CreateFromClipAsync(ExtractFrameRequest req, CancellationToken ct = default)
    {
        var clip = await db.OutputClips.AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == req.ClipId && c.DeletedAt == null, ct);
        if (clip is null) return Result<AssetDto>.NotFound("Clip not found.");

        var clipKey = BlobKeys.Normalize(clip.StoragePath);
        if (!await blobStorage.ExistsAsync(clipKey, ct)) return Result<AssetDto>.NotFound("Clip video file missing.");

        var tmpPng = blobStorage.CreateTempFilePath(".png");
        try
        {
            await using var videoLease = await blobStorage.MaterializeToTempFileAsync(clipKey, ct);
            await mediaTool.ExtractFrameAsync(videoLease.FilePath, Math.Max(0, req.AtMs), tmpPng, ct);
            await using var fs = File.OpenRead(tmpPng);
            var asset = await SaveStreamAsync(
                fs,
                $"frame_{clip.Id:N}_{req.AtMs}ms.png",
                "image/png",
                clip.ProjectId,
                AssetOrigin.ExtractedFromClip,
                clip.Id,
                req.AtMs,
                ct);
            return Result<AssetDto>.Ok(ToDto(asset, []));
        }
        finally
        {
            TryDelete(tmpPng);
        }
    }

    public async Task<Result<AssetDto>> CaptureFrameFromAssetAsync(
        Guid assetId,
        CaptureAssetFrameRequest req,
        CancellationToken ct = default)
    {
        var source = await db.Assets.AsNoTracking()
            .FirstOrDefaultAsync(a => a.Id == assetId && a.DeletedAt == null, ct);
        if (source is null) return Result<AssetDto>.NotFound("Asset not found.");
        if (source.MediaType != MediaType.Video)
            return Result<AssetDto>.Validation("Frame capture is only supported for Video assets.");

        var sourceKey = BlobKeys.Normalize(source.StoragePath);
        if (!await blobStorage.ExistsAsync(sourceKey, ct)) return Result<AssetDto>.NotFound("Asset video file missing.");

        var clampedMs = Math.Max(0, req.AtMs);
        if (source.DurationMs is > 0 && clampedMs >= source.DurationMs.Value - 120)
            clampedMs = Math.Max(0, source.DurationMs.Value - 120);

        var ts = TimeSpan.FromMilliseconds(clampedMs);
        var rawStem = Path.GetFileNameWithoutExtension(source.OriginalFileName);
        var safeStem = string.Concat(rawStem.Select(c => char.IsLetterOrDigit(c) || c is '-' or '_' ? c : '_')).Trim('_');
        if (string.IsNullOrWhiteSpace(safeStem)) safeStem = "video";
        var totalMinutes = (int)ts.TotalMinutes;
        var fileName = $"{safeStem}_frame_{totalMinutes:D2}m{ts.Seconds:D2}s{ts.Milliseconds:D3}ms.png";

        var tmpPng = blobStorage.CreateTempFilePath(".png");
        try
        {
            await using var videoLease = await blobStorage.MaterializeToTempFileAsync(sourceKey, ct);
            await mediaTool.ExtractFrameAsync(videoLease.FilePath, clampedMs, tmpPng, ct);
            await using var fs = File.OpenRead(tmpPng);
            var captured = await SaveStreamAsync(
                fs,
                fileName,
                "image/png",
                source.ProjectId,
                AssetOrigin.ExtractedFromAsset,
                derivedFromClipId: null,
                derivedAtMs: clampedMs,
                derivedFromAssetId: source.Id,
                ct: ct);

            // Propagate film context if not already set on a deduplicated row
            if ((source.SceneBoardId.HasValue && !captured.SceneBoardId.HasValue) ||
                (source.LookbookSubjectId.HasValue && !captured.LookbookSubjectId.HasValue) ||
                (!string.IsNullOrWhiteSpace(source.ShotCode) && string.IsNullOrWhiteSpace(captured.ShotCode)))
            {
                await db.Assets
                    .Where(x => x.Id == captured.Id)
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(x => x.SceneBoardId, captured.SceneBoardId ?? source.SceneBoardId)
                        .SetProperty(x => x.LookbookSubjectId, captured.LookbookSubjectId ?? source.LookbookSubjectId)
                        .SetProperty(x => x.ShotCode, string.IsNullOrWhiteSpace(captured.ShotCode) ? source.ShotCode : captured.ShotCode), ct);
                captured.SceneBoardId ??= source.SceneBoardId;
                captured.LookbookSubjectId ??= source.LookbookSubjectId;
                if (string.IsNullOrWhiteSpace(captured.ShotCode)) captured.ShotCode = source.ShotCode;
            }

            // Ensure 'frame-capture' tag exists
            var fcTag = await db.Tags.FirstOrDefaultAsync(t => t.Name == "frame-capture", ct);
            if (fcTag is null)
            {
                fcTag = new Tag { Id = Guid.CreateVersion7(), Name = "frame-capture" };
                db.Tags.Add(fcTag);
                await db.SaveChangesAsync(ct);
            }
            var hasTag = await db.AssetTags.AnyAsync(at => at.AssetId == captured.Id && at.TagId == fcTag.Id, ct);
            if (!hasTag)
            {
                db.AssetTags.Add(new AssetTag { AssetId = captured.Id, TagId = fcTag.Id });
                await db.SaveChangesAsync(ct);
            }

            var tags = await db.AssetTags
                .Where(at => at.AssetId == captured.Id)
                .Join(db.Tags, at => at.TagId, t => t.Id, (_, t) => t.Name)
                .ToListAsync(ct);
            return Result<AssetDto>.Ok(ToDto(captured, tags));
        }
        finally
        {
            TryDelete(tmpPng);
        }
    }

    public async Task<Asset> SaveStreamAsync(
        Stream content,
        string originalFileName,
        string mimeType,
        Guid? projectId,
        AssetOrigin origin = AssetOrigin.Upload,
        Guid? derivedFromClipId = null,
        int? derivedAtMs = null,
        CancellationToken ct = default,
        Guid? derivedFromAssetId = null)
    {
        var tmpPath = blobStorage.CreateTempFilePath(".part");
        string? tmpThumbPath = null;

        string sha256;
        long sizeBytes;

        try
        {
            using var hasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            await using (var fs = new FileStream(tmpPath, FileMode.Create, FileAccess.Write, FileShare.None, 64 * 1024, useAsync: true))
            {
                var buffer = new byte[64 * 1024];
                int read;
                long total = 0;
                while ((read = await content.ReadAsync(buffer, ct)) > 0)
                {
                    hasher.AppendData(buffer, 0, read);
                    await fs.WriteAsync(buffer.AsMemory(0, read), ct);
                    total += read;
                }
                sizeBytes = total;
            }
            sha256 = Convert.ToHexStringLower(hasher.GetHashAndReset());

            // Check SHA-256 deduplication
            var existing = await db.Assets.FirstOrDefaultAsync(a => a.Sha256 == sha256, ct);
            if (existing is not null)
            {
                if (existing.DeletedAt is not null)
                {
                    existing.DeletedAt = null;
                    await db.SaveChangesAsync(ct);
                }
                TryDelete(tmpPath);
                return existing;
            }

            var ext = NormalizeExt(originalFileName, mimeType);
            var relPath = BlobKeys.Combine("assets", sha256[..2], $"{sha256}{ext}");
            await blobStorage.PutFileAsync(relPath, tmpPath, mimeType, ct);

            var mediaType = DetectMediaType(ext, mimeType);
            int? width = null, height = null, durationMs = null, audioChannels = null;
            double? fps = null;
            bool? hasAudio = null;
            string? probeJson = null;
            string? thumbRelPath = null;

            try
            {
                var probe = await mediaTool.ProbeAsync(tmpPath, ct);
                width = probe.Width;
                height = probe.Height;
                durationMs = probe.DurationMs;
                fps = probe.Fps;
                hasAudio = probe.HasAudio;
                audioChannels = probe.AudioChannels;
                probeJson = probe.RawJson;

                if (mediaType == MediaType.Video || mediaType == MediaType.Image)
                {
                    var thumbRel = BlobKeys.Combine("assets", sha256[..2], $"{sha256}_thumb.jpg");
                    tmpThumbPath = blobStorage.CreateTempFilePath(".jpg");
                    if (mediaType == MediaType.Video)
                        await mediaTool.ExtractPosterAsync(tmpPath, 0, tmpThumbPath, ct);
                    else
                        await mediaTool.ExtractImageThumbAsync(tmpPath, tmpThumbPath, ct);
                    await blobStorage.PutFileAsync(thumbRel, tmpThumbPath, "image/jpeg", ct);
                    thumbRelPath = thumbRel;
                }
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Media probe/thumb generation failed for {Key}; saving asset anyway.", relPath);
            }

            var asset = new Asset
            {
                Id = Guid.CreateVersion7(),
                ProjectId = projectId,
                MediaType = mediaType,
                OriginalFileName = Path.GetFileName(originalFileName),
                StoragePath = relPath,
                Sha256 = sha256,
                SizeBytes = sizeBytes,
                MimeType = mimeType,
                Width = width,
                Height = height,
                DurationMs = durationMs,
                Fps = fps,
                HasAudio = hasAudio,
                AudioChannels = audioChannels,
                ProbeJson = probeJson,
                ThumbPath = thumbRelPath,
                Origin = origin,
                DerivedFromClipId = derivedFromClipId,
                DerivedFromAssetId = derivedFromAssetId,
                DerivedAtMs = derivedAtMs,
                CreatedAt = timeProvider.GetUtcNow()
            };

            db.Assets.Add(asset);
            await db.SaveChangesAsync(ct);
            return asset;
        }
        finally
        {
            TryDelete(tmpPath);
            if (tmpThumbPath is not null) TryDelete(tmpThumbPath);
        }
    }

    public async Task<string> EnsureRemoteCopyAsync(Asset asset, CancellationToken ct = default)
    {
        var serverKey = ComputeServerKey(comfyGateway.BaseUrl);

        var existing = await db.AssetRemoteCopies
            .FirstOrDefaultAsync(r => r.AssetId == asset.Id && r.ServerKey == serverKey, ct);
        if (existing is not null)
            return existing.RemoteName;

        var ext = Path.GetExtension(asset.StoragePath);
        var remoteName = $"{asset.Sha256[..16]}{ext}";
        await using var lease = await blobStorage.MaterializeToTempFileAsync(BlobKeys.Normalize(asset.StoragePath), ct);

        var strategy = transferStrategies.FirstOrDefault(s =>
            s.Name.Equals(comfyGateway.AssetTransfer, StringComparison.OrdinalIgnoreCase))
            ?? transferStrategies.First(s => s.Name == "Http");

        var uploaded = await strategy.TransferAsync(lease.FilePath, remoteName, ct);

        db.AssetRemoteCopies.Add(new AssetRemoteCopy
        {
            AssetId = asset.Id,
            ServerKey = serverKey,
            RemoteName = uploaded.Name,
            RemoteSubfolder = uploaded.Subfolder,
            RemoteType = uploaded.Type,
            Transfer = strategy.Name,
            UploadedAt = timeProvider.GetUtcNow(),
            VerifiedAt = timeProvider.GetUtcNow()
        });
        await db.SaveChangesAsync(ct);

        return uploaded.Name;
    }

    public static string ComputeServerKey(string baseUrl)
        => ServerKeyHelper.ComputeServerKey(baseUrl);

    public static AssetDto ToDto(Asset a, IReadOnlyList<string> tags) => new(
        a.Id,
        a.ProjectId,
        a.MediaType.ToString(),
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
        a.Origin.ToString(),
        a.DerivedFromClipId,
        a.DerivedFromAssetId,
        a.DerivedAtMs,
        a.Label,
        a.MaterialKitId,
        a.SuggestedArchetype?.ToString(),
        a.IsReusableMotionRef,
        a.SceneBoardId,
        a.LookbookSubjectId,
        a.ShotCode,
        a.CreatedAt,
        $"/api/assets/{a.Id}/content",
        string.IsNullOrEmpty(a.ThumbPath) ? null : $"/api/assets/{a.Id}/thumb",
        tags);

    private static string NormalizeExt(string fileName, string mimeType)
    {
        var ext = Path.GetExtension(fileName);
        if (!string.IsNullOrWhiteSpace(ext)) return ext.ToLowerInvariant();
        return mimeType.ToLowerInvariant() switch
        {
            "image/png" => ".png",
            "image/jpeg" => ".jpg",
            "image/webp" => ".webp",
            "video/mp4" => ".mp4",
            "video/webm" => ".webm",
            "audio/mpeg" => ".mp3",
            "audio/wav" => ".wav",
            _ => ".bin"
        };
    }

    private static MediaType DetectMediaType(string ext, string mime)
    {
        if (mime.StartsWith("video/", StringComparison.OrdinalIgnoreCase) ||
            ext is ".mp4" or ".webm" or ".mov" or ".mkv")
            return MediaType.Video;
        if (mime.StartsWith("audio/", StringComparison.OrdinalIgnoreCase) ||
            ext is ".mp3" or ".wav" or ".flac" or ".ogg" or ".aac")
            return MediaType.Audio;
        return MediaType.Image;
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { /* ignore */ }
    }
}
