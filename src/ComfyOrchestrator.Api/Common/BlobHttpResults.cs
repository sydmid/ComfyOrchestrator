using ComfyOrchestrator.Application.Abstractions.Storage;
using ComfyOrchestrator.Application.Common;
using Microsoft.Net.Http.Headers;

namespace ComfyOrchestrator.Api.Common;

public static class BlobHttpResults
{
    public static async Task<IResult> ToBlobResultAsync(
        this StoredFileResponse file,
        HttpContext httpContext,
        IBlobStorage blobStorage,
        string? fileDownloadName = null,
        CancellationToken ct = default)
    {
        if (!string.IsNullOrWhiteSpace(file.AbsolutePath) && File.Exists(file.AbsolutePath))
        {
            return Results.File(
                file.AbsolutePath,
                file.ContentType,
                fileDownloadName: fileDownloadName,
                enableRangeProcessing: file.EnableRangeProcessing);
        }

        var meta = await blobStorage.GetMetadataAsync(file.StorageKey, ct);
        if (meta is null)
            return Results.NotFound();

        return new StreamingBlobResult(blobStorage, file.StorageKey, file.ContentType, meta, file.EnableRangeProcessing, fileDownloadName);
    }

    private sealed class StreamingBlobResult(
        IBlobStorage blobStorage,
        string key,
        string contentType,
        BlobMetadata meta,
        bool enableRangeProcessing,
        string? fileDownloadName) : IResult
    {
        public async Task ExecuteAsync(HttpContext httpContext)
        {
            var resp = httpContext.Response;
            var ct = httpContext.RequestAborted;

            if (!string.IsNullOrWhiteSpace(meta.ETag))
                resp.Headers.ETag = meta.ETag;

            if (!string.IsNullOrWhiteSpace(fileDownloadName))
            {
                var cd = new ContentDispositionHeaderValue("attachment");
                cd.SetHttpFileName(fileDownloadName);
                resp.Headers.ContentDisposition = cd.ToString();
            }

            if (enableRangeProcessing)
                resp.Headers.AcceptRanges = "bytes";

            long? start = null;
            long? end = null;
            var isRangeRequest = false;

            if (enableRangeProcessing && httpContext.Request.Headers.TryGetValue(HeaderNames.Range, out var rangeHeader))
            {
                var raw = rangeHeader.ToString();
                if (RangeHeaderValue.TryParse(raw, out var parsed) &&
                    string.Equals(parsed.Unit.Value, "bytes", StringComparison.OrdinalIgnoreCase) &&
                    parsed.Ranges.Count == 1)
                {
                    var r = parsed.Ranges.First();
                    start = r.From;
                    end = r.To;
                    if (!start.HasValue && end.HasValue)
                    {
                        // Suffix range already represented as start=null, end=suffix
                    }

                    // Validate against total length before opening stream
                    if (meta.ContentLength == 0 ||
                        (start.HasValue && start.Value >= meta.ContentLength) ||
                        (start.HasValue && end.HasValue && end.Value < start.Value))
                    {
                        resp.StatusCode = StatusCodes.Status416RangeNotSatisfiable;
                        resp.Headers.ContentRange = $"bytes */{meta.ContentLength}";
                        return;
                    }

                    isRangeRequest = true;
                }
            }

            var range = await blobStorage.GetRangeAsync(key, isRangeRequest ? start : null, isRangeRequest ? end : null, ct);
            await using (range.Stream)
            {
                resp.ContentType = string.IsNullOrWhiteSpace(contentType) ? range.ContentType : contentType;
                resp.ContentLength = range.ContentLength;

                if (isRangeRequest && range.IsPartial)
                {
                    resp.StatusCode = StatusCodes.Status206PartialContent;
                    resp.Headers.ContentRange = $"bytes {range.RangeStart}-{range.RangeEnd}/{range.TotalLength}";
                }
                else
                {
                    resp.StatusCode = StatusCodes.Status200OK;
                }

                await range.Stream.CopyToAsync(resp.Body, 64 * 1024, ct);
            }
        }
    }
}
