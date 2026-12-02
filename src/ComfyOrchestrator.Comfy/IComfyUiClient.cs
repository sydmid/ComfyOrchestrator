using System.Text.Json.Nodes;

namespace ComfyOrchestrator.Comfy;

public interface IComfyUiClient
{
    Task<SystemStatsDto> GetSystemStatsAsync(CancellationToken ct = default);
    Task<JsonObject> GetObjectInfoAsync(CancellationToken ct = default);
    Task<UploadResult> UploadAsync(
        Stream content,
        string fileName,
        string type = "input",
        string subfolder = "",
        bool overwrite = true,
        CancellationToken ct = default);
    Task<PromptSubmitResult> SubmitPromptAsync(
        JsonObject workflow,
        string clientId,
        string? promptId = null,
        JsonObject? extraData = null,
        CancellationToken ct = default);
    Task<HistoryEntryDto?> GetHistoryAsync(string promptId, CancellationToken ct = default);
    Task<QueueStateDto> GetQueueAsync(CancellationToken ct = default);
    Task DeleteQueuedAsync(IReadOnlyList<string> promptIds, CancellationToken ct = default);
    Task InterruptAsync(string? promptId = null, CancellationToken ct = default);
    Task<Stream> ViewAsync(ComfyViewFile file, CancellationToken ct = default);
    Task FreeAsync(bool unloadModels = true, bool freeMemory = true, CancellationToken ct = default);
    IAsyncEnumerable<ComfyEvent> ConnectEventsAsync(string clientId, CancellationToken ct = default);
}
