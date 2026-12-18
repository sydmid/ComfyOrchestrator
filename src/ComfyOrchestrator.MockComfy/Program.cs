using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading.Channels;
using ComfyOrchestrator.MockComfy;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);

builder.Services.Configure<MockComfyOptions>(builder.Configuration.GetSection(MockComfyOptions.SectionName));
builder.Services.AddSingleton<MockComfyState>();
builder.Services.AddHostedService<MockComfyWorker>();

if (args.Length == 0 && string.IsNullOrEmpty(builder.Configuration["urls"]))
{
    builder.WebHost.UseUrls("http://127.0.0.1:8189");
}

var app = builder.Build();
app.UseWebSockets();

// Simulated offline gate (ignores /__mock/* admin routes)
app.Use(async (ctx, next) =>
{
    if (!ctx.Request.Path.StartsWithSegments("/__mock"))
    {
        var state = ctx.RequestServices.GetRequiredService<MockComfyState>();
        if (state.IsOffline)
        {
            ctx.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            await ctx.Response.WriteAsJsonAsync(new { error = "MockComfy simulated offline" });
            return;
        }
    }
    await next();
});

app.MapGet("/system_stats", (MockComfyState state, IOptionsMonitor<MockComfyOptions> opts) =>
{
    var o = opts.CurrentValue;
    var vramFree = state.ActiveCount > 0 ? o.VramFreeBusyBytes : o.VramFreeIdleBytes;
    return Results.Ok(new
    {
        system = new
        {
            os = "windows-mock",
            comfyui_version = "0.3.10-mock",
            python_version = "3.12.0",
            pytorch_version = "2.5.1+cu124"
        },
        devices = new[]
        {
            new
            {
                name = "cuda:0 NVIDIA GeForce RTX 4090 (Mock)",
                type = "cuda",
                index = 0,
                vram_total = o.VramTotalBytes,
                vram_free = vramFree,
                torch_vram_total = o.VramTotalBytes,
                torch_vram_free = vramFree
            }
        }
    });
});

app.MapGet("/object_info", (MockComfyState state) =>
{
    var uploadedList = state.UploadedInputs.Keys.OrderBy(x => x).ToArray();
    return Results.Ok(new Dictionary<string, object>
    {
        ["MockTextEncode"] = new { input = new { required = new { text = new object[] { "STRING", new { multiline = true } } } } },
        ["MockSampler"] = new { input = new { required = new { seed = new object[] { "INT" }, steps = new object[] { "INT" } } } },
        ["MockLoadImage"] = new { input = new { required = new { image = new object[] { uploadedList } } } },
        ["MockEmptyLatentVideo"] = new { input = new { required = new { width = new object[] { "INT" }, height = new object[] { "INT" }, length = new object[] { "INT" } } } },
        ["MockSaveVideo"] = new { input = new { required = new { filename_prefix = new object[] { "STRING" } } } },
        ["MockSaveImage"] = new { input = new { required = new { filename_prefix = new object[] { "STRING" } } } },
        ["MockUNETLoader"] = new { input = new { required = new { unet_name = new object[] { new[] { "mock_minimax_h3.safetensors", "mock_flux_dev.safetensors" } } } } },
        ["MockDecodeAndSaveVideo"] = new
        {
            input = new
            {
                required = new
                {
                    filename_prefix = new object[] { "STRING" },
                    tiling = new object[]
                    {
                        "COMFY_DYNAMICCOMBO_V3",
                        new { options = new object[] { new { key = "disabled" }, new { key = "enabled" } } }
                    }
                }
            }
        }
    });
});

app.MapPost("/upload/image", async (HttpRequest req, MockComfyState state) =>
{
    state.RecordUpload();
    var form = await req.ReadFormAsync();
    var file = form.Files.GetFile("image") ?? form.Files.FirstOrDefault();
    if (file is null)
        return Results.BadRequest(new { error = "Missing image file" });

    var subfolder = form["subfolder"].FirstOrDefault() ?? "";
    var type = form["type"].FirstOrDefault() ?? "input";

    await using var ms = new MemoryStream();
    await file.CopyToAsync(ms);
    var key = string.IsNullOrEmpty(subfolder) ? file.FileName : $"{subfolder}/{file.FileName}";
    state.UploadedInputs[key] = ms.ToArray();

    return Results.Ok(new { name = file.FileName, subfolder, type });
});

