using System.Text.Json.Nodes;

namespace ComfyOrchestrator.Application.Abstractions.Comfy;

public sealed record ComfyGatewayCapabilities(
    bool SupportsClientPromptId,
    bool InterruptIsScoped);

public sealed record ComfySystemStats(
    string? ComfyUiVersion,
    string? PythonVersion,
    IReadOnlyList<ComfySystemStatsDevice> Devices);

public sealed record ComfySystemStatsDevice(
    string Name,
    string Type,
    long VramTotal,
    long VramFree,
    long? TorchVramTotal = null,
    long? TorchVramFree = null);

public sealed record ComfyUploadResult(
    string Name,
    string Subfolder,
    string Type);

public sealed record ComfyPromptSubmitResult(
    string PromptId,
    int Number,
    JsonObject? NodeErrors);

public sealed record ComfyQueueState(
    IReadOnlyList<ComfyQueueItem> Running,
    IReadOnlyList<ComfyQueueItem> Pending);

public sealed record ComfyQueueItem(
    int Number,
    string PromptId,
    JsonObject? ExtraData);

public sealed record ComfyHistoryEntry(
    string PromptId,
    string? StatusStr,
    bool Completed,
    IReadOnlyDictionary<string, ComfyHistoryNodeOutput> Outputs,
    JsonObject RawJson,
    string? ErrorType = null,
    string? ErrorMessage = null,
    string? ExceptionType = null,
    string? NodeId = null,
    string? NodeType = null,
    string? Traceback = null);

public sealed record ComfyHistoryNodeOutput(
    IReadOnlyDictionary<string, IReadOnlyList<ComfyHistoryOutputFile>> MediaByKey);

public sealed record ComfyHistoryOutputFile(
    string Filename,
    string Subfolder,
    string Type);

public sealed record ComfyViewFileSpec(
    string Filename,
    string Subfolder,
    string Type);

public abstract record ComfyGatewayEvent;

public sealed record ComfyGatewayStatusEvent(int QueueRemaining) : ComfyGatewayEvent;
public sealed record ComfyGatewayExecutionStartEvent(string PromptId) : ComfyGatewayEvent;
public sealed record ComfyGatewayExecutingEvent(string PromptId, string? NodeId) : ComfyGatewayEvent;
public sealed record ComfyGatewayProgressEvent(string PromptId, string? NodeId, int Value, int Max) : ComfyGatewayEvent;
public sealed record ComfyGatewayExecutedEvent(string PromptId, string NodeId, JsonObject Output) : ComfyGatewayEvent;
public sealed record ComfyGatewayExecutionSuccessEvent(string PromptId) : ComfyGatewayEvent;
public sealed record ComfyGatewayExecutionInterruptedEvent(string PromptId, string? NodeId) : ComfyGatewayEvent;
public sealed record ComfyGatewayExecutionErrorEvent(
    string PromptId,
    string? NodeId,
    string? NodeType,
    string? ExceptionType,
    string? ExceptionMessage,
    string? Traceback) : ComfyGatewayEvent;

public sealed class ComfyGatewayValidationException(string message, JsonObject? nodeErrors)
    : Exception(message)
{
    public JsonObject? NodeErrors { get; } = nodeErrors;
}

public interface IComfyGateway
{
    string BaseUrl { get; }
    string AssetTransfer { get; }
    ComfyGatewayCapabilities Capabilities { get; }
    Task<ComfySystemStats> GetSystemStatsAsync(CancellationToken ct = default);
    Task<JsonObject> GetObjectInfoAsync(CancellationToken ct = default);
    Task<ComfyUploadResult> UploadAsync(
        Stream content,
        string fileName,
        string type = "input",
        string subfolder = "",
        bool overwrite = true,
        CancellationToken ct = default);
    Task<ComfyPromptSubmitResult> SubmitPromptAsync(
        JsonObject workflow,
        string clientId,
        string? promptId = null,
        JsonObject? extraData = null,
        CancellationToken ct = default);
    Task<ComfyHistoryEntry?> GetHistoryAsync(string promptId, CancellationToken ct = default);
    Task<ComfyQueueState> GetQueueAsync(CancellationToken ct = default);
    Task DeleteQueuedAsync(IReadOnlyList<string> promptIds, CancellationToken ct = default);
    Task InterruptAsync(string? promptId = null, CancellationToken ct = default);
    Task<Stream> ViewAsync(ComfyViewFileSpec file, CancellationToken ct = default);
    Task FreeAsync(bool unloadModels = true, bool freeMemory = true, CancellationToken ct = default);
    IAsyncEnumerable<ComfyGatewayEvent> ConnectEventsAsync(string clientId, CancellationToken ct = default);
}
