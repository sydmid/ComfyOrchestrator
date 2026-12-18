using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using ComfyOrchestrator.Application.Abstractions.Comfy;
using ComfyOrchestrator.Comfy;
using Microsoft.Extensions.Options;

namespace ComfyOrchestrator.Infrastructure.Comfy;

public sealed class ComfyGatewayAdapter(
    IComfyUiClient client,
    IOptionsMonitor<ComfyUiOptions> comfyOptions) : IComfyGateway
{
    public string BaseUrl => comfyOptions.CurrentValue.BaseUrl;
    public string AssetTransfer => comfyOptions.CurrentValue.AssetTransfer;

    public ComfyGatewayCapabilities Capabilities
    {
        get
        {
            var caps = comfyOptions.CurrentValue.Capabilities;
            return new ComfyGatewayCapabilities(caps.SupportsClientPromptId, caps.InterruptIsScoped);
        }
    }
    public async Task<ComfySystemStats> GetSystemStatsAsync(CancellationToken ct = default)
    {
        var dto = await client.GetSystemStatsAsync(ct);
        return new ComfySystemStats(
            dto.ComfyUiVersion,
            dto.PythonVersion,
            dto.Devices.Select(d => new ComfySystemStatsDevice(
                d.Name,
                d.Type,
                d.VramTotal,
                d.VramFree,
                d.TorchVramTotal,
                d.TorchVramFree)).ToList());
    }

    public Task<JsonObject> GetObjectInfoAsync(CancellationToken ct = default)
        => client.GetObjectInfoAsync(ct);

    public async Task<ComfyUploadResult> UploadAsync(
        Stream content,
        string fileName,
        string type = "input",
        string subfolder = "",
        bool overwrite = true,
        CancellationToken ct = default)
    {
        var res = await client.UploadAsync(content, fileName, type, subfolder, overwrite, ct);
        return new ComfyUploadResult(res.Name, res.Subfolder, res.Type);
    }

    public async Task<ComfyPromptSubmitResult> SubmitPromptAsync(
        JsonObject workflow,
        string clientId,
        string? promptId = null,
        JsonObject? extraData = null,
        CancellationToken ct = default)
    {
        try
        {
            var res = await client.SubmitPromptAsync(workflow, clientId, promptId, extraData, ct);
            return new ComfyPromptSubmitResult(res.PromptId, res.Number, res.NodeErrors);
        }
        catch (ComfyValidationException ex)
        {
            throw new ComfyGatewayValidationException(ex.Message, ex.NodeErrors);
        }
    }

    public async Task<ComfyHistoryEntry?> GetHistoryAsync(string promptId, CancellationToken ct = default)
    {
        var dto = await client.GetHistoryAsync(promptId, ct);
        if (dto is null) return null;

        var outputs = dto.Outputs.ToDictionary(
            kv => kv.Key,
            kv => new ComfyHistoryNodeOutput(
                kv.Value.MediaByKey.ToDictionary(
                    mk => mk.Key,
                    mk => (IReadOnlyList<ComfyHistoryOutputFile>)mk.Value
                        .Select(f => new ComfyHistoryOutputFile(f.Filename, f.Subfolder, f.Type))
                        .ToList(),
                    StringComparer.Ordinal)),
            StringComparer.Ordinal);

        return new ComfyHistoryEntry(
            dto.PromptId,
            dto.StatusStr,
            dto.Completed,
            outputs,
            dto.RawJson,
            dto.ErrorType,
            dto.ErrorMessage,
            dto.ExceptionType,
            dto.NodeId,
            dto.NodeType,
            dto.Traceback);
    }

    public async Task<ComfyQueueState> GetQueueAsync(CancellationToken ct = default)
    {
        var dto = await client.GetQueueAsync(ct);
        return new ComfyQueueState(
            dto.Running.Select(i => new ComfyQueueItem(i.Number, i.PromptId, i.ExtraData)).ToList(),
            dto.Pending.Select(i => new ComfyQueueItem(i.Number, i.PromptId, i.ExtraData)).ToList());
    }

    public Task DeleteQueuedAsync(IReadOnlyList<string> promptIds, CancellationToken ct = default)
        => client.DeleteQueuedAsync(promptIds, ct);

    public Task InterruptAsync(string? promptId = null, CancellationToken ct = default)
        => client.InterruptAsync(promptId, ct);

    public Task<Stream> ViewAsync(ComfyViewFileSpec file, CancellationToken ct = default)
        => client.ViewAsync(new ComfyViewFile(file.Filename, file.Subfolder, file.Type), ct);

    public Task FreeAsync(bool unloadModels = true, bool freeMemory = true, CancellationToken ct = default)
        => client.FreeAsync(unloadModels, freeMemory, ct);

    public async IAsyncEnumerable<ComfyGatewayEvent> ConnectEventsAsync(
        string clientId,
        [EnumeratorCancellation] CancellationToken ct = default)
    {
        await foreach (var ev in client.ConnectEventsAsync(clientId, ct))
        {
            yield return ev switch
            {
                ComfyStatusEvent s => new ComfyGatewayStatusEvent(s.QueueRemaining),
                ComfyExecutionStartEvent es => new ComfyGatewayExecutionStartEvent(es.PromptId),
                ComfyExecutingEvent ex => new ComfyGatewayExecutingEvent(ex.PromptId, ex.NodeId),
                ComfyProgressEvent p => new ComfyGatewayProgressEvent(p.PromptId, p.NodeId, p.Value, p.Max),
                ComfyExecutedEvent ed => new ComfyGatewayExecutedEvent(ed.PromptId, ed.NodeId, ed.Output),
                ComfyExecutionSuccessEvent ok => new ComfyGatewayExecutionSuccessEvent(ok.PromptId),
                ComfyExecutionInterruptedEvent intr => new ComfyGatewayExecutionInterruptedEvent(intr.PromptId, intr.NodeId),
                ComfyExecutionErrorEvent err => new ComfyGatewayExecutionErrorEvent(
                    err.PromptId, err.NodeId, err.NodeType, err.ExceptionType, err.ExceptionMessage, err.Traceback),
                _ => throw new InvalidOperationException($"Unknown ComfyEvent type: {ev.GetType().Name}")
            };
        }
    }
}