app.MapPost("/prompt", async (HttpRequest req, MockComfyState state) =>
{
    if (state.Faults.ForceHttp500OnPrompt || state.Faults.FailNextPromptsWith500 > 0)
    {
        if (state.Faults.FailNextPromptsWith500 > 0)
            state.Faults.FailNextPromptsWith500--;
        return Results.StatusCode(StatusCodes.Status500InternalServerError);
    }

    var body = await req.ReadFromJsonAsync<JsonObject>();
    if (body is null || body["prompt"] is not JsonObject workflow)
        return Results.BadRequest(new { error = new { message = "Missing prompt object" }, node_errors = new { } });

    if (workflow.ContainsKey("nodes") || workflow.ContainsKey("links"))
        return Results.BadRequest(new { error = new { message = "UI workflow format rejected; expected API format." }, node_errors = new { } });

    var combinedText = new StringBuilder();
    var nodeErrors = new JsonObject();

    foreach (var (nodeId, nodeVal) in workflow)
    {
        if (nodeVal is not JsonObject nodeObj ||
            nodeObj["class_type"] is null ||
            nodeObj["inputs"] is not JsonObject inputs)
        {
            nodeErrors[nodeId] = new JsonObject { ["errors"] = new JsonArray("Invalid API node structure") };
            continue;
        }

        foreach (var (_, inputVal) in inputs)
        {
            if (inputVal is JsonValue jv && jv.TryGetValue<string>(out var s))
                combinedText.AppendLine(s);
            else if (inputVal is JsonArray link && link.Count == 2 && link[0]?.GetValue<string>() is string targetId && !workflow.ContainsKey(targetId))
                nodeErrors[nodeId] = new JsonObject { ["errors"] = new JsonArray($"Missing linked node {targetId}") };
        }
    }

    var textAll = combinedText.ToString();
    if (textAll.Contains("[[mock:http500]]", StringComparison.OrdinalIgnoreCase))
        return Results.StatusCode(StatusCodes.Status500InternalServerError);

    if (state.Faults.ForceNodeError || textAll.Contains("[[mock:node_error]]", StringComparison.OrdinalIgnoreCase))
        nodeErrors["mock"] = new JsonObject { ["errors"] = new JsonArray("Injected mock node_error") };

    if (nodeErrors.Count > 0)
        return Results.BadRequest(new { error = new { message = "Prompt validation failed" }, node_errors = nodeErrors });

    var clientId = body["client_id"]?.GetValue<string>() ?? "default";
    var promptId = body["prompt_id"]?.GetValue<string>() ?? Guid.NewGuid().ToString("N");
    var extraData = body["extra_data"] as JsonObject;
    var number = state.NextPromptNumber();

    var job = new MockComfyState.QueuedJob(number, promptId, clientId, workflow, extraData, textAll);
    state.RecordPrompt();
    lock (state.Sync)
        state.SubmittedPromptIds.Add(promptId);

    state.PendingQueue.Enqueue(job);
    await state.Wakeup.Writer.WriteAsync(true);

    if (state.Faults.FailAfterAcceptCount > 0)
    {
        state.Faults.FailAfterAcceptCount--;
        return Results.StatusCode(StatusCodes.Status500InternalServerError);
    }

    return Results.Ok(new { prompt_id = promptId, number, node_errors = new { } });
});

app.MapGet("/history", (MockComfyState state) =>
{
    var obj = new JsonObject();
    foreach (var (pid, entry) in state.History)
        obj[pid] = entry.DeepClone();
    return Results.Content(obj.ToJsonString(), "application/json");
});

app.MapGet("/history/{promptId}", (string promptId, MockComfyState state) =>
{
    var obj = new JsonObject();
    if (state.History.TryGetValue(promptId, out var entry))
        obj[promptId] = entry.DeepClone();
    return Results.Content(obj.ToJsonString(), "application/json");
});

