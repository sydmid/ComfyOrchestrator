namespace ComfyOrchestrator.Application.Abstractions.Storage;

public static class BlobKeys
{
    public static string Normalize(string key)
    {
        if (string.IsNullOrWhiteSpace(key))
            throw new ArgumentException("Blob key must not be empty.", nameof(key));

        var normalized = key.Replace('\\', '/').Trim();
        while (normalized.StartsWith('/'))
            normalized = normalized[1..];

        var parts = normalized.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0)
            throw new ArgumentException($"Blob key '{key}' is invalid.", nameof(key));

        foreach (var part in parts)
        {
            if (part is "." or "..")
                throw new ArgumentException($"Blob key '{key}' contains invalid path segment '{part}'.", nameof(key));
        }

        return string.Join('/', parts);
    }

    public static string NormalizePrefix(string prefix)
    {
        if (string.IsNullOrWhiteSpace(prefix))
            return string.Empty;

        var normalized = prefix.Replace('\\', '/').Trim();
        while (normalized.StartsWith('/'))
            normalized = normalized[1..];

        var parts = normalized.Split('/', StringSplitOptions.RemoveEmptyEntries);
        foreach (var part in parts)
        {
            if (part is "." or "..")
                throw new ArgumentException($"Blob prefix '{prefix}' contains invalid path segment '{part}'.", nameof(prefix));
        }

        return parts.Length == 0 ? string.Empty : string.Join('/', parts) + "/";
    }

    public static string Combine(params string[] segments)
    {
        var nonEmpty = segments.Where(s => !string.IsNullOrWhiteSpace(s));
        return Normalize(string.Join('/', nonEmpty));
    }
}

public sealed record BlobMetadata(
    long ContentLength,
    string ContentType,
    string? ETag = null,
    DateTimeOffset? LastModified = null);

public sealed record BlobObject(
    string Key,
    long SizeBytes,
    DateTimeOffset? LastModified = null,
    string? ETag = null);

public sealed record BlobRangeResult(
    Stream Stream,
    long ContentLength,
    long RangeStart,
    long RangeEnd,
    long TotalLength,
    string ContentType,
    string? ETag,
    bool IsPartial);

public sealed class BlobScratchLease(string filePath, Func<ValueTask>? disposeAsync = null) : IAsyncDisposable
{
    private int _disposed;

    public string FilePath { get; } = filePath;

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
            return;

        if (disposeAsync is not null)
        {
            try
            {
                await disposeAsync();
            }
            catch
            {
                // Best-effort temp file cleanup
            }
        }
    }
}

public interface IBlobStorage
{
    string ProviderName { get; }

    /// <summary>
    /// Root directory on the local machine used for ephemeral scratch files (tmp/) and logs/.
    /// Always a real local filesystem path even when ProviderName is "SeaweedS3".
    /// </summary>
    string LocalCacheRoot { get; }

    Task PutAsync(string key, Stream content, string contentType, CancellationToken ct = default);
    Task PutFileAsync(string key, string localFilePath, string contentType, CancellationToken ct = default);
    Task<Stream> OpenReadAsync(string key, CancellationToken ct = default);
    Task<BlobRangeResult> GetRangeAsync(string key, long? start, long? end, CancellationToken ct = default);
    Task<BlobMetadata?> GetMetadataAsync(string key, CancellationToken ct = default);
    Task<bool> ExistsAsync(string key, CancellationToken ct = default);
    Task DeleteAsync(string key, CancellationToken ct = default);
    Task DeletePrefixAsync(string prefix, CancellationToken ct = default);
    Task<IReadOnlyList<BlobObject>> ListAsync(string prefix = "", CancellationToken ct = default);

    /// <summary>
    /// Ensures the object is readable from a real local file path for native tools like FFmpeg.
    /// Zero-copy pass-through on LocalBlobStorage; downloads to local tmp/ and deletes on dispose on S3.
    /// </summary>
    Task<BlobScratchLease> MaterializeToTempFileAsync(string key, CancellationToken ct = default);

    /// <summary>
    /// Allocates a unique temp file path under local tmp/ (never in S3).
    /// Caller is responsible for deleting it after use.
    /// </summary>
    string CreateTempFilePath(string extension = ".tmp");

    /// <summary>
    /// Returns the absolute local path when backed by LocalBlobStorage; null for remote providers.
    /// </summary>
    string? TryGetLocalPath(string key);

    Task<bool> CheckHealthAsync(CancellationToken ct = default);
}
