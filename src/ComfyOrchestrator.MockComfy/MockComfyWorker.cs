using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;

namespace ComfyOrchestrator.MockComfy;

public sealed class MockComfyWorker(
    MockComfyState state,
    IOptionsMonitor<MockComfyOptions> optionsMonitor,
    ILogger<MockComfyWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            if (!state.PendingQueue.TryDequeue(out var job))
            {
                try
                {
                    await state.Wakeup.Reader.WaitToReadAsync(stoppingToken);
                    while (state.Wakeup.Reader.TryRead(out _)) { }
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                continue;
            }

            if (state.CancelledPendingPrompts.TryRemove(job.PromptId, out _))
                continue;

            await ProcessJobAsync(job, stoppingToken);
        }
    }

    private async Task ProcessJobAsync(MockComfyState.QueuedJob job, CancellationToken ct)
    {
        state.EnterActive();
        state.RunningJobs[job.PromptId] = job;
        try
        {
            var opts = optionsMonitor.CurrentValue;
            var scale = Math.Max(0.01, opts.TimeScale);
            var stepDelay = TimeSpan.FromMilliseconds(Math.Max(1, opts.StepDelayMs / scale));
            var totalSteps = Math.Max(1, opts.TotalSteps);

            var promptText = job.CombinedPromptText;
            var isSlow = promptText.Contains("[[mock:slow]]", StringComparison.OrdinalIgnoreCase);
            if (isSlow)
                stepDelay = TimeSpan.FromMilliseconds(Math.Max(10, stepDelay.TotalMilliseconds * 5));

            var isHang = state.Faults.ForceHang || promptText.Contains("[[mock:hang]]", StringComparison.OrdinalIgnoreCase);
            var isOom = state.Faults.ForceOom || promptText.Contains("[[mock:oom]]", StringComparison.OrdinalIgnoreCase);
            var wsDropStep = state.Faults.WsDropAtStep ?? ParseWsDropStep(promptText);

            var samplerNodeId = FindNodeByClass(job.Workflow, "MockSampler") ?? "3";
            var imageSaveNodeId = FindNodeByClass(job.Workflow, "MockSaveImage");
            var isImageOutput = imageSaveNodeId is not null || promptText.Contains("[[mock:image]]", StringComparison.OrdinalIgnoreCase);
            var saveNodeId = imageSaveNodeId ?? FindNodeByClass(job.Workflow, "MockSaveVideo") ?? "5";

            await state.BroadcastToClientAsync(job.ClientId, new
            {
                type = "status",
                data = new { status = new { exec_info = new { queue_remaining = state.PendingQueue.Count + 1 } } }
            });
            await state.BroadcastToClientAsync(job.ClientId, new
            {
                type = "execution_start",
                data = new { prompt_id = job.PromptId }
            });
            await state.BroadcastToClientAsync(job.ClientId, new
            {
                type = "executing",
                data = new { prompt_id = job.PromptId, node = samplerNodeId }
            });

            if (isHang)
            {
                await Task.Delay(TimeSpan.FromMinutes(10), ct);
            }

            for (var step = 1; step <= totalSteps; step++)
            {
                if (state.InterruptedPrompts.TryRemove(job.PromptId, out _))
                {
                    await state.BroadcastToClientAsync(job.ClientId, new
                    {
                        type = "execution_interrupted",
                        data = new { prompt_id = job.PromptId, node_id = samplerNodeId }
                    });
                    state.History[job.PromptId] = BuildErrorHistory(job.PromptId, "execution_interrupted", "Interrupted", "User interrupted");
                    return;
                }

                if (wsDropStep == step)
                {
                    logger.LogInformation("MockComfy injecting ws_drop at step {Step} for {PromptId}", step, job.PromptId);
                    await state.DropClientSocketsAsync(job.ClientId);
                }

                if (isOom && step >= Math.Max(1, totalSteps / 2))
                {
                    var errPayload = new
                    {
                        type = "execution_error",
                        data = new
                        {
                            prompt_id = job.PromptId,
                            node_id = samplerNodeId,
                            node_type = "MockSampler",
                            exception_type = "torch.cuda.OutOfMemoryError",
                            exception_message = "CUDA out of memory. Tried to allocate 2.00 GiB.",
                            traceback = new[] { "File \"mock_sampler.py\", line 42, in sample", "torch.cuda.OutOfMemoryError" }
                        }
                    };
                    await state.BroadcastToClientAsync(job.ClientId, errPayload);
                    state.History[job.PromptId] = BuildErrorHistory(
                        job.PromptId,
                        "execution_error",
                        "torch.cuda.OutOfMemoryError",
                        "CUDA out of memory. Tried to allocate 2.00 GiB.",
                        samplerNodeId,
                        "MockSampler");
                    return;
                }

                await Task.Delay(stepDelay, ct);

                await state.BroadcastToClientAsync(job.ClientId, new
                {
                    type = "progress",
                    data = new { prompt_id = job.PromptId, node = samplerNodeId, value = step, max = totalSteps }
                });
            }

            var outputFileName = isImageOutput
                ? $"mock_{job.PromptId[..Math.Min(8, job.PromptId.Length)]}.png"
                : $"mock_{job.PromptId[..Math.Min(8, job.PromptId.Length)]}.mp4";
            var outputNodeJson = isImageOutput
                ? new JsonObject
                {
                    ["images"] = new JsonArray
                    {
                        new JsonObject
                        {
                            ["filename"] = outputFileName,
                            ["subfolder"] = "",
                            ["type"] = "output"
                        }
                    }
                }
                : new JsonObject
                {
                    ["videos"] = new JsonArray
                    {
                        new JsonObject
                        {
                            ["filename"] = outputFileName,
                            ["subfolder"] = "",
                            ["type"] = "output"
                        }
                    }
                };

            state.History[job.PromptId] = new JsonObject
            {
                ["status"] = new JsonObject
                {
                    ["status_str"] = "success",
                    ["completed"] = true,
                    ["messages"] = new JsonArray()
                },
                ["outputs"] = new JsonObject
                {
                    [saveNodeId] = outputNodeJson.DeepClone()
                }
            };

            await state.BroadcastToClientAsync(job.ClientId, new
            {
                type = "executed",
                data = new { prompt_id = job.PromptId, node = saveNodeId, output = outputNodeJson }
            });
            await state.BroadcastToClientAsync(job.ClientId, new
            {
                type = "executing",
                data = new { prompt_id = job.PromptId, node = (string?)null }
            });
            await state.BroadcastToClientAsync(job.ClientId, new
            {
                type = "execution_success",
                data = new { prompt_id = job.PromptId }
            });
            await state.BroadcastToClientAsync(job.ClientId, new
            {
                type = "status",
                data = new { status = new { exec_info = new { queue_remaining = state.PendingQueue.Count } } }
            });
        }
        finally
        {
            state.RunningJobs.TryRemove(job.PromptId, out _);
            state.ExitActive();
        }
    }

    private static string? FindNodeByClass(JsonObject workflow, string classType)
    {
        foreach (var (nodeId, nodeVal) in workflow)
        {
            if (nodeVal is JsonObject obj &&
                string.Equals(obj["class_type"]?.GetValue<string>(), classType, StringComparison.Ordinal))
            {
                return nodeId;
            }
        }
        return null;
    }

    private static int? ParseWsDropStep(string text)
    {
        const string marker = "[[mock:ws_drop@";
        var idx = text.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
        if (idx < 0) return null;
        var start = idx + marker.Length;
        var end = text.IndexOf("]]", start, StringComparison.Ordinal);
        if (end < 0) return null;
        return int.TryParse(text[start..end], out var step) ? step : null;
    }

    private static JsonObject BuildErrorHistory(
        string promptId,
        string msgType,
        string excType,
        string excMsg,
        string? nodeId = null,
        string? nodeType = null)
    {
        return new JsonObject
        {
            ["status"] = new JsonObject
            {
                ["status_str"] = "error",
                ["completed"] = false,
                ["messages"] = new JsonArray
                {
                    new JsonArray
                    {
                        JsonValue.Create(msgType),
                        new JsonObject
                        {
                            ["prompt_id"] = promptId,
                            ["node_id"] = nodeId,
                            ["node_type"] = nodeType,
                            ["exception_type"] = excType,
                            ["exception_message"] = excMsg
                        }
                    }
                }
            },
            ["outputs"] = new JsonObject()
        };
    }
}
