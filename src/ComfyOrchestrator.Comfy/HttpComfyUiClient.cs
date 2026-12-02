using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ComfyOrchestrator.Comfy;

public sealed class HttpComfyUiClient(
    IHttpClientFactory httpClientFactory,
    IOptionsMonitor<ComfyUiOptions> optionsMonitor,
    ILogger<HttpComfyUiClient> logger) : IComfyUiClient
{
    public const string IdempotentClientName = "ComfyIdempotent";
    public const string NonIdempotentClientName = "ComfyNonIdempotent";

    public async Task<SystemStatsDto> GetSystemStatsAsync(CancellationToken ct = default)
    {
        var client = CreateClient(IdempotentClientName);
        using var resp = await client.GetAsync("system_stats", ct);
        resp.EnsureSuccessStatusCode();
        var root = await resp.Content.ReadFromJsonAsync<JsonObject>(cancellationToken: ct)
            ?? throw new InvalidOperationException("Empty /system_stats response.");

        var system = root["system"] as JsonObject;
        var comfyVer = system?["comfyui_version"]?.GetValue<string>();
        var pyVer = system?["python_version"]?.GetValue<string>();

        var devices = new List<SystemStatsDeviceDto>();
        if (root["devices"] is JsonArray arr)
        {
            foreach (var item in arr.OfType<JsonObject>())
            {
                devices.Add(new SystemStatsDeviceDto(
                    Name: item["name"]?.GetValue<string>() ?? "unknown",
                    Type: item["type"]?.GetValue<string>() ?? "unknown",
                    VramTotal: item["vram_total"]?.GetValue<long>() ?? 0,
                    VramFree: item["vram_free"]?.GetValue<long>() ?? 0,
                    TorchVramTotal: item["torch_vram_total"]?.GetValue<long>(),
                    TorchVramFree: item["torch_vram_free"]?.GetValue<long>()));
            }
        }

        return new SystemStatsDto(comfyVer, pyVer, devices);
    }

    public async Task<JsonObject> GetObjectInfoAsync(CancellationToken ct = default)
    {
        var client = CreateClient(IdempotentClientName);
        using var resp = await client.GetAsync("object_info", ct);
        resp.EnsureSuccessStatusCode();
        return await resp.Content.ReadFromJsonAsync<JsonObject>(cancellationToken: ct)
            ?? new JsonObject();
    }

    public async Task<UploadResult> UploadAsync(
        Stream content,
        string fileName,
        string type = "input",
        string subfolder = "",
        bool overwrite = true,
        CancellationToken ct = default)
    {
        var client = CreateClient(NonIdempotentClientName);
        using var form = new MultipartFormDataContent();
        using var streamContent = new StreamContent(content);
        streamContent.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        form.Add(streamContent, "image", fileName);
        form.Add(new StringContent(type), "type");
        if (!string.IsNullOrEmpty(subfolder))
            form.Add(new StringContent(subfolder), "subfolder");
        form.Add(new StringContent(overwrite ? "true" : "false"), "overwrite");

        using var resp = await client.PostAsync("upload/image", form, ct);
        resp.EnsureSuccessStatusCode();
        var json = await resp.Content.ReadFromJsonAsync<JsonObject>(cancellationToken: ct)
            ?? throw new InvalidOperationException("Empty /upload/image response.");

        return new UploadResult(
            Name: json["name"]?.GetValue<string>() ?? fileName,
            Subfolder: json["subfolder"]?.GetValue<string>() ?? subfolder,
            Type: json["type"]?.GetValue<string>() ?? type);
    }

    public async Task<PromptSubmitResult> SubmitPromptAsync(
        JsonObject workflow,
        string clientId,
        string? promptId = null,
        JsonObject? extraData = null,
        CancellationToken ct = default)
    {
        var client = CreateClient(NonIdempotentClientName);
        var payload = new JsonObject
        {
            ["prompt"] = workflow.DeepClone(),
            ["client_id"] = clientId
        };
        if (!string.IsNullOrEmpty(promptId))
            payload["prompt_id"] = promptId;
        if (extraData is not null)
            payload["extra_data"] = extraData.DeepClone();

        using var resp = await client.PostAsJsonAsync("prompt", payload, ct);
        var bodyText = await resp.Content.ReadAsStringAsync(ct);

        if (resp.StatusCode == HttpStatusCode.BadRequest)
        {
            JsonObject? errObj = null;
            try { errObj = JsonNode.Parse(bodyText) as JsonObject; } catch { /* ignore */ }
            var nodeErrors = errObj?["node_errors"] as JsonObject;
            var msg = errObj?["error"]?["message"]?.GetValue<string>() ?? "ComfyUI rejected workflow (400).";
            throw new ComfyValidationException(msg, nodeErrors ?? errObj);
        }

        resp.EnsureSuccessStatusCode();
        var json = JsonNode.Parse(bodyText) as JsonObject
            ?? throw new InvalidOperationException("Invalid /prompt JSON response.");

        var returnedId = json["prompt_id"]?.GetValue<string>()
            ?? throw new InvalidOperationException("Missing prompt_id in /prompt response.");
        var number = json["number"]?.GetValue<int>() ?? 0;
        var warnNodeErrors = json["node_errors"] as JsonObject;
        if (warnNodeErrors is { Count: > 0 })
            throw new ComfyValidationException("Workflow has node_errors.", warnNodeErrors);

        return new PromptSubmitResult(returnedId, number, warnNodeErrors);
    }

    public async Task<HistoryEntryDto?> GetHistoryAsync(string promptId, CancellationToken ct = default)
    {
        var client = CreateClient(IdempotentClientName);
        using var resp = await client.GetAsync($"history/{Uri.EscapeDataString(promptId)}", ct);
        resp.EnsureSuccessStatusCode();

        var root = await resp.Content.ReadFromJsonAsync<JsonObject>(cancellationToken: ct);
        if (root is null || root[promptId] is not JsonObject entry)
            return null;

        var status = entry["status"] as JsonObject;
        var statusStr = status?["status_str"]?.GetValue<string>();
        var completed = status?["completed"]?.GetValue<bool>() ?? false;

        string? errType = null, errMsg = null, excType = null, nodeId = null, nodeType = null, traceback = null;
        if (status?["messages"] is JsonArray msgs)
        {
            foreach (var msgItem in msgs.OfType<JsonArray>())
            {
                if (msgItem.Count >= 2 && msgItem[0]?.GetValue<string>() == "execution_error" && msgItem[1] is JsonObject details)
                {
                    errType = "execution_error";
                    errMsg = details["exception_message"]?.GetValue<string>();
                    excType = details["exception_type"]?.GetValue<string>();
                    nodeId = details["node_id"]?.GetValue<string>();
                    nodeType = details["node_type"]?.GetValue<string>();
                    traceback = details["traceback"]?.ToJsonString();
                }
            }
        }

        var outputs = new Dictionary<string, HistoryNodeOutputDto>(StringComparer.Ordinal);
        if (entry["outputs"] is JsonObject outObj)
        {
            foreach (var (nId, nVal) in outObj)
            {
                if (nVal is not JsonObject nObj) continue;
                var byKey = new Dictionary<string, IReadOnlyList<HistoryOutputFileDto>>(StringComparer.OrdinalIgnoreCase);
                foreach (var (key, kVal) in nObj)
                {
                    if (kVal is not JsonArray fileArr) continue;
                    var list = new List<HistoryOutputFileDto>();
                    foreach (var f in fileArr.OfType<JsonObject>())
                    {
                        var fn = f["filename"]?.GetValue<string>();
                        if (string.IsNullOrEmpty(fn)) continue;
                        list.Add(new HistoryOutputFileDto(
                            Filename: fn,
                            Subfolder: f["subfolder"]?.GetValue<string>() ?? "",
                            Type: f["type"]?.GetValue<string>() ?? "output"));
                    }
                    byKey[key] = list;
                }
                outputs[nId] = new HistoryNodeOutputDto(byKey);
            }
        }

        return new HistoryEntryDto(promptId, statusStr, completed, outputs, entry, errType, errMsg, excType, nodeId, nodeType, traceback);
    }

    public async Task<QueueStateDto> GetQueueAsync(CancellationToken ct = default)
    {
        var client = CreateClient(IdempotentClientName);
        using var resp = await client.GetAsync("queue", ct);
        resp.EnsureSuccessStatusCode();
        var root = await resp.Content.ReadFromJsonAsync<JsonObject>(cancellationToken: ct) ?? new JsonObject();

        return new QueueStateDto(
            Running: ParseQueueItems(root["queue_running"] as JsonArray),
            Pending: ParseQueueItems(root["queue_pending"] as JsonArray));
    }

    public async Task DeleteQueuedAsync(IReadOnlyList<string> promptIds, CancellationToken ct = default)
    {
        if (promptIds.Count == 0) return;
        var client = CreateClient(NonIdempotentClientName);
        var payload = new JsonObject { ["delete"] = new JsonArray(promptIds.Select(id => JsonValue.Create(id)).ToArray()) };
        using var resp = await client.PostAsJsonAsync("queue", payload, ct);
        resp.EnsureSuccessStatusCode();
    }

    public async Task InterruptAsync(string? promptId = null, CancellationToken ct = default)
    {
        var client = CreateClient(NonIdempotentClientName);
        var payload = string.IsNullOrEmpty(promptId)
            ? new JsonObject()
            : new JsonObject { ["prompt_id"] = promptId };
        using var resp = await client.PostAsJsonAsync("interrupt", payload, ct);
        resp.EnsureSuccessStatusCode();
    }

    public async Task<Stream> ViewAsync(ComfyViewFile file, CancellationToken ct = default)
    {
        var client = CreateClient(IdempotentClientName);
        var url = $"view?filename={Uri.EscapeDataString(file.Filename)}&subfolder={Uri.EscapeDataString(file.Subfolder)}&type={Uri.EscapeDataString(file.Type)}";
        var resp = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
        try
        {
            resp.EnsureSuccessStatusCode();
            return await resp.Content.ReadAsStreamAsync(ct);
        }
        catch
        {
            resp.Dispose();
            throw;
        }
    }

    public async Task FreeAsync(bool unloadModels = true, bool freeMemory = true, CancellationToken ct = default)
    {
        var client = CreateClient(NonIdempotentClientName);
        var payload = new JsonObject
        {
            ["unload_models"] = unloadModels,
            ["free_memory"] = freeMemory
        };
        using var resp = await client.PostAsJsonAsync("free", payload, ct);
        resp.EnsureSuccessStatusCode();
    }

    public async IAsyncEnumerable<ComfyEvent> ConnectEventsAsync(
        string clientId,
        [EnumeratorCancellation] CancellationToken ct = default)
    {
        var opts = optionsMonitor.CurrentValue;
        var baseUri = new Uri(opts.BaseUrl.TrimEnd('/') + "/");
        var wsScheme = baseUri.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase) ? "wss" : "ws";
        var wsUri = new UriBuilder(baseUri)
        {
            Scheme = wsScheme,
            Path = baseUri.AbsolutePath.TrimEnd('/') + "/ws",
            Query = $"clientId={Uri.EscapeDataString(clientId)}"
        }.Uri;

        using var ws = new ClientWebSocket();
        foreach (var (k, v) in opts.Headers)
            ws.Options.SetRequestHeader(k, v);

        await ws.ConnectAsync(wsUri, ct);
        logger.LogDebug("Connected ComfyUI WebSocket at {Uri}", wsUri);

        var buffer = new byte[64 * 1024];
        using var ms = new MemoryStream();

        while (ws.State == WebSocketState.Open && !ct.IsCancellationRequested)
        {
            ms.SetLength(0);
            WebSocketReceiveResult result;
            do
            {
                result = await ws.ReceiveAsync(buffer, ct);
                if (result.MessageType == WebSocketMessageType.Close)
                {
                    await ws.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "bye", CancellationToken.None);
                    yield break;
                }
                if (result.MessageType == WebSocketMessageType.Text)
                    ms.Write(buffer, 0, result.Count);
            } while (!result.EndOfMessage);

            if (result.MessageType != WebSocketMessageType.Text || ms.Length == 0)
                continue;

            var text = Encoding.UTF8.GetString(ms.GetBuffer(), 0, (int)ms.Length);
            var parsed = ParseWsMessage(text);
            if (parsed is not null)
                yield return parsed;
        }
    }

    private HttpClient CreateClient(string name)
    {
        var opts = optionsMonitor.CurrentValue;
        var client = httpClientFactory.CreateClient(name);
        client.BaseAddress = new Uri(opts.BaseUrl.TrimEnd('/') + "/");
        client.Timeout = TimeSpan.FromSeconds(Math.Max(5, opts.RequestTimeoutSeconds));
        foreach (var (k, v) in opts.Headers)
            client.DefaultRequestHeaders.TryAddWithoutValidation(k, v);
        return client;
    }

    private static IReadOnlyList<QueueItemDto> ParseQueueItems(JsonArray? arr)
    {
        var list = new List<QueueItemDto>();
        if (arr is null) return list;
        foreach (var item in arr.OfType<JsonArray>())
        {
            if (item.Count < 2) continue;
            var num = item[0]?.GetValue<int>() ?? 0;
            var pid = item[1]?.GetValue<string>() ?? "";
            var extra = item.Count >= 4 ? item[3] as JsonObject : null;
            list.Add(new QueueItemDto(num, pid, extra));
        }
        return list;
    }

    internal static ComfyEvent? ParseWsMessage(string jsonText)
    {
        JsonObject? root;
        try { root = JsonNode.Parse(jsonText) as JsonObject; }
        catch (JsonException) { return null; }
        if (root is null) return null;

        var type = root["type"]?.GetValue<string>();
        var data = root["data"] as JsonObject;
        if (string.IsNullOrEmpty(type) || data is null) return null;

        return type switch
        {
            "status" => new ComfyStatusEvent(
                data["status"]?["exec_info"]?["queue_remaining"]?.GetValue<int>() ?? 0),
            "execution_start" => new ComfyExecutionStartEvent(
                data["prompt_id"]?.GetValue<string>() ?? ""),
            "executing" => new ComfyExecutingEvent(
                data["prompt_id"]?.GetValue<string>() ?? "",
                data["node"]?.GetValue<string>()),
            "progress" => new ComfyProgressEvent(
                data["prompt_id"]?.GetValue<string>() ?? "",
                data["node"]?.GetValue<string>(),
                data["value"]?.GetValue<int>() ?? 0,
                data["max"]?.GetValue<int>() ?? 0),
            "executed" => new ComfyExecutedEvent(
                data["prompt_id"]?.GetValue<string>() ?? "",
                data["node"]?.GetValue<string>() ?? "",
                data["output"] as JsonObject ?? new JsonObject()),
            "execution_success" => new ComfyExecutionSuccessEvent(
                data["prompt_id"]?.GetValue<string>() ?? ""),
            "execution_interrupted" => new ComfyExecutionInterruptedEvent(
                data["prompt_id"]?.GetValue<string>() ?? "",
                data["node_id"]?.GetValue<string>()),
            "execution_error" => new ComfyExecutionErrorEvent(
                data["prompt_id"]?.GetValue<string>() ?? "",
                data["node_id"]?.GetValue<string>(),
                data["node_type"]?.GetValue<string>(),
                data["exception_type"]?.GetValue<string>(),
                data["exception_message"]?.GetValue<string>(),
                data["traceback"]?.ToJsonString()),
            _ => null
        };
    }
}
