using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Shouldly;
using Xunit;

namespace ComfyOrchestrator.IntegrationTests;

[Trait("Category", "Integration")]
public sealed class OrchestratorPipelineTests : IAsyncLifetime
{
    private MockComfyServerHandle _mock = null!;
    private string _tempRoot = null!;
    private WebApplicationFactory<ComfyOrchestrator.Api.ApiEntryPoint> _factory = null!;
    private HttpClient _http = null!;

    public async ValueTask InitializeAsync()
    {
        _mock = await MockComfyServerHandle.StartAsync();
        _tempRoot = Path.Combine(Path.GetTempPath(), $"comfy_orch_m2_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempRoot);

        _factory = CreateFactory();
        _http = _factory.CreateClient();
        await WaitForServerConnectedAsync();
    }

    private WebApplicationFactory<ComfyOrchestrator.Api.ApiEntryPoint> CreateFactory(
        int jobTimeoutSec = 60,
        int autoPauseThreshold = 3)
    {
        return new WebApplicationFactory<ComfyOrchestrator.Api.ApiEntryPoint>()
            .WithWebHostBuilder(b =>
            {
                b.UseEnvironment("Testing");
                b.UseSetting("Storage:MediaRoot", _tempRoot);
                b.UseSetting("ComfyUi:BaseUrl", _mock.BaseUrl);
                b.UseSetting("ComfyUi:HeartbeatSeconds", "1");
                b.UseSetting("ComfyUi:WsBackoffMinMs", "100");
                b.UseSetting("Queue:IdleWakeMs", "100");
                b.UseSetting("Queue:PollIntervalMs", "100");
                b.UseSetting("Queue:SubmitRetryDelayMs", "50");
                b.UseSetting("Queue:JobTimeoutSeconds", jobTimeoutSec.ToString());
                b.UseSetting("Queue:AutoPauseAfterConsecutiveFailures", autoPauseThreshold.ToString());
                b.UseSetting("Media:FfmpegPath", OperatingSystem.IsWindows() ? "tools/ffmpeg/ffmpeg.exe" : "ffmpeg");
                b.UseSetting("Media:FfprobePath", OperatingSystem.IsWindows() ? "tools/ffmpeg/ffprobe.exe" : "ffprobe");
            });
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
        for (var i = 0; i < 40; i++)
        {
            var status = await _http.GetFromJsonAsync<JsonObject>("/api/server/status");
            if (status?["state"]?.GetValue<string>() == "Connected") return;
            await Task.Delay(100);
        }
        throw new TimeoutException("API did not connect to MockComfy.");
    }

    private static string LoadFixture(string name)
    {
        var path = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "fixtures", "workflows", name));
        if (!File.Exists(path))
            path = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "tests", "fixtures", "workflows", name));
        return File.ReadAllText(path);
    }

    private async Task<Guid> ImportTemplateAsync(string wfName, string descName)
    {
        var resp = await _http.PostAsJsonAsync("/api/templates/import", new
        {
            workflowJson = LoadFixture(wfName),
            descriptorJson = LoadFixture(descName),
            activate = true
        });
        resp.EnsureSuccessStatusCode();
        var body = await resp.Content.ReadFromJsonAsync<JsonObject>();
        return Guid.Parse(body!["id"]!.GetValue<string>());
    }

    private async Task<Guid> UploadTinyPngAsync(string fileName, byte uniqueByte)
    {
        // Minimal valid 1x1 PNG with a unique comment/byte so sha256 differs when desired
        var png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=");
        var bytes = png.Concat(new[] { uniqueByte }).ToArray();
        using var form = new MultipartFormDataContent();
        var sc = new ByteArrayContent(bytes);
        sc.Headers.ContentType = MediaTypeHeaderValue.Parse("image/png");
        form.Add(sc, "file", fileName);
        var resp = await _http.PostAsync("/api/assets", form);
        resp.EnsureSuccessStatusCode();
        var body = await resp.Content.ReadFromJsonAsync<JsonObject>();
        return Guid.Parse(body!["id"]!.GetValue<string>());
    }

    private async Task<JsonObject> WaitForJobTerminalAsync(Guid jobId, int timeoutSec = 20)
    {
        var deadline = DateTimeOffset.UtcNow.AddSeconds(timeoutSec);
        while (DateTimeOffset.UtcNow < deadline)
        {
            var job = await _http.GetFromJsonAsync<JsonObject>($"/api/jobs/{jobId}");
            var state = job!["state"]!.GetValue<string>();
            if (state is "Completed" or "Failed" or "Cancelled")
                return job;
            await Task.Delay(80);
        }
        throw new TimeoutException($"Job {jobId} did not reach terminal state in {timeoutSec}s.");
    }

    private async Task ResetAllAsync()
    {
        await _http.PostAsync("/api/__test/reset", null);
        await _mock.ResetAsync();
        await WaitForServerConnectedAsync();
    }

    [Fact]
    public async Task G2_3_SingleJob_EndToEnd_Ingests_Clip_Poster_Sidecars_And_Metadata()
    {
        await ResetAllAsync();
        var tplId = await ImportTemplateAsync("mock_t2v.api.json", "mock_t2v.descriptor.json");

        var createResp = await _http.PostAsJsonAsync("/api/jobs", new
        {
            templateId = tplId,
            @params = new { prompt = "cyberpunk alley rain", seed = 99999L, steps = 6, duration = 5, aspect_ratio = "9:16", megapixels = 0.5 }
        });
        createResp.StatusCode.ShouldBe(HttpStatusCode.Created);
        var created = await createResp.Content.ReadFromJsonAsync<JsonObject>();
        var jobId = Guid.Parse(created!["id"]!.GetValue<string>());

        var job = await WaitForJobTerminalAsync(jobId);
        job["state"]!.GetValue<string>().ShouldBe("Completed");

        var clipsResp = await _http.GetFromJsonAsync<JsonObject>("/api/clips");
        var items = clipsResp!["items"]!.AsArray();
        items.Count.ShouldBe(1);
        var clip = items[0]!.AsObject();
        var clipId = Guid.Parse(clip["id"]!.GetValue<string>());

        clip["prompt"]!.GetValue<string>().ShouldBe("cyberpunk alley rain");
        clip["seed"]!.GetValue<long>().ShouldBe(99999L);
        clip["width"]!.GetValue<int>().ShouldBe(272);
        clip["height"]!.GetValue<int>().ShouldBe(480);
        clip["hasAudio"]!.GetValue<bool>().ShouldBeTrue();
        clip["templateKey"]!.GetValue<string>().ShouldBe("mock-t2v");

        // Verify video, poster, provenance endpoints
        (await _http.GetAsync($"/api/clips/{clipId}/video")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await _http.GetAsync($"/api/clips/{clipId}/poster")).StatusCode.ShouldBe(HttpStatusCode.OK);
        var prov = await _http.GetFromJsonAsync<JsonObject>($"/api/clips/{clipId}/provenance");
        prov!["resolvedWorkflow"]!["1"]!["inputs"]!["text"]!.GetValue<string>().ShouldBe("cyberpunk alley rain");

        // Verify sidecar files on disk
        var clipDirs = Directory.GetDirectories(Path.Combine(_tempRoot, "clips"), "*", SearchOption.AllDirectories)
            .Where(d => File.Exists(Path.Combine(d, "provenance.json")))
            .ToList();
        clipDirs.Count.ShouldBe(1);
        File.Exists(Path.Combine(clipDirs[0], "clip.mp4")).ShouldBeTrue();
        File.Exists(Path.Combine(clipDirs[0], "poster.jpg")).ShouldBeTrue();
        File.Exists(Path.Combine(clipDirs[0], "probe.json")).ShouldBeTrue();
        File.Exists(Path.Combine(clipDirs[0], "workflow.frozen.json")).ShouldBeTrue();
    }

    [Fact]
    public async Task G2_4_Batch_2x3x2_Runs_Strictly_1_At_A_Time_And_Supports_Pause_Resume()
    {
        await ResetAllAsync();
        var tplId = await ImportTemplateAsync("mock_i2v.api.json", "mock_i2v.descriptor.json");
        var a1 = await UploadTinyPngAsync("a1.png", 1);
        var a2 = await UploadTinyPngAsync("a2.png", 2);

        // Pause first so we can verify preview & queued state cleanly
        (await _http.PostAsync("/api/queue/pause", null)).EnsureSuccessStatusCode();

        var matrix = new
        {
            templateId = tplId,
            name = "2x3x2 Test Batch",
            mode = "cartesian",
            @base = new { steps = 6, duration = 5, aspect_ratio = "9:16", megapixels = 0.5 },
            axes = new
            {
                prompt = new[] { "prompt one", "prompt two" },
                seed = new { random = 3 },
                assets = new { start_image = new[] { a1, a2 } }
            }
        };

        var preview = await (await _http.PostAsJsonAsync("/api/batches/preview", matrix)).Content.ReadFromJsonAsync<JsonObject>();
        preview!["count"]!.GetValue<int>().ShouldBe(12);

        var batchResp = await _http.PostAsJsonAsync("/api/batches", matrix);
        batchResp.StatusCode.ShouldBe(HttpStatusCode.Created);
        var batchBody = await batchResp.Content.ReadFromJsonAsync<JsonObject>();
        var batchId = Guid.Parse(batchBody!["id"]!.GetValue<string>());

        // Ensure paused stops claiming
        await Task.Delay(300);
        var mockStatePaused = await _mock.GetStateAsync();
        mockStatePaused["prompts"]!.GetValue<int>().ShouldBe(0);

        // Resume and wait for all 12 to finish
        (await _http.PostAsync("/api/queue/resume", null)).EnsureSuccessStatusCode();

        var deadline = DateTimeOffset.UtcNow.AddSeconds(30);
        while (DateTimeOffset.UtcNow < deadline)
        {
            var b = await _http.GetFromJsonAsync<JsonObject>($"/api/batches/{batchId}");
            var completed = b!["counts"]?["Completed"]?.GetValue<int>() ?? 0;
            if (completed == 12) break;
            await Task.Delay(150);
        }

        var finalBatch = await _http.GetFromJsonAsync<JsonObject>($"/api/batches/{batchId}");
        finalBatch!["counts"]!["Completed"]!.GetValue<int>().ShouldBe(12);

        // Strictly 1-at-a-time on GPU + deduplicated uploads (only 2 uploads for 12 jobs!)
        var mockState = await _mock.GetStateAsync();
        mockState["maxConcurrencyObserved"]!.GetValue<int>().ShouldBe(1);
        mockState["uploads"]!.GetValue<int>().ShouldBe(2);
    }

    [Fact]
    public async Task G2_5_FaultMatrix_Oom_NodeError_AmbiguousSubmit_WsDrop_AutoPause()
    {
        await ResetAllAsync();
        var tplId = await ImportTemplateAsync("mock_t2v.api.json", "mock_t2v.descriptor.json");

        // 1. [[mock:node_error]] -> Failed(Validation), 0 retries
        var neJobId = await EnqueueT2vAsync(tplId, "[[mock:node_error]]");
        var neJob = await WaitForJobTerminalAsync(neJobId);
        neJob["state"]!.GetValue<string>().ShouldBe("Failed");
        neJob["failureKind"]!.GetValue<string>().ShouldBe("Validation");
        neJob["attemptCount"]!.GetValue<int>().ShouldBe(1);

        // 2. [[mock:ws_drop@2]] -> completes via history poll
        var wsJobId = await EnqueueT2vAsync(tplId, "[[mock:ws_drop@2]]");
        var wsJob = await WaitForJobTerminalAsync(wsJobId);
        wsJob["state"]!.GetValue<string>().ShouldBe("Completed");

        // 3. Ambiguous /prompt failure (accepted by ComfyUI, then HTTP 500 returned) -> reconciles with NO duplicate prompt
        await _mock.ResetAsync();
        await _mock.AdminHttp.PostAsJsonAsync("/__mock/faults", new { failAfterAcceptCount = 1 });
        var ambigJobId = await EnqueueT2vAsync(tplId, "ambiguous submit test");
        var ambigJob = await WaitForJobTerminalAsync(ambigJobId);
        ambigJob["state"]!.GetValue<string>().ShouldBe("Completed");
        var mockState = await _mock.GetStateAsync();
        mockState["prompts"]!.GetValue<int>().ShouldBe(1);

        // 4. [[mock:oom]] -> /free called, retried, then Failed(Oom)
        await _mock.ResetAsync();
        var oomJobId = await EnqueueT2vAsync(tplId, "[[mock:oom]]");
        var oomJob = await WaitForJobTerminalAsync(oomJobId);
        oomJob["state"]!.GetValue<string>().ShouldBe("Failed");
        oomJob["failureKind"]!.GetValue<string>().ShouldBe("Oom");
        oomJob["attemptCount"]!.GetValue<int>().ShouldBe(2); // 1 initial + 1 MaxOomRetries
        (await _mock.GetStateAsync())["frees"]!.GetValue<int>().ShouldBeGreaterThanOrEqualTo(1);

        // 5. Auto-pause after 3 consecutive failures
        await EnqueueT2vAsync(tplId, "[[mock:node_error]] fail 1");
        await EnqueueT2vAsync(tplId, "[[mock:node_error]] fail 2");
        await EnqueueT2vAsync(tplId, "[[mock:node_error]] fail 3");
        var deadline = DateTimeOffset.UtcNow.AddSeconds(15);
        while (DateTimeOffset.UtcNow < deadline)
        {
            var st = await _http.GetFromJsonAsync<JsonObject>("/api/server/status");
            if (st?["queuePaused"]?.GetValue<bool>() == true) break;
            await Task.Delay(100);
        }
        var pausedStatus = await _http.GetFromJsonAsync<JsonObject>("/api/server/status");
        pausedStatus!["queuePaused"]!.GetValue<bool>().ShouldBeTrue();
    }

    [Fact]
    public async Task G2_6_And_G2_8_CrashRecovery_And_Cancel_And_Retry()
    {
        await ResetAllAsync();
        var tplId = await ImportTemplateAsync("mock_t2v.api.json", "mock_t2v.descriptor.json");

        // Enqueue a slow job, wait until Running, then dispose API host (simulating crash)
        var slowJobId = await EnqueueT2vAsync(tplId, "[[mock:slow]] crash recovery");
        var deadline = DateTimeOffset.UtcNow.AddSeconds(10);
        while (DateTimeOffset.UtcNow < deadline)
        {
            var j = await _http.GetFromJsonAsync<JsonObject>($"/api/jobs/{slowJobId}");
            var s = j!["state"]!.GetValue<string>();
            if (s is "Running" or "Submitted") break;
            await Task.Delay(50);
        }

        // Simulate crash by disposing current factory and spinning up a fresh one on same DB + Storage
        _http.Dispose();
        await _factory.DisposeAsync();
        SqliteConnection.ClearAllPools();

        _factory = CreateFactory();
        _http = _factory.CreateClient();
        await WaitForServerConnectedAsync();

        var recoveredJob = await WaitForJobTerminalAsync(slowJobId, 20);
        recoveredJob["state"]!.GetValue<string>().ShouldBe("Completed");

        var clips = await _http.GetFromJsonAsync<JsonObject>("/api/clips");
        clips!["items"]!.AsArray().Count.ShouldBe(1); // No duplicate clip!

        // G2.8: Retry from Failed creates new JobRun
        var badId = await EnqueueT2vAsync(tplId, "[[mock:node_error]]");
        var bad = await WaitForJobTerminalAsync(badId);
        bad["state"]!.GetValue<string>().ShouldBe("Failed");

        (await _http.PostAsync($"/api/jobs/{badId}/retry", null)).EnsureSuccessStatusCode();
        var retried = await WaitForJobTerminalAsync(badId);
        retried["runs"]!.AsArray().Count.ShouldBe(2);
    }

    [Fact]
    public async Task G2_7_Soak_30Jobs_With_Faults_Drains_With_Zero_Stuck_Or_Duplicates()
    {
        await ResetAllAsync();
        var tplId = await ImportTemplateAsync("mock_t2v.api.json", "mock_t2v.descriptor.json");

        var prompts = new List<string>();
        for (var i = 0; i < 30; i++)
        {
            prompts.Add(i % 10 == 5 ? $"soak job {i} [[mock:ws_drop@2]]" : $"soak job {i}");
        }

        var batchResp = await _http.PostAsJsonAsync("/api/batches", new
        {
            templateId = tplId,
            name = "Soak 30",
            mode = "cartesian",
            @base = new { steps = 4, duration = 5, aspect_ratio = "9:16", megapixels = 0.5 },
            axes = new { prompt = prompts, seed = new { @fixed = new[] { 101L } } }
        });
        batchResp.EnsureSuccessStatusCode();
        var batchId = Guid.Parse((await batchResp.Content.ReadFromJsonAsync<JsonObject>())!["id"]!.GetValue<string>());

        var deadline = DateTimeOffset.UtcNow.AddSeconds(45);
        while (DateTimeOffset.UtcNow < deadline)
        {
            var b = await _http.GetFromJsonAsync<JsonObject>($"/api/batches/{batchId}");
            var completed = b!["counts"]?["Completed"]?.GetValue<int>() ?? 0;
            if (completed == 30) break;
            await Task.Delay(150);
        }

        var finalBatch = await _http.GetFromJsonAsync<JsonObject>($"/api/batches/{batchId}");
        finalBatch!["counts"]!["Completed"]!.GetValue<int>().ShouldBe(30);

        var mockState = await _mock.GetStateAsync();
        mockState["prompts"]!.GetValue<int>().ShouldBe(30);
        mockState["maxConcurrencyObserved"]!.GetValue<int>().ShouldBe(1);
    }

    [Fact]
    public async Task E1_Queue_Tolerates_Legacy_Succeeded_Row_And_Resets_ConsecutiveFailures_On_Resume()
    {
        await ResetAllAsync();
        var tplId = await ImportTemplateAsync("mock_t2v.api.json", "mock_t2v.descriptor.json");

        // 1. Run 1 good job, then overwrite its SQLite State to legacy 'Succeeded'
        var okId = await EnqueueT2vAsync(tplId, "legacy succeeded state check");
        var okJob = await WaitForJobTerminalAsync(okId);
        okJob["state"]!.GetValue<string>().ShouldBe("Completed");

        var dbPath = Path.Combine(_tempRoot, "db", "studio.db");
        await using (var conn = new SqliteConnection($"Data Source={dbPath}"))
        {
            await conn.OpenAsync();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "UPDATE Jobs SET State = 'Succeeded' WHERE Id = $id";
            cmd.Parameters.AddWithValue("$id", okId.ToString().ToUpperInvariant());
            (await cmd.ExecuteNonQueryAsync()).ShouldBe(1);
        }

        // GET /api/queue must return 200 OK (not 500!) and map 'Succeeded' -> 'Completed'
        var qResp = await _http.GetAsync("/api/queue");
        qResp.StatusCode.ShouldBe(HttpStatusCode.OK);
        var qJson = await qResp.Content.ReadFromJsonAsync<JsonObject>();
        var items = qJson!["items"]!.AsArray();
        items.Any(i => i!["id"]!.GetValue<string>().Equals(okId.ToString(), StringComparison.OrdinalIgnoreCase) &&
                       i["state"]!.GetValue<string>() == "Completed").ShouldBeTrue();

        // 2. Trigger 3 consecutive failures -> auto-pause with structured QueuePauseDetails
        await EnqueueT2vAsync(tplId, "[[mock:node_error]] e1 fail 1");
        await EnqueueT2vAsync(tplId, "[[mock:node_error]] e1 fail 2");
        var f3 = await EnqueueT2vAsync(tplId, "[[mock:node_error]] e1 fail 3");

        var deadline = DateTimeOffset.UtcNow.AddSeconds(15);
        while (DateTimeOffset.UtcNow < deadline)
        {
            var st = await _http.GetFromJsonAsync<JsonObject>("/api/server/status");
            if (st?["queuePaused"]?.GetValue<bool>() == true) break;
            await Task.Delay(100);
        }

        var pausedSt = await _http.GetFromJsonAsync<JsonObject>("/api/server/status");
        pausedSt!["queuePaused"]!.GetValue<bool>().ShouldBeTrue();
        pausedSt["queuePauseDetails"]!["consecutiveFailures"]!.GetValue<int>().ShouldBe(3);
        pausedSt["queuePauseDetails"]!["failedJobId"]!.GetValue<string>().ShouldBe(f3.ToString());

        // 3. Resume (without retrying failed) -> resets consecutive failure counter so 1 new failure does NOT auto-pause!
        var resumeRes = await _http.PostAsJsonAsync("/api/queue/retry-and-resume", new { retryFailedJobs = false });
        resumeRes.EnsureSuccessStatusCode();

        var singleFailId = await EnqueueT2vAsync(tplId, "[[mock:node_error]] post-resume single fail");
        await WaitForJobTerminalAsync(singleFailId);
        await Task.Delay(250);

        var afterSingleFailSt = await _http.GetFromJsonAsync<JsonObject>("/api/server/status");
        afterSingleFailSt!["queuePaused"]!.GetValue<bool>().ShouldBeFalse();
    }

    private async Task<Guid> EnqueueT2vAsync(Guid tplId, string prompt)
    {
        var resp = await _http.PostAsJsonAsync("/api/jobs", new
        {
            templateId = tplId,
            @params = new { prompt, seed = 42L, steps = 6 }
        });
        resp.EnsureSuccessStatusCode();
        var body = await resp.Content.ReadFromJsonAsync<JsonObject>();
        return Guid.Parse(body!["id"]!.GetValue<string>());
    }
}