app.MapGet("/queue", (MockComfyState state) =>
{
    var running = new JsonArray();
    foreach (var r in state.RunningJobs.Values)
    {
        running.Add(new JsonArray
        {
            JsonValue.Create(r.Number),
            JsonValue.Create(r.PromptId),
            r.Workflow.DeepClone(),
            r.ExtraData?.DeepClone() ?? new JsonObject()
        });
    }

    var pending = new JsonArray();
    foreach (var p in state.PendingQueue)
    {
        if (state.CancelledPendingPrompts.ContainsKey(p.PromptId)) continue;
        pending.Add(new JsonArray
        {
            JsonValue.Create(p.Number),
            JsonValue.Create(p.PromptId),
            p.Workflow.DeepClone(),
            p.ExtraData?.DeepClone() ?? new JsonObject()
        });
    }

    return Results.Content(new JsonObject
    {
        ["queue_running"] = running,
        ["queue_pending"] = pending
    }.ToJsonString(), "application/json");
});

app.MapPost("/queue", async (HttpRequest req, MockComfyState state) =>
{
    var body = await req.ReadFromJsonAsync<JsonObject>();
    if (body?["delete"] is JsonArray arr)
    {
        foreach (var item in arr)
        {
            var pid = item?.GetValue<string>();
            if (!string.IsNullOrEmpty(pid))
                state.CancelledPendingPrompts[pid] = true;
        }
    }
    return Results.Ok();
});

app.MapPost("/interrupt", async (HttpRequest req, MockComfyState state) =>
{
    state.RecordInterrupt();
    JsonObject? body = null;
    try { body = await req.ReadFromJsonAsync<JsonObject>(); } catch { /* empty body allowed */ }
    var targetPromptId = body?["prompt_id"]?.GetValue<string>();
    if (!string.IsNullOrEmpty(targetPromptId))
    {
        state.InterruptedPrompts[targetPromptId] = true;
    }
    else
    {
        foreach (var pid in state.RunningJobs.Keys)
            state.InterruptedPrompts[pid] = true;
    }
    return Results.Ok();
});

app.MapPost("/free", (MockComfyState state) =>
{
    state.RecordFree();
    return Results.Ok();
});

app.MapGet("/view", (string filename, string? subfolder, string? type, MockComfyState state, IOptionsMonitor<MockComfyOptions> opts, IWebHostEnvironment env) =>
{
    if (string.Equals(type, "input", StringComparison.OrdinalIgnoreCase))
    {
        var key = string.IsNullOrEmpty(subfolder) ? filename : $"{subfolder}/{filename}";
        if (state.UploadedInputs.TryGetValue(key, out var bytes))
            return Results.Bytes(bytes, "application/octet-stream", enableRangeProcessing: true);
        return Results.NotFound();
    }

    var ext = Path.GetExtension(filename).ToLowerInvariant();
    if (ext is ".png" or ".jpg" or ".jpeg" or ".webp")
    {
        var imgPath = Path.IsPathRooted(opts.CurrentValue.SampleImagePath)
            ? opts.CurrentValue.SampleImagePath
            : Path.Combine(env.ContentRootPath, opts.CurrentValue.SampleImagePath);
        if (!File.Exists(imgPath))
            imgPath = Path.Combine(AppContext.BaseDirectory, opts.CurrentValue.SampleImagePath);
        if (!File.Exists(imgPath))
            return Results.NotFound(new { error = $"Sample image not found at {imgPath}" });
        return Results.File(imgPath, "image/png", enableRangeProcessing: true);
    }

    var samplePath = Path.IsPathRooted(opts.CurrentValue.SampleVideoPath)
        ? opts.CurrentValue.SampleVideoPath
        : Path.Combine(env.ContentRootPath, opts.CurrentValue.SampleVideoPath);
    if (!File.Exists(samplePath))
    {
        samplePath = Path.Combine(AppContext.BaseDirectory, opts.CurrentValue.SampleVideoPath);
    }
    if (!File.Exists(samplePath))
        return Results.NotFound(new { error = $"Sample video not found at {samplePath}" });

    return Results.File(samplePath, "video/mp4", enableRangeProcessing: true);
});

