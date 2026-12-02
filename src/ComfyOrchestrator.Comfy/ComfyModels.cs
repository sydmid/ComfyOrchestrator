using System.Text.Json.Nodes;

namespace ComfyOrchestrator.Comfy;

public sealed record SystemStatsDto(
    string? ComfyUiVersion,
    string? PythonVersion,
    IReadOnlyList<SystemStatsDeviceDto> Devices);

public sealed record SystemStatsDeviceDto(
    string Name,
    string Type,
    long VramTotal,
    long VramFree,
    long? TorchVramTotal = null,
    long? TorchVramFree = null);

public sealed record UploadResult(
    string Name,
    string Subfolder,
    string Type);

public sealed record PromptSubmitResult(
    string PromptId,
    int Number,
    JsonObject? NodeErrors);

public sealed record QueueStateDto(
    IReadOnlyList<QueueItemDto> Running,
    IReadOnlyList<QueueItemDto> Pending);

public sealed record QueueItemDto(
    int Number,
    string PromptId,
    JsonObject? ExtraData);

public sealed record HistoryEntryDto(
    string PromptId,
    string? StatusStr,
    bool Completed,
    IReadOnlyDictionary<string, HistoryNodeOutputDto> Outputs,
    JsonObject RawJson,
    string? ErrorType = null,
    string? ErrorMessage = null,
    string? ExceptionType = null,
    string? NodeId = null,
    string? NodeType = null,
    string? Traceback = null);

public sealed record HistoryNodeOutputDto(
    IReadOnlyDictionary<string, IReadOnlyList<HistoryOutputFileDto>> MediaByKey);

public sealed record HistoryOutputFileDto(
    string Filename,
    string Subfolder,
    string Type);

public sealed record ComfyViewFile(
    string Filename,
    string Subfolder,
    string Type);

public abstract record ComfyEvent;

public sealed record ComfyStatusEvent(int QueueRemaining) : ComfyEvent;
public sealed record ComfyExecutionStartEvent(string PromptId) : ComfyEvent;
public sealed record ComfyExecutingEvent(string PromptId, string? NodeId) : ComfyEvent;
public sealed record ComfyProgressEvent(string PromptId, string? NodeId, int Value, int Max) : ComfyEvent;
public sealed record ComfyExecutedEvent(string PromptId, string NodeId, JsonObject Output) : ComfyEvent;
public sealed record ComfyExecutionSuccessEvent(string PromptId) : ComfyEvent;
public sealed record ComfyExecutionInterruptedEvent(string PromptId, string? NodeId) : ComfyEvent;
public sealed record ComfyExecutionErrorEvent(
    string PromptId,
    string? NodeId,
    string? NodeType,
    string? ExceptionType,
    string? ExceptionMessage,
    string? Traceback) : ComfyEvent;

public sealed class ComfyValidationException(string message, JsonObject? nodeErrors)
    : Exception(message)
{
    public JsonObject? NodeErrors { get; } = nodeErrors;
}
