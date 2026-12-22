using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace ComfyOrchestrator.IntegrationTests;

[Trait("Category", "Integration")]
public sealed class PipelineIntegrationTests : IAsyncLifetime
{
    private MockComfyServerHandle _mock = null!;
    private string _tempRoot = null!;
    private WebApplicationFactory<ComfyOrchestrator.Api.ApiEntryPoint> _factory = null!;
    private HttpClient _http = null!;

    public async ValueTask InitializeAsync()
    {
        _mock = await MockComfyServerHandle.StartAsync();
        _tempRoot = Path.Combine(Path.GetTempPath(), $"comfy_orch_pipe_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempRoot);

        _factory = new WebApplicationFactory<ComfyOrchestrator.Api.ApiEntryPoint>()
            .WithWebHostBuilder(b =>
            {
                b.UseEnvironment("Testing");
                b.UseSetting("Storage:MediaRoot", _tempRoot);
                b.UseSetting("ComfyUi:BaseUrl", _mock.BaseUrl);
                b.UseSetting("ComfyUi:HeartbeatSeconds", "1");
                b.UseSetting("ComfyUi:WsBackoffMinMs", "100");
                b.UseSetting("Queue:IdleWakeMs", "80");
                b.UseSetting("Queue:PollIntervalMs", "80");
                b.UseSetting("Queue:SubmitRetryDelayMs", "50");
                b.UseSetting("Queue:JobTimeoutSeconds", "60");
                b.UseSetting("Queue:AutoPauseAfterConsecutiveFailures", "5");
                b.UseSetting("Media:FfmpegPath", OperatingSystem.IsWindows() ? "tools/ffmpeg/ffmpeg.exe" : "ffmpeg");
                b.UseSetting("Media:FfprobePath", OperatingSystem.IsWindows() ? "tools/ffmpeg/ffprobe.exe" : "ffprobe");
            });

        _http = _factory.CreateClient();
        await WaitForServerConnectedAsync();
    }

    public async ValueTask DisposeAsync()
    {
        _http.Dispose();
        await _factory.DisposeAsync();
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_tempRoot))
            Directory.Delete(_tempRoot, recursive: true);
        await _mock.DisposeAsync();
    }

    private async Task WaitForServerConnectedAsync()
    {
        for (var i = 0; i < 60; i++)
        {
            var status = await _http.GetFromJsonAsync<JsonObject>("/api/server/status");
            if (status?["state"]?.GetValue<string>() == "Connected") return;
            await Task.Delay(100);
        }
        throw new TimeoutException("API did not connect to MockComfy.");
    }

    private static string LoadFixturePath(string relativeFromFixtures)
    {
        var p1 = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "fixtures", relativeFromFixtures));
        if (File.Exists(p1)) return p1;
        return Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "tests", "fixtures", relativeFromFixtures));
    }

    private async Task<Guid> ImportTemplateAsync(string wfName, string descName)
    {
        var resp = await _http.PostAsJsonAsync("/api/templates/import", new
        {
            workflowJson = File.ReadAllText(LoadFixturePath(Path.Combine("workflows", wfName))),
            descriptorJson = File.ReadAllText(LoadFixturePath(Path.Combine("workflows", descName))),
            activate = true
        });
        resp.EnsureSuccessStatusCode();
        var body = await resp.Content.ReadFromJsonAsync<JsonObject>();
        return Guid.Parse(body!["id"]!.GetValue<string>());
    }

    private async Task<Guid> UploadSampleVideoAsync()
    {
        var path = LoadFixturePath("sample.mp4");
        using var form = new MultipartFormDataContent();
        var content = new ByteArrayContent(await File.ReadAllBytesAsync(path));
        content.Headers.ContentType = new MediaTypeHeaderValue("video/mp4");
        form.Add(content, "file", "sample.mp4");
        var resp = await _http.PostAsync("/api/assets", form);
        resp.EnsureSuccessStatusCode();
        var body = await resp.Content.ReadFromJsonAsync<JsonObject>();
        return Guid.Parse(body!["id"]!.GetValue<string>());
    }

    private async Task<JsonObject> WaitForRunTerminalAsync(Guid runId, int timeoutSeconds = 30)
    {
        var deadline = DateTimeOffset.UtcNow.AddSeconds(timeoutSeconds);
        while (DateTimeOffset.UtcNow < deadline)
        {
            var run = await _http.GetFromJsonAsync<JsonObject>($"/api/pipeline-runs/{runId}");
            var status = run?["status"]?.GetValue<string>();
            if (status is "Completed" or "Failed" or "Cancelled" or "Paused")
                return run!;
            await Task.Delay(150);
        }
        throw new TimeoutException($"Pipeline run {runId} did not finish within {timeoutSeconds}s.");
    }

    [Fact]
    public async Task Crud_Starters_Export_Import_And_SchemaVersion_Validation()
    {
        var ct = TestContext.Current.CancellationToken;

        // Starters filtered by scope
        var allStarters = await _http.GetFromJsonAsync<JsonArray>("/api/pipelines/starters", ct);
        allStarters!.Count.ShouldBe(3);
        var filmStarters = await _http.GetFromJsonAsync<JsonArray>("/api/pipelines/starters?scope=Film", ct);
        filmStarters!.Count.ShouldBe(1);
        filmStarters[0]!["scope"]!.GetValue<string>().ShouldBe("Film");

        // Unsupported schemaVersion rejected cleanly with 400
        var badResp = await _http.PostAsJsonAsync("/api/pipelines", new
        {
            name = "Bad Schema",
            scope = "Generic",
            graph = new { schemaVersion = 99, nodes = Array.Empty<object>(), edges = Array.Empty<object>() }
        }, ct);
        badResp.StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        // Create
        var createResp = await _http.PostAsJsonAsync("/api/pipelines", new
        {
            name = "Alpha Graph",
            description = "Round-trip test",
            scope = "Generic",
            graph = new
            {
                schemaVersion = 1,
                nodes = new object[]
                {
                    new { id = "p1", type = "source.prompt", label = "Prompt", position = new { x = 0, y = 0 }, @params = new { text = "hello" } }
                },
                edges = Array.Empty<object>()
            }
        }, ct);
        createResp.StatusCode.ShouldBe(HttpStatusCode.Created);
        var created = await createResp.Content.ReadFromJsonAsync<JsonObject>(ct);
        var id = Guid.Parse(created!["id"]!.GetValue<string>());

        // Update
        var updateResp = await _http.PutAsJsonAsync($"/api/pipelines/{id}", new
        {
            name = "Alpha Graph v2",
            description = "Updated"
        }, ct);
        updateResp.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await updateResp.Content.ReadFromJsonAsync<JsonObject>(ct))!["name"]!.GetValue<string>().ShouldBe("Alpha Graph v2");

        // Export & re-import
        var exportJson = await _http.GetFromJsonAsync<JsonObject>($"/api/pipelines/{id}/export.json", ct);
        exportJson!["format"]!.GetValue<string>().ShouldBe("comfy-orchestrator-pipeline");
        var importResp = await _http.PostAsJsonAsync("/api/pipelines/import", new
        {
            name = "Imported Copy",
            scope = exportJson["scope"]!.GetValue<string>(),
            graph = exportJson["graph"]
        }, ct);
        importResp.StatusCode.ShouldBe(HttpStatusCode.Created);

        // Delete
        var delResp = await _http.DeleteAsync($"/api/pipelines/{id}", ct);
        delResp.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await _http.GetAsync($"/api/pipelines/{id}", ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task T2i_To_I2v_To_Save_Runs_Sequentially_Caches_Second_Run_And_Supports_FromNode_And_ToNode()
    {
        var ct = TestContext.Current.CancellationToken;
        await _mock.ResetAsync();

        var t2iId = await ImportTemplateAsync("mock_t2i_image.api.json", "mock_t2i_image.descriptor.json");
        var i2vId = await ImportTemplateAsync("mock_i2v.api.json", "mock_i2v.descriptor.json");

        var createResp = await _http.PostAsJsonAsync("/api/pipelines", new
        {
            name = "T2I -> I2V -> Save",
            scope = "Generic",
            graph = new
            {
                schemaVersion = 1,
                nodes = new object[]
                {
                    new
                    {
                        id = "n_t2i",
                        type = "template.run",
                        label = "Concept Still",
                        position = new { x = 0, y = 0 },
                        templateId = t2iId,
                        @params = new { prompt = "moody architectural lobby", seed = 101, steps = 4 }
                    },
                    new
                    {
                        id = "n_i2v",
                        type = "template.run",
                        label = "Animate Shot",
                        position = new { x = 300, y = 0 },
                        templateId = i2vId,
                        @params = new { prompt = "slow dolly forward", seed = 202, steps = 4, duration = 2.0 }
                    },
                    new
                    {
                        id = "n_save",
                        type = "sink.save_asset",
                        label = "Save Final",
                        position = new { x = 600, y = 0 }
                    }
                },
                edges = new object[]
                {
                    new { id = "e1", sourceNodeId = "n_t2i", sourcePort = "image", targetNodeId = "n_i2v", targetPort = "start_image" },
                    new { id = "e2", sourceNodeId = "n_i2v", sourcePort = "video", targetNodeId = "n_save", targetPort = "media" }
                }
            }
        }, ct);
        createResp.StatusCode.ShouldBe(HttpStatusCode.Created);
        var graphId = Guid.Parse((await createResp.Content.ReadFromJsonAsync<JsonObject>(ct))!["id"]!.GetValue<string>());

        // Run #1: Full execution (2 GPU jobs sequentially)
        var run1Resp = await _http.PostAsJsonAsync($"/api/pipelines/{graphId}/run", new { mode = "Full" }, ct);
        run1Resp.StatusCode.ShouldBe(HttpStatusCode.Created);
        var run1Id = Guid.Parse((await run1Resp.Content.ReadFromJsonAsync<JsonObject>(ct))!["id"]!.GetValue<string>());
        var run1 = await WaitForRunTerminalAsync(run1Id);
        run1["status"]!.GetValue<string>().ShouldBe("Completed", run1["errorSummary"]?.GetValue<string>());

        var r1Nodes = run1["nodeRuns"]!.AsArray().ToDictionary(n => n!["nodeId"]!.GetValue<string>(), n => n!.AsObject());
        r1Nodes["n_t2i"]["status"]!.GetValue<string>().ShouldBe("Succeeded");
        r1Nodes["n_i2v"]["status"]!.GetValue<string>().ShouldBe("Succeeded");
        r1Nodes["n_save"]["status"]!.GetValue<string>().ShouldBe("Succeeded");
        r1Nodes["n_save"]["outputAssetId"]!.GetValue<string>().ShouldNotBeNullOrWhiteSpace();

        // Intermediate clip should be Archived with tag pipeline-intermediate
        var interClipId = r1Nodes["n_t2i"]["outputClipId"]!.GetValue<string>();
        var interClip = await _http.GetFromJsonAsync<JsonObject>($"/api/clips/{interClipId}", ct);
        interClip!["clip"]!["status"]!.GetValue<string>().ShouldBe("Archived");
        interClip["clip"]!["tags"]!.AsArray().Select(t => t!.GetValue<string>()).ShouldContain("pipeline-intermediate");

        // Final clip should stay Inbox
        var finalClipId = r1Nodes["n_i2v"]["outputClipId"]!.GetValue<string>();
        var finalClip = await _http.GetFromJsonAsync<JsonObject>($"/api/clips/{finalClipId}", ct);
        finalClip!["clip"]!["status"]!.GetValue<string>().ShouldBe("Inbox");

        // Upstream intermediate clip should have been auto-promoted to an Asset with provenance & pipeline-auto tag
        var assetsResp = await _http.GetFromJsonAsync<JsonObject>("/api/assets", ct);
        var autoAsset = assetsResp!["items"]!.AsArray()
            .Select(x => x!.AsObject())
            .FirstOrDefault(a => string.Equals(a["derivedFromClipId"]?.GetValue<string>(), interClipId, StringComparison.OrdinalIgnoreCase));
        autoAsset.ShouldNotBeNull();
        autoAsset["origin"]!.GetValue<string>().ShouldBe("Generated");
        autoAsset["tags"]!.AsArray().Select(t => t!.GetValue<string>()).ShouldContain("pipeline-auto");

        var stateAfterRun1 = await _mock.GetStateAsync();
        var promptsAfterRun1 = stateAfterRun1["prompts"]!.GetValue<int>();
        promptsAfterRun1.ShouldBe(2);
        stateAfterRun1["maxConcurrencyObserved"]!.GetValue<int>().ShouldBe(1);

        // Run #2: Identical Full run MUST hit cache (0 new GPU jobs submitted!)
        var run2Resp = await _http.PostAsJsonAsync($"/api/pipelines/{graphId}/run", new { mode = "Full" }, ct);
        run2Resp.StatusCode.ShouldBe(HttpStatusCode.Created);
        var run2Id = Guid.Parse((await run2Resp.Content.ReadFromJsonAsync<JsonObject>(ct))!["id"]!.GetValue<string>());
        var run2 = await WaitForRunTerminalAsync(run2Id);
        run2["status"]!.GetValue<string>().ShouldBe("Completed");

        var r2Nodes = run2["nodeRuns"]!.AsArray().ToDictionary(n => n!["nodeId"]!.GetValue<string>(), n => n!.AsObject());
        r2Nodes["n_t2i"]["status"]!.GetValue<string>().ShouldBe("Cached");
        r2Nodes["n_i2v"]["status"]!.GetValue<string>().ShouldBe("Cached");
        r2Nodes["n_save"]["status"]!.GetValue<string>().ShouldBe("Succeeded");

        var promptsAfterRun2 = (await _mock.GetStateAsync())["prompts"]!.GetValue<int>();
        promptsAfterRun2.ShouldBe(promptsAfterRun1); // 0 new GPU submissions

        // Run #3: ToNode stops at n_t2i and marks downstream Skipped
        var run3Resp = await _http.PostAsJsonAsync($"/api/pipelines/{graphId}/run", new { mode = "ToNode", targetNodeId = "n_t2i" }, ct);
        var run3Id = Guid.Parse((await run3Resp.Content.ReadFromJsonAsync<JsonObject>(ct))!["id"]!.GetValue<string>());
        var run3 = await WaitForRunTerminalAsync(run3Id);
        run3["status"]!.GetValue<string>().ShouldBe("Completed");
        var r3Nodes = run3["nodeRuns"]!.AsArray().ToDictionary(n => n!["nodeId"]!.GetValue<string>(), n => n!.AsObject());
        r3Nodes["n_t2i"]["status"]!.GetValue<string>().ShouldBe("Cached");
        r3Nodes["n_i2v"]["status"]!.GetValue<string>().ShouldBe("Skipped");
        r3Nodes["n_save"]["status"]!.GetValue<string>().ShouldBe("Skipped");

        // Run #4: FromNode re-runs only n_i2v (+ downstream) while reusing n_t2i cache
        var run4Resp = await _http.PostAsJsonAsync($"/api/pipelines/{graphId}/run", new { mode = "FromNode", targetNodeId = "n_i2v" }, ct);
        var run4Id = Guid.Parse((await run4Resp.Content.ReadFromJsonAsync<JsonObject>(ct))!["id"]!.GetValue<string>());
        var run4 = await WaitForRunTerminalAsync(run4Id);
        run4["status"]!.GetValue<string>().ShouldBe("Completed");
        var r4Nodes = run4["nodeRuns"]!.AsArray().ToDictionary(n => n!["nodeId"]!.GetValue<string>(), n => n!.AsObject());
        r4Nodes["n_t2i"]["status"]!.GetValue<string>().ShouldBe("Cached");
        r4Nodes["n_i2v"]["status"]!.GetValue<string>().ShouldBe("Succeeded");
        (await _mock.GetStateAsync())["prompts"]!.GetValue<int>().ShouldBe(promptsAfterRun2 + 1);
    }

    [Fact]
    public async Task Video_FrameCapture_To_I2v_To_Save_And_Failure_Resume_Recovery()
    {
        var ct = TestContext.Current.CancellationToken;
        await _mock.ResetAsync();

        var videoAssetId = await UploadSampleVideoAsync();
        var i2vId = await ImportTemplateAsync("mock_i2v.api.json", "mock_i2v.descriptor.json");

        var createResp = await _http.PostAsJsonAsync("/api/pipelines", new
        {
            name = "Video -> Frame -> I2V -> Save",
            scope = "Generic",
            graph = new
            {
                schemaVersion = 1,
                nodes = new object[]
                {
                    new
                    {
                        id = "src_vid",
                        type = "source.asset",
                        label = "Source Video",
                        position = new { x = 0, y = 0 },
                        @params = new { assetId = videoAssetId.ToString(), mediaType = "Video" }
                    },
                    new
                    {
                        id = "fc",
                        type = "media.frame_capture",
                        label = "Frame Grab",
                        position = new { x = 220, y = 0 },
                        @params = new { at_ms = 200 }
                    },
                    new
                    {
                        id = "i2v",
                        type = "template.run",
                        label = "Restyle I2V",
                        position = new { x = 440, y = 0 },
                        templateId = i2vId,
                        @params = new { prompt = "warm sunlight", seed = 777, steps = 4, duration = 2.0 }
                    },
                    new
                    {
                        id = "save",
                        type = "sink.save_asset",
                        label = "Save Revision",
                        position = new { x = 680, y = 0 }
                    }
                },
                edges = new object[]
                {
                    new { id = "e1", sourceNodeId = "src_vid", sourcePort = "media", targetNodeId = "fc", targetPort = "video" },
                    new { id = "e2", sourceNodeId = "fc", sourcePort = "image", targetNodeId = "i2v", targetPort = "start_image" },
                    new { id = "e3", sourceNodeId = "i2v", sourcePort = "video", targetNodeId = "save", targetPort = "media" }
                }
            }
        }, ct);
        createResp.StatusCode.ShouldBe(HttpStatusCode.Created);
        var graphId = Guid.Parse((await createResp.Content.ReadFromJsonAsync<JsonObject>(ct))!["id"]!.GetValue<string>());

        // Force MockComfy node error so i2v fails & save becomes Blocked
        using (var faultResp = await _mock.AdminHttp.PostAsJsonAsync("/__mock/faults", new { forceNodeError = true }, ct))
            faultResp.EnsureSuccessStatusCode();

        var runResp = await _http.PostAsJsonAsync($"/api/pipelines/{graphId}/run", new { mode = "Full" }, ct);
        runResp.StatusCode.ShouldBe(HttpStatusCode.Created);
        var runId = Guid.Parse((await runResp.Content.ReadFromJsonAsync<JsonObject>(ct))!["id"]!.GetValue<string>());
        var failedRun = await WaitForRunTerminalAsync(runId);
        failedRun["status"]!.GetValue<string>().ShouldBe("Failed");

        var fNodes = failedRun["nodeRuns"]!.AsArray().ToDictionary(n => n!["nodeId"]!.GetValue<string>(), n => n!.AsObject());
        fNodes["src_vid"]["status"]!.GetValue<string>().ShouldBe("Succeeded");
        fNodes["fc"]["status"]!.GetValue<string>().ShouldBe("Succeeded");
        fNodes["i2v"]["status"]!.GetValue<string>().ShouldBe("Failed");
        fNodes["save"]["status"]!.GetValue<string>().ShouldBe("Blocked");

        // Clear fault and resume from failed node i2v (upstream src_vid & fc stay Succeeded!)
        using (var clearResp = await _mock.AdminHttp.PostAsJsonAsync("/__mock/faults", new { forceNodeError = false }, ct))
            clearResp.EnsureSuccessStatusCode();

        var resumeResp = await _http.PostAsJsonAsync($"/api/pipeline-runs/{runId}/resume-from/i2v", new
        {
            retryFailedQueueJobs = true,
            bypassCacheFromNode = true
        }, ct);
        resumeResp.StatusCode.ShouldBe(HttpStatusCode.OK);

        var recovered = await WaitForRunTerminalAsync(runId);
        recovered["status"]!.GetValue<string>().ShouldBe("Completed", recovered["errorSummary"]?.GetValue<string>());

        var recNodes = recovered["nodeRuns"]!.AsArray().ToDictionary(n => n!["nodeId"]!.GetValue<string>(), n => n!.AsObject());
        recNodes["src_vid"]["status"]!.GetValue<string>().ShouldBe("Succeeded");
        recNodes["fc"]["status"]!.GetValue<string>().ShouldBe("Succeeded");
        recNodes["i2v"]["status"]!.GetValue<string>().ShouldBe("Succeeded");
        recNodes["save"]["status"]!.GetValue<string>().ShouldBe("Succeeded");
        recNodes["save"]["outputAssetId"]!.GetValue<string>().ShouldNotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task Film_Pipeline_Writes_SceneTake_And_Appends_SequenceClip_And_Rejects_Reel_Nodes()
    {
        var ct = TestContext.Current.CancellationToken;
        await _mock.ResetAsync();

        var i2vId = await ImportTemplateAsync("mock_i2v.api.json", "mock_i2v.descriptor.json");

        // Upload a reference image for lookbook
        var pngBytes = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=");
        using var form = new MultipartFormDataContent();
        var imgContent = new ByteArrayContent(pngBytes);
        imgContent.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        form.Add(imgContent, "file", "lookbook_ref.png");
        var imgResp = await _http.PostAsync("/api/assets", form, ct);
        imgResp.EnsureSuccessStatusCode();
        var refAssetId = Guid.Parse((await imgResp.Content.ReadFromJsonAsync<JsonObject>(ct))!["id"]!.GetValue<string>());

        // Create Scene Board + Lookbook + Sequence
        var sbResp = await _http.PostAsJsonAsync("/api/scene-boards", new
        {
            title = "Neon Alley",
            sceneNumber = "SC04",
            synopsis = "Rain-slick alley at midnight",
            defaultOutputProfile = "16:9",
            targetFps = 24.0
        }, ct);
        sbResp.EnsureSuccessStatusCode();
        var sbId = Guid.Parse((await sbResp.Content.ReadFromJsonAsync<JsonObject>(ct))!["id"]!.GetValue<string>());

        var lbResp = await _http.PostAsJsonAsync($"/api/scene-boards/{sbId}/lookbooks", new
        {
            kind = "Character",
            name = "Detective Aria",
            promptAnchorText = "woman in dark trench coat, neon reflections",
            primaryReferenceAssetId = refAssetId
        }, ct);
        lbResp.EnsureSuccessStatusCode();
        var lbId = Guid.Parse((await lbResp.Content.ReadFromJsonAsync<JsonObject>(ct))!["id"]!.GetValue<string>());

        var seqResp = await _http.PostAsJsonAsync("/api/film-sequences", new
        {
            sceneBoardId = sbId,
            title = "SC04 Rough Cut",
            outputProfile = "16:9",
            targetFps = 24.0
        }, ct);
        seqResp.EnsureSuccessStatusCode();
        var seqId = Guid.Parse((await seqResp.Content.ReadFromJsonAsync<JsonObject>(ct))!["id"]!.GetValue<string>());

        // Cross-scope rejection: Reel node inside Film pipeline must fail validation with 400
        var badGraphResp = await _http.PostAsJsonAsync("/api/pipelines", new
        {
            name = "Bad Film Graph",
            scope = "Film",
            sceneBoardId = sbId,
            graph = new
            {
                schemaVersion = 1,
                nodes = new object[]
                {
                    new { id = "mk", type = "context.material_kit", label = "Illegal Kit", position = new { x = 0, y = 0 } }
                },
                edges = Array.Empty<object>()
            }
        }, ct);
        badGraphResp.EnsureSuccessStatusCode();
        var badGraphId = Guid.Parse((await badGraphResp.Content.ReadFromJsonAsync<JsonObject>(ct))!["id"]!.GetValue<string>());
        var badRunResp = await _http.PostAsJsonAsync($"/api/pipelines/{badGraphId}/run", new { mode = "Full" }, ct);
        badRunResp.StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        // Valid Film pipeline: Lookbook + SceneBoard -> I2V -> SceneTake + SequenceClip
        var createResp = await _http.PostAsJsonAsync("/api/pipelines", new
        {
            name = "SC04 Pipeline",
            scope = "Film",
            sceneBoardId = sbId,
            filmSequenceId = seqId,
            graph = new
            {
                schemaVersion = 1,
                nodes = new object[]
                {
                    new { id = "lb", type = "context.lookbook", label = "Lookbook", position = new { x = 0, y = 0 }, @params = new { lookbookSubjectId = lbId.ToString() } },
                    new { id = "sb", type = "context.scene_board", label = "Scene", position = new { x = 0, y = 160 }, @params = new { sceneBoardId = sbId.ToString(), shotCode = "SH020" } },
                    new { id = "i2v", type = "template.run", label = "I2V Shot", position = new { x = 300, y = 80 }, templateId = i2vId, @params = new { seed = 42, steps = 4, duration = 2.0 } },
                    new { id = "take", type = "sink.scene_take", label = "Scene Take", position = new { x = 600, y = 40 }, @params = new { sceneBoardId = sbId.ToString(), shotCode = "SH020", lookbookSubjectId = lbId.ToString() } },
                    new { id = "seq_clip", type = "sink.sequence_clip", label = "Seq Clip", position = new { x = 600, y = 200 }, @params = new { filmSequenceId = seqId.ToString() } }
                },
                edges = new object[]
                {
                    new { id = "e1", sourceNodeId = "lb", sourcePort = "image", targetNodeId = "i2v", targetPort = "start_image" },
                    new { id = "e2", sourceNodeId = "sb", sourcePort = "text", targetNodeId = "i2v", targetPort = "prompt" },
                    new { id = "e3", sourceNodeId = "i2v", sourcePort = "video", targetNodeId = "take", targetPort = "media" },
                    new { id = "e4", sourceNodeId = "i2v", sourcePort = "video", targetNodeId = "seq_clip", targetPort = "media" }
                }
            }
        }, ct);
        createResp.StatusCode.ShouldBe(HttpStatusCode.Created);
        var graphId = Guid.Parse((await createResp.Content.ReadFromJsonAsync<JsonObject>(ct))!["id"]!.GetValue<string>());

        var runResp = await _http.PostAsJsonAsync($"/api/pipelines/{graphId}/run", new { mode = "Full" }, ct);
        runResp.StatusCode.ShouldBe(HttpStatusCode.Created);
        var runId = Guid.Parse((await runResp.Content.ReadFromJsonAsync<JsonObject>(ct))!["id"]!.GetValue<string>());
        var done = await WaitForRunTerminalAsync(runId);
        done["status"]!.GetValue<string>().ShouldBe("Completed", done["errorSummary"]?.GetValue<string>());

        // Verify Scene Take appeared on SceneBoard with ShotCode & LookbookSubjectId
        var boardDetail = await _http.GetFromJsonAsync<JsonObject>($"/api/scene-boards/{sbId}", ct);
        var clips = boardDetail!["clips"]!.AsArray().Select(c => c!.AsObject()).ToList();
        clips.Count.ShouldBeGreaterThan(0);
        var matched = clips.Any(c =>
            c["sceneBoardId"]?.GetValue<string>() == sbId.ToString() &&
            c["shotCode"]?.GetValue<string>() == "SH020" &&
            c["lookbookSubjectId"]?.GetValue<string>() == lbId.ToString());
        matched.ShouldBeTrue();

        // Verify shot appended to FilmSequence
        var seqDetail = await _http.GetFromJsonAsync<JsonObject>($"/api/film-sequences/{seqId}", ct);
        seqDetail!["shots"]!.AsArray().Count.ShouldBe(1);
    }

    [Fact]
    public async Task Reel_Pipeline_Assigns_ReelSlot_And_Rejects_Film_Nodes()
    {
        var ct = TestContext.Current.CancellationToken;
        await _mock.ResetAsync();

        var i2vId = await ImportTemplateAsync("mock_i2v.api.json", "mock_i2v.descriptor.json");

        // Create MaterialKit + showroom photo + ReelDraft
        var kitResp = await _http.PostAsJsonAsync("/api/material-kits", new
        {
            nameEn = "Calacatta Gold",
            nameFa = "کوارتز کالاکاتا",
            category = "StoneAndMarble",
            hookClaimFa = "زیبایی سنگ طبیعی بدون نیاز به نگهداری",
            defaultAspectRatio = "9:16"
        }, ct);
        kitResp.EnsureSuccessStatusCode();
        var kitId = Guid.Parse((await kitResp.Content.ReadFromJsonAsync<JsonObject>(ct))!["id"]!.GetValue<string>());

        var pngBytes = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=");
        using var form = new MultipartFormDataContent();
        var imgContent = new ByteArrayContent(pngBytes);
        imgContent.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        form.Add(imgContent, "file", "showroom.png");
        form.Add(new StringContent(kitId.ToString()), "materialKitId");
        var imgResp = await _http.PostAsync("/api/assets", form, ct);
        imgResp.EnsureSuccessStatusCode();

        // Create a dummy ReelDraft by auto-drafting or seeding via API — check if POST /api/reels exists or use AutoDraft after a clip
        // First generate one clip or test AutoDraft via a valid Reel pipeline saving into an existing reel
        // Wait: create a ReelDraft via DB scope directly so we have a clean empty ReelDraft!
        Guid reelId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ComfyOrchestrator.Infrastructure.Persistence.StudioDbContext>();
            var rd = new ComfyOrchestrator.Domain.Entities.ReelDraft
            {
                Id = Guid.CreateVersion7(),
                MaterialKitId = kitId,
                Title = "Calacatta Launch Reel",
                CreatedAt = DateTimeOffset.UtcNow,
                UpdatedAt = DateTimeOffset.UtcNow
            };
            db.ReelDrafts.Add(rd);
            await db.SaveChangesAsync(ct);
            reelId = rd.Id;
        }

        // Cross-scope rejection: Film node inside Reels pipeline must fail with 400
        var badGraphResp = await _http.PostAsJsonAsync("/api/pipelines", new
        {
            name = "Bad Reel Graph",
            scope = "Reels",
            materialKitId = kitId,
            graph = new
            {
                schemaVersion = 1,
                nodes = new object[]
                {
                    new { id = "lb", type = "context.lookbook", label = "Illegal Lookbook", position = new { x = 0, y = 0 } }
                },
                edges = Array.Empty<object>()
            }
        }, ct);
        badGraphResp.EnsureSuccessStatusCode();
        var badGraphId = Guid.Parse((await badGraphResp.Content.ReadFromJsonAsync<JsonObject>(ct))!["id"]!.GetValue<string>());
        var badRunResp = await _http.PostAsJsonAsync($"/api/pipelines/{badGraphId}/run", new { mode = "Full" }, ct);
        badRunResp.StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        // Valid Reel pipeline: MaterialKit -> I2V -> ReelSlot
        var createResp = await _http.PostAsJsonAsync("/api/pipelines", new
        {
            name = "Calacatta Reel Pipeline",
            scope = "Reels",
            materialKitId = kitId,
            reelDraftId = reelId,
            graph = new
            {
                schemaVersion = 1,
                nodes = new object[]
                {
                    new { id = "mk", type = "context.material_kit", label = "Material Kit", position = new { x = 0, y = 0 }, @params = new { materialKitId = kitId.ToString() } },
                    new { id = "i2v", type = "template.run", label = "Showroom I2V", position = new { x = 300, y = 0 }, templateId = i2vId, @params = new { seed = 55, steps = 4, duration = 2.0 } },
                    new { id = "slot", type = "sink.reel_slot", label = "Reel Slot", position = new { x = 600, y = 0 }, @params = new { reelDraftId = reelId.ToString(), shotArchetype = "HookMacro" } }
                },
                edges = new object[]
                {
                    new { id = "e1", sourceNodeId = "mk", sourcePort = "image", targetNodeId = "i2v", targetPort = "start_image" },
                    new { id = "e2", sourceNodeId = "mk", sourcePort = "text", targetNodeId = "i2v", targetPort = "prompt" },
                    new { id = "e3", sourceNodeId = "i2v", sourcePort = "video", targetNodeId = "slot", targetPort = "media" }
                }
            }
        }, ct);
        createResp.StatusCode.ShouldBe(HttpStatusCode.Created);
        var graphId = Guid.Parse((await createResp.Content.ReadFromJsonAsync<JsonObject>(ct))!["id"]!.GetValue<string>());

        var runResp = await _http.PostAsJsonAsync($"/api/pipelines/{graphId}/run", new { mode = "Full" }, ct);
        runResp.StatusCode.ShouldBe(HttpStatusCode.Created);
        var runId = Guid.Parse((await runResp.Content.ReadFromJsonAsync<JsonObject>(ct))!["id"]!.GetValue<string>());
        var done = await WaitForRunTerminalAsync(runId);
        done["status"]!.GetValue<string>().ShouldBe("Completed", done["errorSummary"]?.GetValue<string>());

        // Verify ReelSlot assigned and clip carries MaterialKitId
        var reelDetail = await _http.GetFromJsonAsync<JsonObject>($"/api/reels/{reelId}", ct);
        var slots = reelDetail!["slots"]!.AsArray();
        slots.Count.ShouldBe(1);
        slots[0]!["shotArchetype"]!.GetValue<string>().ShouldBe("HookMacro");
        var clipId = slots[0]!["outputClipId"]!.GetValue<string>();
        var clipDetail = await _http.GetFromJsonAsync<JsonObject>($"/api/clips/{clipId}", ct);
        clipDetail!["clip"]!["materialKitId"]!.GetValue<string>().ShouldBe(kitId.ToString());
    }
}