app.Map("/ws", async (HttpContext ctx, MockComfyState state) =>
{
    if (!ctx.WebSockets.IsWebSocketRequest)
        return Results.BadRequest("Expected WebSocket");

    var clientId = ctx.Request.Query["clientId"].FirstOrDefault() ?? "default";
    using var ws = await ctx.WebSockets.AcceptWebSocketAsync();
    var channel = Channel.CreateUnbounded<string>();
    var dict = state.SocketsByClient.GetOrAdd(clientId, _ => new ConcurrentDictionary<WebSocket, Channel<string>>());
    dict[ws] = channel;

    try
    {
        // Initial status message like real ComfyUI
        await state.BroadcastToClientAsync(clientId, new
        {
            type = "status",
            data = new { status = new { exec_info = new { queue_remaining = state.PendingQueue.Count } } }
        });

        var recvBuffer = new byte[1024];
        var receiveTask = Task.Run(async () =>
        {
            while (ws.State == WebSocketState.Open && !ctx.RequestAborted.IsCancellationRequested)
            {
                var r = await ws.ReceiveAsync(recvBuffer, ctx.RequestAborted);
                if (r.MessageType == WebSocketMessageType.Close) break;
            }
        }, ctx.RequestAborted);

        await foreach (var msg in channel.Reader.ReadAllAsync(ctx.RequestAborted))
        {
            if (ws.State != WebSocketState.Open) break;
            var bytes = Encoding.UTF8.GetBytes(msg);
            await ws.SendAsync(bytes, WebSocketMessageType.Text, true, ctx.RequestAborted);
        }

        await receiveTask;
    }
    catch (OperationCanceledException) { }
    catch (WebSocketException) { }
    finally
    {
        dict.TryRemove(ws, out _);
        channel.Writer.TryComplete();
    }
    return Results.Empty;
});

// Admin endpoints for deterministic testing
app.MapGet("/__mock/state", (MockComfyState state) =>
{
    lock (state.Sync)
    {
        return Results.Ok(new
        {
            prompts = state.PromptsReceived,
            frees = state.FreesCalled,
            uploads = state.UploadsCalled,
            interrupts = state.InterruptsCalled,
            activeCount = state.ActiveCount,
            maxConcurrencyObserved = state.MaxConcurrencyObserved,
            submittedPromptIds = state.SubmittedPromptIds.ToArray(),
            isOffline = state.IsOffline
        });
    }
});

app.MapPost("/__mock/reset", (MockComfyState state) =>
{
    state.Reset();
    return Results.Ok();
});

app.MapPost("/__mock/offline", (int? seconds, MockComfyState state) =>
{
    var sec = seconds ?? 10;
    state.Faults.OfflineUntilUtc = sec <= 0 ? null : DateTimeOffset.UtcNow.AddSeconds(sec);
    return Results.Ok(new { offlineUntilUtc = state.Faults.OfflineUntilUtc });
});

app.MapPost("/__mock/faults", async (HttpRequest req, MockComfyState state) =>
{
    var body = await req.ReadFromJsonAsync<JsonObject>();
    if (body is null) return Results.BadRequest();
    if (body["forceHttp500OnPrompt"]?.GetValue<bool>() is bool f500) state.Faults.ForceHttp500OnPrompt = f500;
    if (body["failNextPromptsWith500"]?.GetValue<int>() is int n500) state.Faults.FailNextPromptsWith500 = n500;
    if (body["failAfterAcceptCount"]?.GetValue<int>() is int faa) state.Faults.FailAfterAcceptCount = faa;
    if (body["forceOom"]?.GetValue<bool>() is bool oom) state.Faults.ForceOom = oom;
    if (body["forceNodeError"]?.GetValue<bool>() is bool ne) state.Faults.ForceNodeError = ne;
    if (body.ContainsKey("wsDropAtStep")) state.Faults.WsDropAtStep = body["wsDropAtStep"]?.GetValue<int?>();
    if (body["forceHang"]?.GetValue<bool>() is bool hang) state.Faults.ForceHang = hang;
    return Results.Ok();
});

app.Run();
