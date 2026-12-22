using System.Net;
using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using ComfyOrchestrator.Application.Abstractions.Storage;
using ComfyOrchestrator.Application.Options;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ComfyOrchestrator.Infrastructure.Storage;

public sealed class SeaweedS3BlobStorage : IBlobStorage, IDisposable
{
    private readonly IAmazonS3 _s3;
    private readonly S3StorageOptions _s3Options;
    private readonly StorageOptions _storageOptions;
    private readonly ILogger<SeaweedS3BlobStorage> _logger;
    private readonly SemaphoreSlim _bucketInitLock = new(1, 1);
    private volatile bool _bucketVerified;

    public SeaweedS3BlobStorage(
        IOptions<StorageOptions> storageOptions,
        ILogger<SeaweedS3BlobStorage> logger)
    {
        _storageOptions = storageOptions.Value;
        _s3Options = storageOptions.Value.S3;
        _logger = logger;

        var config = new AmazonS3Config
        {
            ServiceURL = _s3Options.ServiceURL,
            ForcePathStyle = _s3Options.ForcePathStyle,
            UseHttp = _s3Options.UseHttp,
            AuthenticationRegion = string.IsNullOrWhiteSpace(_s3Options.Region) ? "us-east-1" : _s3Options.Region,
            // SeaweedFS S3 compatibility: avoid AWS SDK v4 mandatory trailing checksum headers
            RequestChecksumCalculation = RequestChecksumCalculation.WHEN_REQUIRED,
            ResponseChecksumValidation = ResponseChecksumValidation.WHEN_REQUIRED
        };

        var creds = new BasicAWSCredentials(_s3Options.AccessKey, _s3Options.SecretKey);
        _s3 = new AmazonS3Client(creds, config);
    }

    public string ProviderName => "SeaweedS3";

    public string LocalCacheRoot =>
        string.IsNullOrWhiteSpace(_storageOptions.LocalCacheRoot)
            ? Path.GetFullPath(_storageOptions.MediaRoot)
            : Path.GetFullPath(_storageOptions.LocalCacheRoot);

    public string CreateTempFilePath(string extension = ".tmp")
    {
        var tmpDir = Path.Combine(LocalCacheRoot, "tmp");
        Directory.CreateDirectory(tmpDir);
        var ext = string.IsNullOrWhiteSpace(extension) ? ".tmp" : (extension.StartsWith('.') ? extension : "." + extension);
        return Path.Combine(tmpDir, $"{Guid.NewGuid():N}{ext}");
    }

    public string? TryGetLocalPath(string key) => null;

    public async Task PutAsync(string key, Stream content, string contentType, CancellationToken ct = default)
    {
        await EnsureBucketAsync(ct);
        var normalized = BlobKeys.Normalize(key);

        var req = new PutObjectRequest
        {
            BucketName = _s3Options.Bucket,
            Key = normalized,
            InputStream = content,
            ContentType = string.IsNullOrWhiteSpace(contentType) ? "application/octet-stream" : contentType,
            AutoCloseStream = false,
            DisablePayloadSigning = _s3Options.UseHttp
        };

        await _s3.PutObjectAsync(req, ct);
    }

    public async Task PutFileAsync(string key, string localFilePath, string contentType, CancellationToken ct = default)
    {
        await EnsureBucketAsync(ct);
        var normalized = BlobKeys.Normalize(key);

        await using var fs = new FileStream(localFilePath, FileMode.Open, FileAccess.Read, FileShare.Read, 64 * 1024, useAsync: true);
        var req = new PutObjectRequest
        {
            BucketName = _s3Options.Bucket,
            Key = normalized,
            InputStream = fs,
            ContentType = string.IsNullOrWhiteSpace(contentType) ? "application/octet-stream" : contentType,
            AutoCloseStream = false,
            DisablePayloadSigning = _s3Options.UseHttp
        };

        await _s3.PutObjectAsync(req, ct);
    }

    public async Task<Stream> OpenReadAsync(string key, CancellationToken ct = default)
    {
        await EnsureBucketAsync(ct);
        var normalized = BlobKeys.Normalize(key);

        var resp = await _s3.GetObjectAsync(new GetObjectRequest
        {
            BucketName = _s3Options.Bucket,
            Key = normalized
        }, ct);

        return new ResponseDisposingStream(resp);
    }

