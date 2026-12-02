using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Channels;

namespace ComfyOrchestrator.MockComfy;

public sealed class MockComfyState
{
    public sealed record QueuedJob(
        int Number,
        string PromptId,
        string ClientId,
        JsonObject Workflow,
        JsonObject? ExtraData,
        string CombinedPromptText);

    public sealed class FaultConfig
    {
        public bool ForceHttp500OnPrompt { get; set; }
        public int FailNextPromptsWith500 { get; set; }
        public int FailAfterAcceptCount { get; set; }
        public bool ForceOom { get; set; }
        public bool ForceNodeError { get; set; }
        public int? WsDropAtStep { get; set; }
        public bool ForceHang { get; set; }
        public DateTimeOffset? OfflineUntilUtc { get; set; }
    }

    private int _promptNumber;
    private int _promptsReceived;
    private int _freesCalled;
    private int _uploadsCalled;
    private int _interruptsCalled;
    private int _activeCount;
    private int _maxConcurrencyObserved;

    public FaultConfig Faults { get; } = new();
    public ConcurrentDictionary<string, byte[]> UploadedInputs { get; } = new(StringComparer.Ordinal);
    public ConcurrentDictionary<string, JsonObject> History { get; } = new(StringComparer.Ordinal);
    public ConcurrentQueue<QueuedJob> PendingQueue { get; } = new();
    public ConcurrentDictionary<string, QueuedJob> RunningJobs { get; } = new(StringComparer.Ordinal);
    public ConcurrentDictionary<string, bool> InterruptedPrompts { get; } = new(StringComparer.Ordinal);
    public ConcurrentDictionary<string, bool> CancelledPendingPrompts { get; } = new(StringComparer.Ordinal);
    public ConcurrentDictionary<string, ConcurrentDictionary<WebSocket, Channel<string>>> SocketsByClient { get; } = new(StringComparer.Ordinal);
    public List<string> SubmittedPromptIds { get; } = [];
    public object Sync { get; } = new();

    public Channel<bool> Wakeup { get; } = Channel.CreateUnbounded<bool>();

    public int PromptsReceived => Volatile.Read(ref _promptsReceived);
    public int FreesCalled => Volatile.Read(ref _freesCalled);
    public int UploadsCalled => Volatile.Read(ref _uploadsCalled);
    public int InterruptsCalled => Volatile.Read(ref _interruptsCalled);
    public int ActiveCount => Volatile.Read(ref _activeCount);
    public int MaxConcurrencyObserved => Volatile.Read(ref _maxConcurrencyObserved);

    public bool IsOffline => Faults.OfflineUntilUtc is { } until && DateTimeOffset.UtcNow < until;

    public int NextPromptNumber() => Interlocked.Increment(ref _promptNumber);
    public void RecordPrompt() => Interlocked.Increment(ref _promptsReceived);
    public void RecordFree() => Interlocked.Increment(ref _freesCalled);
    public void RecordUpload() => Interlocked.Increment(ref _uploadsCalled);
    public void RecordInterrupt() => Interlocked.Increment(ref _interruptsCalled);

    public void EnterActive()
    {
        var cur = Interlocked.Increment(ref _activeCount);
        lock (Sync)
        {
            if (cur > _maxConcurrencyObserved)
                _maxConcurrencyObserved = cur;
        }
    }

    public void ExitActive() => Interlocked.Decrement(ref _activeCount);

    public void Reset()
    {
        Faults.ForceHttp500OnPrompt = false;
        Faults.FailNextPromptsWith500 = 0;
        Faults.FailAfterAcceptCount = 0;
        Faults.ForceOom = false;
        Faults.ForceNodeError = false;
        Faults.WsDropAtStep = null;
        Faults.ForceHang = false;
        Faults.OfflineUntilUtc = null;

        UploadedInputs.Clear();
        History.Clear();
        while (PendingQueue.TryDequeue(out _)) { }
        RunningJobs.Clear();
        InterruptedPrompts.Clear();
        CancelledPendingPrompts.Clear();
        lock (Sync)
        {
            SubmittedPromptIds.Clear();
            _maxConcurrencyObserved = 0;
        }
        Interlocked.Exchange(ref _promptNumber, 0);
        Interlocked.Exchange(ref _promptsReceived, 0);
        Interlocked.Exchange(ref _freesCalled, 0);
        Interlocked.Exchange(ref _uploadsCalled, 0);
        Interlocked.Exchange(ref _interruptsCalled, 0);
        Interlocked.Exchange(ref _activeCount, 0);
    }

    public async Task BroadcastToClientAsync(string clientId, object payload)
    {
        var json = JsonSerializer.Serialize(payload);
        if (SocketsByClient.TryGetValue(clientId, out var dict))
        {
            foreach (var (_, ch) in dict)
                await ch.Writer.WriteAsync(json);
        }
    }

    public async Task DropClientSocketsAsync(string clientId)
    {
        if (SocketsByClient.TryGetValue(clientId, out var dict))
        {
            foreach (var (ws, ch) in dict)
            {
                ch.Writer.TryComplete();
                try
                {
                    if (ws.State == WebSocketState.Open)
                        await ws.CloseAsync(WebSocketCloseStatus.InternalServerError, "mock ws_drop", CancellationToken.None);
                }
                catch { /* ignore */ }
            }
        }
    }
}
