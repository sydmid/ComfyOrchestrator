using ComfyOrchestrator.Application.Abstractions.Storage;
using ComfyOrchestrator.Application.Options;
using Microsoft.Extensions.Options;

namespace ComfyOrchestrator.Infrastructure.Storage;

public sealed class LocalBlobStorage(IOptions<StorageOptions> storageOptions) : IBlobStorage
{
    public string ProviderName => "Local";

    private string MediaRoot => Path.GetFullPath(storageOptions.Value.MediaRoot);

    public string LocalCacheRoot =>
        string.IsNullOrWhiteSpace(storageOptions.Value.LocalCacheRoot)
            ? MediaRoot
            : Path.GetFullPath(storageOptions.Value.LocalCacheRoot);

    public string CreateTempFilePath(string extension = ".tmp")
    {
        var tmpDir = Path.Combine(LocalCacheRoot, "tmp");
        Directory.CreateDirectory(tmpDir);
        var ext = string.IsNullOrWhiteSpace(extension) ? ".tmp" : (extension.StartsWith('.') ? extension : "." + extension);
        return Path.Combine(tmpDir, $"{Guid.NewGuid():N}{ext}");
    }

    public string? TryGetLocalPath(string key) => ResolveAbsolutePath(key);

    public async Task PutAsync(string key, Stream content, string contentType, CancellationToken ct = default)
    {
        var abs = ResolveAbsolutePath(key);
        Directory.CreateDirectory(Path.GetDirectoryName(abs)!);

        var tmpPath = CreateTempFilePath(".part");
        try
        {
            await using (var fs = new FileStream(tmpPath, FileMode.Create, FileAccess.Write, FileShare.None, 64 * 1024, useAsync: true))
            {
                await content.CopyToAsync(fs, 64 * 1024, ct);
            }

            File.Move(tmpPath, abs, overwrite: true);
        }
        catch
        {
            TryDelete(tmpPath);
            throw;
        }
    }

    public async Task PutFileAsync(string key, string localFilePath, string contentType, CancellationToken ct = default)
    {
        var abs = ResolveAbsolutePath(key);
        Directory.CreateDirectory(Path.GetDirectoryName(abs)!);

        if (string.Equals(Path.GetFullPath(localFilePath), abs, StringComparison.OrdinalIgnoreCase))
            return;

        await using var src = new FileStream(localFilePath, FileMode.Open, FileAccess.Read, FileShare.Read, 64 * 1024, useAsync: true);
        await using var dst = new FileStream(abs, FileMode.Create, FileAccess.Write, FileShare.None, 64 * 1024, useAsync: true);
        await src.CopyToAsync(dst, 64 * 1024, ct);
    }

    public Task<Stream> OpenReadAsync(string key, CancellationToken ct = default)
    {
        var abs = ResolveAbsolutePath(key);
        if (!File.Exists(abs))
            throw new FileNotFoundException($"Blob not found: {BlobKeys.Normalize(key)}", abs);

        Stream stream = new FileStream(abs, FileMode.Open, FileAccess.Read, FileShare.Read, 64 * 1024, useAsync: true);
        return Task.FromResult(stream);
    }

    public Task<BlobRangeResult> GetRangeAsync(string key, long? start, long? end, CancellationToken ct = default)
    {
        var normalized = BlobKeys.Normalize(key);
        var abs = ResolveAbsolutePath(normalized);
        var fi = new FileInfo(abs);
        if (!fi.Exists)
            throw new FileNotFoundException($"Blob not found: {normalized}", abs);

        var total = fi.Length;
        var hasRange = start.HasValue || end.HasValue;
        long rangeStart;
        long rangeEnd;

        if (!hasRange)
        {
            rangeStart = 0;
            rangeEnd = total > 0 ? total - 1 : -1;
        }
        else if (start.HasValue)
        {
            rangeStart = Math.Max(0, start.Value);
            rangeEnd = end.HasValue ? Math.Min(total - 1, end.Value) : total - 1;
        }
        else
        {
            // Suffix range: last N bytes
            var suffix = Math.Min(total, Math.Max(0, end!.Value));
            rangeStart = total - suffix;
            rangeEnd = total - 1;
        }

        if (total == 0)
        {
            return Task.FromResult(new BlobRangeResult(
                Stream.Null,
                ContentLength: 0,
                RangeStart: 0,
                RangeEnd: 0,
                TotalLength: 0,
                ContentType: GuessContentType(normalized),
                ETag: ComputeWeakETag(fi),
                IsPartial: false));
        }

        if (rangeStart >= total || rangeEnd < rangeStart)
            throw new ArgumentOutOfRangeException(nameof(start), $"Requested range [{rangeStart}-{rangeEnd}] is outside length {total}.");

        var length = rangeEnd - rangeStart + 1;
        var fs = new FileStream(abs, FileMode.Open, FileAccess.Read, FileShare.Read, 64 * 1024, useAsync: true);
        fs.Seek(rangeStart, SeekOrigin.Begin);
        Stream bounded = new BoundedReadStream(fs, length);

        return Task.FromResult(new BlobRangeResult(
            Stream: bounded,
            ContentLength: length,
            RangeStart: rangeStart,
            RangeEnd: rangeEnd,
            TotalLength: total,
            ContentType: GuessContentType(normalized),
            ETag: ComputeWeakETag(fi),
            IsPartial: hasRange));
    }

