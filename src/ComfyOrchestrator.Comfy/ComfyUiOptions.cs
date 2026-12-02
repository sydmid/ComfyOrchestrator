namespace ComfyOrchestrator.Comfy;

public sealed class ComfyUiOptions
{
    public const string SectionName = "ComfyUi";

    public string Provider { get; set; } = "Http"; // Http | InMemoryFake
    public string BaseUrl { get; set; } = "http://127.0.0.1:8189";
    public Dictionary<string, string> Headers { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public int HeartbeatSeconds { get; set; } = 10;
    public int RequestTimeoutSeconds { get; set; } = 30;
    public int WsBackoffMinMs { get; set; } = 500;
    public int WsBackoffMaxMs { get; set; } = 15000;
    public string AssetTransfer { get; set; } = "Http"; // Http | SharedPath
    public string? InputSharePath { get; set; }
    public ComfyCapabilitiesOptions Capabilities { get; set; } = new();
    public ComfyFreeOptions Free { get; set; } = new();
}

public sealed class ComfyCapabilitiesOptions
{
    public bool SupportsClientPromptId { get; set; }
    public bool InterruptIsScoped { get; set; }
}

public sealed class ComfyFreeOptions
{
    public string Policy { get; set; } = "OnOomAndIdle"; // Never | OnOom | OnOomAndIdle | AfterEachJob
    public int IdleMinutes { get; set; } = 10;
}
