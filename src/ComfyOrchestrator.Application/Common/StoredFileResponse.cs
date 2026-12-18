namespace ComfyOrchestrator.Application.Common;

public sealed record StoredFileResponse(
    string AbsolutePath,
    string ContentType,
    bool EnableRangeProcessing = false);