    public async Task<BlobRangeResult> GetRangeAsync(string key, long? start, long? end, CancellationToken ct = default)
    {
        await EnsureBucketAsync(ct);
        var normalized = BlobKeys.Normalize(key);

        var meta = await GetMetadataAsync(normalized, ct)
            ?? throw new FileNotFoundException($"Blob not found in S3: {normalized}", normalized);

        var total = meta.ContentLength;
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
            var suffix = Math.Min(total, Math.Max(0, end!.Value));
            rangeStart = total - suffix;
            rangeEnd = total - 1;
        }

        if (total == 0)
        {
            return new BlobRangeResult(
                Stream.Null,
                ContentLength: 0,
                RangeStart: 0,
                RangeEnd: 0,
                TotalLength: 0,
                ContentType: meta.ContentType,
                ETag: meta.ETag,
                IsPartial: false);
        }

        if (rangeStart >= total || rangeEnd < rangeStart)
            throw new ArgumentOutOfRangeException(nameof(start), $"Requested range [{rangeStart}-{rangeEnd}] is outside length {total}.");

        var req = new GetObjectRequest
        {
            BucketName = _s3Options.Bucket,
            Key = normalized
        };

        if (hasRange)
            req.ByteRange = new ByteRange(rangeStart, rangeEnd);

        var resp = await _s3.GetObjectAsync(req, ct);
        var contentLength = rangeEnd - rangeStart + 1;

