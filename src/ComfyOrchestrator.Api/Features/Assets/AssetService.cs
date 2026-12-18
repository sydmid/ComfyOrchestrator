using System.Security.Cryptography;
using System.Text;
using ComfyOrchestrator.Api.Infrastructure.Media;
using ComfyOrchestrator.Api.Infrastructure.Options;
using ComfyOrchestrator.Api.Infrastructure.Persistence;
using ComfyOrchestrator.Comfy;
using ComfyOrchestrator.Domain.Entities;
using ComfyOrchestrator.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ComfyOrchestrator.Api.Features.Assets;

public interface IAssetTransferStrategy
{
    string Name { get; }
    Task<UploadResult> TransferAsync(string localFilePath, string remoteFileName, CancellationToken ct = default);
}

public sealed class HttpUploadStrategy(IComfyUiClient comfyClient) : IAssetTransferStrategy
{
    public string Name => "Http";

    public async Task<UploadResult> TransferAsync(string localFilePath, string remoteFileName, CancellationToken ct = default)
    {
        await using var fs = new FileStream(localFilePath, FileMode.Open, FileAccess.Read, FileShare.Read, 64 * 1024, useAsync: true);
        return await comfyClient.UploadAsync(fs, remoteFileName, type: "input", subfolder: "", overwrite: true, ct);
    }
}

public sealed class SharedPathStrategy(IOptionsMonitor<ComfyUiOptions> comfyOptions) : IAssetTransferStrategy
{
    public string Name => "SharedPath";

    public async Task<UploadResult> TransferAsync(string localFilePath, string remoteFileName, CancellationToken ct = default)
    {
        var shareRoot = comfyOptions.CurrentValue.InputSharePath;
        if (string.IsNullOrWhiteSpace(shareRoot) || !Directory.Exists(shareRoot))
            throw new InvalidOperationException($"ComfyUi:InputSharePath '{shareRoot}' is not accessible.");

        var destPath = Path.Combine(shareRoot, remoteFileName);
        await using var src = new FileStream(localFilePath, FileMode.Open, FileAccess.Read, FileShare.Read, 64 * 1024, useAsync: true);
        await using var dst = new FileStream(destPath, FileMode.Create, FileAccess.Write, FileShare.None, 64 * 1024, useAsync: true);
        await src.CopyToAsync(dst, ct);
        return new UploadResult(remoteFileName, "", "input");
    }
}

public sealed class AssetService(
    StudioDbContext db,
    IMediaTool mediaTool,
    IOptions<StorageOptions> storageOptions,
    IOptionsMonitor<ComfyUiOptions> comfyOptions,
    IEnumerable<IAssetTransferStrategy> transferStrategies,
    TimeProvider timeProvider,
    ILogger<AssetService> logger)
{
    public string MediaRoot => Path.GetFullPath(storageOptions.Value.MediaRoot);

    public async Task<Asset> SaveStreamAsync(
        Stream content,
        string originalFileName,
        string mimeType,
        Guid? projectId,
        AssetOrigin origin = AssetOrigin.Upload,
        Guid? derivedFromClipId = null,
        int? derivedAtMs = null,
        CancellationToken ct = default)
    {
        var tmpDir = Path.Combine(MediaRoot, "tmp");
        Directory.CreateDirectory(tmpDir);
        var tmpPath = Path.Combine(tmpDir, $"{Guid.NewGuid():N}.part");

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
            var relDir = Path.Combine("assets", sha256[..2]);
            var absDir = Path.Combine(MediaRoot, relDir);
            Directory.CreateDirectory(absDir);

            var relPath = Path.Combine(relDir, $"{sha256}{ext}").Replace('\\', '/');
            var absPath = Path.Combine(MediaRoot, relPath);
            File.Move(tmpPath, absPath, overwrite: true);

            var mediaType = DetectMediaType(ext, mimeType);
            int? width = null, height = null, durationMs = null, audioChannels = null;
            double? fps = null;
            bool? hasAudio = null;
            string? probeJson = null;
            string? thumbRelPath = null;

            try
            {
                var probe = await mediaTool.ProbeAsync(absPath, ct);
                width = probe.Width > 0 ? probe.Width : null;
                height = probe.Height > 0 ? probe.Height : null;
                durationMs = probe.DurationMs > 0 ? probe.DurationMs : null;
                fps = probe.Fps > 0 ? probe.Fps : null;
                hasAudio = probe.HasAudio;
                audioChannels = probe.AudioChannels;
                probeJson = probe.RawJson;

                var thumbRel = Path.Combine(relDir, $"{sha256}.thumb.jpg").Replace('\\', '/');
                var thumbAbs = Path.Combine(MediaRoot, thumbRel);
                if (mediaType == MediaType.Image)
                {
                    await mediaTool.ExtractImageThumbAsync(absPath, thumbAbs, ct);
                    thumbRelPath = thumbRel;
                }
                else if (mediaType == MediaType.Video)
                {
                    var midSec = durationMs.HasValue ? (durationMs.Value / 2000.0) : 0.0;
                    await mediaTool.ExtractPosterAsync(absPath, midSec, thumbAbs, ct);
                    thumbRelPath = thumbRel;
                }
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Probe/thumbnail failed for asset {File}", originalFileName);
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
        }
    }

    public async Task<string> EnsureRemoteCopyAsync(Asset asset, CancellationToken ct = default)
    {
        var opts = comfyOptions.CurrentValue;
        var serverKey = ComputeServerKey(opts.BaseUrl);

        var existing = await db.AssetRemoteCopies
            .FirstOrDefaultAsync(r => r.AssetId == asset.Id && r.ServerKey == serverKey, ct);
        if (existing is not null)
            return existing.RemoteName;

        var ext = Path.GetExtension(asset.StoragePath);
        var remoteName = $"{asset.Sha256[..16]}{ext}";
        var localAbs = Path.Combine(MediaRoot, asset.StoragePath);

        var strategy = transferStrategies.FirstOrDefault(s =>
            s.Name.Equals(opts.AssetTransfer, StringComparison.OrdinalIgnoreCase))
            ?? transferStrategies.First(s => s.Name == "Http");

        var uploaded = await strategy.TransferAsync(localAbs, remoteName, ct);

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
    {
        var normalized = baseUrl.Trim().TrimEnd('/').ToLowerInvariant();
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(normalized)))[..16];
    }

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
