using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using System.Threading.Channels;

namespace ComfyOrchestrator.Comfy;

public sealed class InMemoryFakeComfyUiClient : IComfyUiClient
{
    private readonly Channel<ComfyEvent> _events = Channel.CreateUnbounded<ComfyEvent>();
    private int _promptCounter;

    public bool IsOffline { get; set; }
    public int FreeCallCount { get; private set; }
    public List<string> SubmittedPromptIds { get; } = [];
    public Dictionary<string, HistoryEntryDto> History { get; } = new(StringComparer.Ordinal);
    public byte[] SampleVideoBytes { get; set; } = [0x00, 0x00, 0x00, 0x18, 0x66, 0x74, 0x79, 0x70];

    public Task<SystemStatsDto> GetSystemStatsAsync(CancellationToken ct = default)
    {
        if (IsOffline) throw new HttpRequestException("Simulated offline.");
        return Task.FromResult(new SystemStatsDto(
            "0.3.0-fake",
            "3.12.0",
            [new SystemStatsDeviceDto("Fake GPU", "cuda", 24L * 1024 * 1024 * 1024, 20L * 1024 * 1024 * 1024)]));
    }

    public Task<JsonObject> GetObjectInfoAsync(CancellationToken ct = default)
        => Task.FromResult(new JsonObject());

    public Task<UploadResult> UploadAsync(Stream content, string fileName, string type = "input", string subfolder = "", bool overwrite = true, CancellationToken ct = default)
        => Task.FromResult(new UploadResult(fileName, subfolder, type));

    public Task<PromptSubmitResult> SubmitPromptAsync(JsonObject workflow, string clientId, string? promptId = null, JsonObject? extraData = null, CancellationToken ct = default)
    {
        if (IsOffline) throw new HttpRequestException("Simulated offline.");
        var pid = promptId ?? Guid.NewGuid().ToString("N");
        SubmittedPromptIds.Add(pid);
        return Task.FromResult(new PromptSubmitResult(pid, Interlocked.Increment(ref _promptCounter), null));
    }

    public Task<HistoryEntryDto?> GetHistoryAsync(string promptId, CancellationToken ct = default)
        => Task.FromResult(History.GetValueOrDefault(promptId));

    public Task<QueueStateDto> GetQueueAsync(CancellationToken ct = default)
        => Task.FromResult(new QueueStateDto([], []));

    public Task DeleteQueuedAsync(IReadOnlyList<string> promptIds, CancellationToken ct = default)
        => Task.CompletedTask;

    public Task InterruptAsync(string? promptId = null, CancellationToken ct = default)
        => Task.CompletedTask;

    public Task<Stream> ViewAsync(ComfyViewFile file, CancellationToken ct = default)
        => Task.FromResult<Stream>(new MemoryStream(SampleVideoBytes, writable: false));

    public Task FreeAsync(bool unloadModels = true, bool freeMemory = true, CancellationToken ct = default)
    {
        FreeCallCount++;
        return Task.CompletedTask;
    }

    public async IAsyncEnumerable<ComfyEvent> ConnectEventsAsync(string clientId, [EnumeratorCancellation] CancellationToken ct = default)
    {
        await foreach (var ev in _events.Reader.ReadAllAsync(ct))
            yield return ev;
    }

    public ValueTask EmitAsync(ComfyEvent ev) => _events.Writer.WriteAsync(ev);
}