        return new BlobRangeResult(
            Stream: new ResponseDisposingStream(resp),
            ContentLength: contentLength,
            RangeStart: rangeStart,
            RangeEnd: rangeEnd,
            TotalLength: total,
            ContentType: string.IsNullOrWhiteSpace(resp.Headers.ContentType) ? meta.ContentType : resp.Headers.ContentType,
            ETag: string.IsNullOrWhiteSpace(resp.ETag) ? meta.ETag : resp.ETag,
            IsPartial: hasRange);
    }

    public async Task<BlobMetadata?> GetMetadataAsync(string key, CancellationToken ct = default)
    {
        await EnsureBucketAsync(ct);
        var normalized = BlobKeys.Normalize(key);

        try
        {
            var resp = await _s3.GetObjectMetadataAsync(new GetObjectMetadataRequest
            {
                BucketName = _s3Options.Bucket,
                Key = normalized
            }, ct);

            return new BlobMetadata(
                ContentLength: resp.ContentLength,
                ContentType: string.IsNullOrWhiteSpace(resp.Headers.ContentType) ? "application/octet-stream" : resp.Headers.ContentType,
                ETag: resp.ETag,
                LastModified: resp.LastModified);
        }
        catch (AmazonS3Exception ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }
    }

    public async Task<bool> ExistsAsync(string key, CancellationToken ct = default)
        => await GetMetadataAsync(key, ct) is not null;

    public async Task DeleteAsync(string key, CancellationToken ct = default)
    {
        await EnsureBucketAsync(ct);
        var normalized = BlobKeys.Normalize(key);

        await _s3.DeleteObjectAsync(new DeleteObjectRequest
        {
            BucketName = _s3Options.Bucket,
            Key = normalized
        }, ct);
    }

    public async Task DeletePrefixAsync(string prefix, CancellationToken ct = default)
    {
        var objects = await ListAsync(prefix, ct);
        if (objects.Count == 0)
            return;

        foreach (var chunk in objects.Chunk(1000))
        {
            var req = new DeleteObjectsRequest
            {
                BucketName = _s3Options.Bucket,
                Objects = chunk.Select(o => new KeyVersion { Key = o.Key }).ToList()
            };

            try
            {
                await _s3.DeleteObjectsAsync(req, ct);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Batch delete failed for prefix '{Prefix}'; falling back to single deletes.", prefix);
                foreach (var obj in chunk)
                {
                    try { await DeleteAsync(obj.Key, ct); } catch { /* best-effort */ }
                }
            }
        }
    }

    public async Task<IReadOnlyList<BlobObject>> ListAsync(string prefix = "", CancellationToken ct = default)
    {
        await EnsureBucketAsync(ct);
        var normPrefix = BlobKeys.NormalizePrefix(prefix);

        var results = new List<BlobObject>();
        string? continuationToken = null;

        do
        {
            var resp = await _s3.ListObjectsV2Async(new ListObjectsV2Request
            {
                BucketName = _s3Options.Bucket,
                Prefix = string.IsNullOrEmpty(normPrefix) ? null : normPrefix,
                ContinuationToken = continuationToken
            }, ct);

            if (resp.S3Objects is not null)
            {
                foreach (var obj in resp.S3Objects)
                {
                    results.Add(new BlobObject(
                        BlobKeys.Normalize(obj.Key),
                        obj.Size ?? 0L,
                        obj.LastModified,
                        obj.ETag));
                }
            }

            continuationToken = resp.IsTruncated == true ? resp.NextContinuationToken : null;
        }
        while (!string.IsNullOrEmpty(continuationToken));

        return results;
    }

    public async Task<BlobScratchLease> MaterializeToTempFileAsync(string key, CancellationToken ct = default)
    {
        var normalized = BlobKeys.Normalize(key);
        var ext = Path.GetExtension(normalized);
        var tmpPath = CreateTempFilePath(string.IsNullOrWhiteSpace(ext) ? ".tmp" : ext);

        try
        {
            await using var src = await OpenReadAsync(normalized, ct);
            await using var dst = new FileStream(tmpPath, FileMode.Create, FileAccess.Write, FileShare.None, 64 * 1024, useAsync: true);
            await src.CopyToAsync(dst, 64 * 1024, ct);

            return new BlobScratchLease(tmpPath, () =>
            {
                try { if (File.Exists(tmpPath)) File.Delete(tmpPath); } catch { /* ignore */ }
                return ValueTask.CompletedTask;
            });
        }
        catch
        {
            try { if (File.Exists(tmpPath)) File.Delete(tmpPath); } catch { /* ignore */ }
            throw;
        }
    }

    public async Task<bool> CheckHealthAsync(CancellationToken ct = default)
    {
        try
        {
            await EnsureBucketAsync(ct);
            await _s3.ListObjectsV2Async(new ListObjectsV2Request
            {
                BucketName = _s3Options.Bucket,
                MaxKeys = 1
            }, ct);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "SeaweedFS S3 health check failed for bucket '{Bucket}' at '{Url}'.", _s3Options.Bucket, _s3Options.ServiceURL);
            return false;
        }
    }

    private async Task EnsureBucketAsync(CancellationToken ct)
    {
        if (_bucketVerified) return;

        await _bucketInitLock.WaitAsync(ct);
        try
        {
            if (_bucketVerified) return;

            var exists = await Amazon.S3.Util.AmazonS3Util.DoesS3BucketExistV2Async(_s3, _s3Options.Bucket);
            if (!exists && _s3Options.AutoCreateBucket)
            {
                _logger.LogInformation("Creating SeaweedFS S3 bucket '{Bucket}' at '{Url}'.", _s3Options.Bucket, _s3Options.ServiceURL);
                await _s3.PutBucketAsync(new PutBucketRequest
                {
                    BucketName = _s3Options.Bucket,
                    UseClientRegion = true
                }, ct);
            }
            else if (!exists)
            {
                throw new InvalidOperationException($"SeaweedFS S3 bucket '{_s3Options.Bucket}' does not exist and AutoCreateBucket is false.");
            }

            _bucketVerified = true;
        }
        finally
        {
            _bucketInitLock.Release();
        }
    }

    public void Dispose()
    {
        _s3.Dispose();
        _bucketInitLock.Dispose();
    }

    private sealed class ResponseDisposingStream(GetObjectResponse response) : Stream
    {
        private readonly Stream _inner = response.ResponseStream;

        public override bool CanRead => _inner.CanRead;
        public override bool CanSeek => _inner.CanSeek;
        public override bool CanWrite => false;
        public override long Length => _inner.Length;
        public override long Position
        {
            get => _inner.Position;
            set => _inner.Position = value;
        }

        public override void Flush() => _inner.Flush();
        public override int Read(byte[] buffer, int offset, int count) => _inner.Read(buffer, offset, count);
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) => _inner.ReadAsync(buffer, cancellationToken);
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) => _inner.ReadAsync(buffer, offset, count, cancellationToken);
        public override long Seek(long offset, SeekOrigin origin) => _inner.Seek(offset, origin);
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _inner.Dispose();
                response.Dispose();
            }
            base.Dispose(disposing);
        }

        public override async ValueTask DisposeAsync()
        {
            await _inner.DisposeAsync();
            response.Dispose();
            await base.DisposeAsync();
        }
    }
}