    public Task<BlobMetadata?> GetMetadataAsync(string key, CancellationToken ct = default)
    {
        var normalized = BlobKeys.Normalize(key);
        var abs = ResolveAbsolutePath(normalized);
        var fi = new FileInfo(abs);
        if (!fi.Exists)
            return Task.FromResult<BlobMetadata?>(null);

        return Task.FromResult<BlobMetadata?>(new BlobMetadata(
            ContentLength: fi.Length,
            ContentType: GuessContentType(normalized),
            ETag: ComputeWeakETag(fi),
            LastModified: fi.LastWriteTimeUtc));
    }

    public Task<bool> ExistsAsync(string key, CancellationToken ct = default)
    {
        var abs = ResolveAbsolutePath(key);
        return Task.FromResult(File.Exists(abs));
    }

    public Task DeleteAsync(string key, CancellationToken ct = default)
    {
        var abs = ResolveAbsolutePath(key);
        TryDelete(abs);
        return Task.CompletedTask;
    }

    public Task DeletePrefixAsync(string prefix, CancellationToken ct = default)
    {
        var normPrefix = BlobKeys.NormalizePrefix(prefix);
        if (string.IsNullOrEmpty(normPrefix))
            return Task.CompletedTask;

        var absDir = ResolveAbsolutePath(normPrefix.TrimEnd('/'));
        if (Directory.Exists(absDir))
        {
            try { Directory.Delete(absDir, recursive: true); } catch { /* best-effort */ }
        }
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<BlobObject>> ListAsync(string prefix = "", CancellationToken ct = default)
    {
        var normPrefix = BlobKeys.NormalizePrefix(prefix);
        var root = MediaRoot;
        if (!Directory.Exists(root))
            return Task.FromResult<IReadOnlyList<BlobObject>>([]);

        var searchDir = string.IsNullOrEmpty(normPrefix)
            ? root
            : ResolveAbsolutePath(normPrefix.TrimEnd('/'));

        if (!Directory.Exists(searchDir))
            return Task.FromResult<IReadOnlyList<BlobObject>>([]);

        var results = new List<BlobObject>();
        foreach (var file in Directory.EnumerateFiles(searchDir, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(root, file).Replace('\\', '/');
            var fi = new FileInfo(file);
            results.Add(new BlobObject(rel, fi.Length, fi.LastWriteTimeUtc, ComputeWeakETag(fi)));
        }

        return Task.FromResult<IReadOnlyList<BlobObject>>(results);
    }

    public Task<BlobScratchLease> MaterializeToTempFileAsync(string key, CancellationToken ct = default)
    {
        var abs = ResolveAbsolutePath(key);
        if (!File.Exists(abs))
            throw new FileNotFoundException($"Blob not found: {BlobKeys.Normalize(key)}", abs);

        // Zero-copy pass-through on local filesystem
        return Task.FromResult(new BlobScratchLease(abs, disposeAsync: null));
    }

    public Task<bool> CheckHealthAsync(CancellationToken ct = default)
        => Task.FromResult(Directory.Exists(MediaRoot));

    private string ResolveAbsolutePath(string key)
    {
        var normalized = BlobKeys.Normalize(key);
        var root = MediaRoot;
        var combined = Path.GetFullPath(Path.Combine(root, normalized.Replace('/', Path.DirectorySeparatorChar)));

        var rootWithSep = root.EndsWith(Path.DirectorySeparatorChar) ? root : root + Path.DirectorySeparatorChar;
        if (!combined.StartsWith(rootWithSep, StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(combined, root, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"Resolved blob path escapes MediaRoot: '{key}'");
        }

        return combined;
    }

    private static string ComputeWeakETag(FileInfo fi)
        => $"\"{fi.Length:x}-{fi.LastWriteTimeUtc.Ticks:x}\"";

    private static string GuessContentType(string key)
    {
        var ext = Path.GetExtension(key).ToLowerInvariant();
        return ext switch
        {
            ".mp4" or ".m4v" => "video/mp4",
            ".webm" => "video/webm",
            ".mov" => "video/quicktime",
            ".mkv" => "video/x-matroska",
            ".jpg" or ".jpeg" => "image/jpeg",
            ".png" => "image/png",
            ".webp" => "image/webp",
            ".gif" => "image/gif",
            ".json" => "application/json",
            ".md" => "text/markdown",
            ".txt" => "text/plain",
            ".mp3" => "audio/mpeg",
            ".wav" => "audio/wav",
            _ => "application/octet-stream"
        };
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch
        {
            // ignore
        }
    }

    private sealed class BoundedReadStream(Stream inner, long maxBytes) : Stream
    {
        private readonly long _maxBytes = maxBytes;
        private long _remaining = maxBytes;

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => _maxBytes;
        public override long Position
        {
            get => _maxBytes - _remaining;
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            if (_remaining <= 0) return 0;
            var toRead = (int)Math.Min(count, _remaining);
            var read = inner.Read(buffer, offset, toRead);
            _remaining -= read;
            return read;
        }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (_remaining <= 0) return 0;
            if (buffer.Length > _remaining)
                buffer = buffer[..(int)_remaining];
            var read = await inner.ReadAsync(buffer, cancellationToken);
            _remaining -= read;
            return read;
        }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            if (_remaining <= 0) return Task.FromResult(0);
            var toRead = (int)Math.Min(count, _remaining);
            return ReadCoreAsync(buffer, offset, toRead, cancellationToken);
        }

        private async Task<int> ReadCoreAsync(byte[] buffer, int offset, int toRead, CancellationToken ct)
        {
            var read = await inner.ReadAsync(buffer.AsMemory(offset, toRead), ct);
            _remaining -= read;
            return read;
        }

        public override void Flush() => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing) inner.Dispose();
            base.Dispose(disposing);
        }

        public override async ValueTask DisposeAsync()
        {
            await inner.DisposeAsync();
            await base.DisposeAsync();
        }
    }
}
