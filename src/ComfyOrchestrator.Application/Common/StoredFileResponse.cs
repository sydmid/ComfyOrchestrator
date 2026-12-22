namespace ComfyOrchestrator.Application.Common;

public sealed record StoredFileResponse(
    string StorageKey,
    string ContentType,
    bool EnableRangeProcessing = false,
    string? AbsolutePath = null);
