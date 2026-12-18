using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using ComfyOrchestrator.Infrastructure.Persistence;
using ComfyOrchestrator.Domain.Entities;
using ComfyOrchestrator.Domain.Enums;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace ComfyOrchestrator.IntegrationTests;

[Trait("Category", "Integration")]
public sealed class V12UxApiIntegrationTests : IAsyncLifetime
{
    private string _tempRoot = null!;
    private MockComfyServerHandle? _mock;
    private WebApplicationFactory<ComfyOrchestrator.Api.ApiEntryPoint> _factory = null!;
    private HttpClient _http = null!;

    public async ValueTask InitializeAsync()
    {
        _mock = await MockComfyServerHandle.StartAsync();
        _tempRoot = Path.Combine(Path.GetTempPath(), $"comfy_orch_v12_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempRoot);

        _factory = new WebApplicationFactory<ComfyOrchestrator.Api.ApiEntryPoint>()
            .WithWebHostBuilder(b =>
            {
                b.UseEnvironment("Testing");
                b.UseSetting("Storage:MediaRoot", _tempRoot);
                b.UseSetting("ComfyUi:BaseUrl", _mock.BaseUrl);
                b.UseSetting("ComfyUi:HeartbeatSeconds", "1");
                b.UseSetting("ComfyUi:WsBackoffMinMs", "100");
                b.UseSetting("Queue:IdleWakeMs", "100");
                b.UseSetting("Queue:PollIntervalMs", "100");
                b.UseSetting("Media:FfmpegPath", "ffmpeg");
                b.UseSetting("Media:FfprobePath", "ffprobe");
            });

        _http = _factory.CreateClient();
        for (var i = 0; i < 40; i++)
        {
            var r = await _http.GetFromJsonAsync<JsonObject>("/api/server/status");
            if (r?["state"]?.GetValue<string>() == "Connected")
                return;
            await Task.Delay(100);
        }
        throw new TimeoutException("API did not connect to MockComfy in time.");
    }

    public async ValueTask DisposeAsync()
    {
        _http.Dispose();
        await _factory.DisposeAsync();
        SqliteConnection.ClearAllPools();
        if (_mock is not null) await _mock.DisposeAsync();
        if (Directory.Exists(_tempRoot))
        {
            try { Directory.Delete(_tempRoot, recursive: true); } catch { /* ignore */ }
        }
    }

    private static string FixturePath(string fileName)
        => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "tests", "fixtures", "workflows", fileName));

    private async Task<Guid> ImportTemplateAsync()
    {
        var wf = await File.ReadAllTextAsync(FixturePath("mock_t2v.api.json"));
        var desc = await File.ReadAllTextAsync(FixturePath("mock_t2v.descriptor.json"));
        var res = await _http.PostAsJsonAsync("/api/templates/import", new { workflowJson = wf, descriptorJson = desc, activate = true });
        res.EnsureSuccessStatusCode();
        var body = await res.Content.ReadFromJsonAsync<JsonObject>();
        return Guid.Parse(body!["id"]!.GetValue<string>());
    }

    private async Task<Guid> EnqueueAndWaitAsync(Guid tplId, string prompt, Guid? kitId = null)
    {
        var jobRes = await _http.PostAsJsonAsync("/api/jobs", new
        {
            templateId = tplId,
            @params = new { prompt, seed = 42, steps = 6 },
            materialKitId = kitId
        });
        jobRes.EnsureSuccessStatusCode();
        var job = await jobRes.Content.ReadFromJsonAsync<JsonObject>();
        var jobId = Guid.Parse(job!["id"]!.GetValue<string>());

        for (var i = 0; i < 100; i++)
        {
            var cur = await _http.GetFromJsonAsync<JsonObject>($"/api/jobs/{jobId}");
            var st = cur!["state"]!.GetValue<string>();
            if (st is "Completed" or "Failed" or "Cancelled") return jobId;
            await Task.Delay(100);
        }
        throw new TimeoutException($"Job {jobId} did not reach terminal state.");
    }

    [Fact]
    public async Task Template_ActiveToggle_IsIdempotent_Returns404_AndFiltersGetTemplates()
    {
        var tplId = await ImportTemplateAsync();

        // Unknown ID -> 404
        var notFound = await _http.PatchAsJsonAsync($"/api/templates/{Guid.NewGuid()}/active", new { isActive = false });
        notFound.StatusCode.ShouldBe(HttpStatusCode.NotFound);

        // Deactivate -> 200 & hidden from default GET /api/templates
        var deact = await _http.PatchAsJsonAsync($"/api/templates/{tplId}/active", new { isActive = false });
        deact.StatusCode.ShouldBe(HttpStatusCode.OK);
        var deactJson = await deact.Content.ReadFromJsonAsync<JsonObject>();
        deactJson!["isActive"]!.GetValue<bool>().ShouldBeFalse();

        // Idempotent deactivate
        var deact2 = await _http.PatchAsJsonAsync($"/api/templates/{tplId}/active", new { isActive = false });
        deact2.StatusCode.ShouldBe(HttpStatusCode.OK);

        var activeOnly = await _http.GetFromJsonAsync<JsonArray>("/api/templates");
        activeOnly!.Count.ShouldBe(0);

        var withInactive = await _http.GetFromJsonAsync<JsonArray>("/api/templates?includeInactive=true");
        withInactive!.Count.ShouldBe(1);
        withInactive[0]!["isActive"]!.GetValue<bool>().ShouldBeFalse();

        // Reactivate -> visible again
        var act = await _http.PatchAsJsonAsync($"/api/templates/{tplId}/active", new { isActive = true });
        act.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await _http.GetFromJsonAsync<JsonArray>("/api/templates"))!.Count.ShouldBe(1);
    }

    [Fact]
    public async Task ClipsPaged_KeysetCursor_IsStableAcrossInserts_HasFilterParity_AndRejectsMalformedCursor()
    {
        var tplId = await ImportTemplateAsync();
        var kitRes = await _http.PostAsJsonAsync("/api/material-kits", new { nameEn = "Quartz", nameFa = "کوارتز" });
        kitRes.EnsureSuccessStatusCode();
        var kitId = Guid.Parse((await kitRes.Content.ReadFromJsonAsync<JsonObject>())!["id"]!.GetValue<string>());

        for (var i = 1; i <= 5; i++)
            await EnqueueAndWaitAsync(tplId, $"paged clip {i}", i <= 3 ? kitId : null);

        // Malformed cursor -> 400
        var badCursor = await _http.GetAsync("/api/clips/paged?cursor=not-a-valid-cursor!!!");
        badCursor.StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        // Page 1 (limit=2)
        var page1 = await _http.GetFromJsonAsync<JsonObject>("/api/clips/paged?limit=2");
        page1!["hasMore"]!.GetValue<bool>().ShouldBeTrue();
        var items1 = page1["items"]!.AsArray();
        items1.Count.ShouldBe(2);
        var cursor1 = page1["nextCursor"]!.GetValue<string>();

        // Insert a brand-new clip between page 1 and page 2
        await EnqueueAndWaitAsync(tplId, "paged clip 6 inserted mid-pagination");

        // Page 2 & Page 3 should have zero duplicates and zero skipped rows from the original 5
        var page2 = await _http.GetFromJsonAsync<JsonObject>($"/api/clips/paged?limit=2&cursor={Uri.EscapeDataString(cursor1)}");
        var items2 = page2!["items"]!.AsArray();
        items2.Count.ShouldBe(2);
        var cursor2 = page2["nextCursor"]!.GetValue<string>();

        var page3 = await _http.GetFromJsonAsync<JsonObject>($"/api/clips/paged?limit=2&cursor={Uri.EscapeDataString(cursor2)}");
        page3!["hasMore"]!.GetValue<bool>().ShouldBeFalse();
        var items3 = page3["items"]!.AsArray();
        items3.Count.ShouldBe(1);

        var seenIds = items1.Concat(items2).Concat(items3).Select(x => x!["id"]!.GetValue<string>()).ToList();
        seenIds.Distinct().Count().ShouldBe(5);

        // Filter parity with GET /api/clips
        var legacyFiltered = await _http.GetFromJsonAsync<JsonObject>($"/api/clips?materialKitId={kitId}&q=paged");
        var pagedFiltered = await _http.GetFromJsonAsync<JsonObject>($"/api/clips/paged?materialKitId={kitId}&q=paged&limit=50");
        pagedFiltered!["items"]!.AsArray().Count.ShouldBe(legacyFiltered!["items"]!.AsArray().Count);
        pagedFiltered["items"]!.AsArray().Count.ShouldBe(3);
    }

    [Fact]
    public async Task RetryFailed_SupportsBatchId_ExplicitJobIdsWithSkipped_AndSequentialOrdering()
    {
        var tplId = await ImportTemplateAsync();

        // Pause queue, create 1 completed job and 2 failed jobs in a batch
        var okJobId = await EnqueueAndWaitAsync(tplId, "good job");
        var batchRes = await _http.PostAsJsonAsync("/api/batches", new
        {
            templateId = tplId,
            mode = "cartesian",
            baseParams = new { },
            axes = new { prompt = new[] { "[[mock:oom]] fail A", "[[mock:oom]] fail B" }, seed = new { @fixed = new[] { 101 } } }
        });
        batchRes.EnsureSuccessStatusCode();
        var batchJson = await batchRes.Content.ReadFromJsonAsync<JsonObject>();
        var batchId = batchJson!["id"]!.GetValue<string>();

        Guid[] batchJobIds = [];
        for (var i = 0; i < 100; i++)
        {
            var q = await _http.GetFromJsonAsync<JsonObject>("/api/queue");
            var items = q!["items"]!.AsArray().Where(x => x!["batchId"]?.GetValue<string>() == batchId).ToList();
            if (items.Count == 2 && items.All(x => x!["state"]!.GetValue<string>() == "Failed"))
            {
                batchJobIds = items.Select(x => Guid.Parse(x!["id"]!.GetValue<string>())).ToArray();
                break;
            }
            await Task.Delay(100);
        }
        batchJobIds.Length.ShouldBe(2);

        // Pause queue so retried jobs stay Pending for inspection
        (await _http.PostAsync("/api/queue/pause", null)).EnsureSuccessStatusCode();

        // 1. Explicit JobIds with mixed Failed + Completed + missing
        var missingId = Guid.NewGuid().ToString();
        var explicitRes = await _http.PostAsJsonAsync("/api/jobs/retry-failed", new
        {
            jobIds = new[] { batchJobIds[0].ToString(), okJobId.ToString(), missingId, batchJobIds[0].ToString() },
            limit = 50
        });
        explicitRes.StatusCode.ShouldBe(HttpStatusCode.OK);
        var explicitJson = await explicitRes.Content.ReadFromJsonAsync<JsonObject>();
        explicitJson!["retriedCount"]!.GetValue<int>().ShouldBe(1);
        explicitJson["skippedCount"]!.GetValue<int>().ShouldBe(2);

        // 2. Retry remaining failed job by BatchId
        var batchRetryRes = await _http.PostAsJsonAsync("/api/jobs/retry-failed", new { batchId, limit = 10 });
        batchRetryRes.StatusCode.ShouldBe(HttpStatusCode.OK);
        var batchRetryJson = await batchRetryRes.Content.ReadFromJsonAsync<JsonObject>();
        batchRetryJson!["retriedCount"]!.GetValue<int>().ShouldBe(1);

        // Verify both are Pending with sequential QueueOrder
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StudioDbContext>();
        var retriedJobs = await db.Jobs.AsNoTracking().Where(j => batchJobIds.Contains(j.Id)).OrderBy(j => j.QueueOrder).ToListAsync();
        retriedJobs.Count.ShouldBe(2);
        retriedJobs.All(j => j.State == JobState.Pending).ShouldBeTrue();
        retriedJobs[1].QueueOrder.ShouldBeGreaterThan(retriedJobs[0].QueueOrder);
    }

    [Fact]
    public async Task E2_Template_ServerCatalog_DeepValidator_And_SmokeTest_Work_EndToEnd()
    {
        (await _http.PostAsync("/api/__test/reset", null)).EnsureSuccessStatusCode();

        // 1. Server catalog introspects MockComfy /object_info
        var cat = await _http.GetFromJsonAsync<JsonObject>("/api/templates/server-catalog");
        cat.ShouldNotBeNull();
        cat!["isMockServer"]!.GetValue<bool>().ShouldBeTrue();
        cat["detectedPipelines"]!.AsArray().Select(x => x!.GetValue<string>()).ShouldContain("mock-t2v");
        cat["unets"]!.AsArray().Select(x => x!.GetValue<string>()).ShouldContain("mock_minimax_h3.safetensors");

        // 2. Deep CheckServer flags COMFY_DYNAMICCOMBO_V3 object shape and missing model filenames
        var badWf = """
        {
          "1": { "class_type": "MockUNETLoader", "inputs": { "unet_name": "nonexistent_model.safetensors" } },
          "2": { "class_type": "MockDecodeAndSaveVideo", "inputs": { "filename_prefix": "orch", "tiling": { "tiling": "disabled" } } }
        }
        """;
        var badDesc = """
        {
          "schemaVersion": 1,
          "key": "bad-v3-combo",
          "kind": "t2v",
          "displayName": "Bad V3 Combo",
          "bindings": [
            { "name": "prompt", "type": "string", "targets": [{ "ref": "2.filename_prefix" }] }
          ],
          "outputs": [{ "name": "video", "mediaType": "Video", "node": { "id": "2" }, "primary": true }]
        }
        """;
        var impBad = await _http.PostAsJsonAsync("/api/templates/import", new { workflowJson = badWf, descriptorJson = badDesc, activate = false });
        impBad.EnsureSuccessStatusCode();
        var badId = Guid.Parse((await impBad.Content.ReadFromJsonAsync<JsonObject>())!["id"]!.GetValue<string>());

        var checkRes = await _http.PostAsJsonAsync($"/api/templates/{badId}/check-server", new { });
        checkRes.EnsureSuccessStatusCode();
        var checkJson = await checkRes.Content.ReadFromJsonAsync<JsonObject>();
        checkJson!["compatible"]!.GetValue<bool>().ShouldBeFalse();
        checkJson["isMockTemplate"]!.GetValue<bool>().ShouldBeTrue();
        checkJson["missingInputs"]!.AsArray().Any(x => x!.GetValue<string>().Contains("COMFY_DYNAMICCOMBO_V3")).ShouldBeTrue();
        checkJson["missingModels"]!.AsArray().Any(x => x!.GetValue<string>().Contains("nonexistent_model.safetensors")).ShouldBeTrue();

        // 3. Smoke test schedules front-of-queue clamped 4-step job, never mutates template, and ingests as Archived + smoke-test tag
        var tplId = await ImportTemplateAsync();
        var smokeRes = await _http.PostAsJsonAsync($"/api/templates/{tplId}/smoke-test", new { maxSteps = 4 });
        smokeRes.StatusCode.ShouldBe(HttpStatusCode.Created);
        var smokeJson = await smokeRes.Content.ReadFromJsonAsync<JsonObject>();
        smokeJson!["clampedParameters"]!["steps"]!.GetValue<int>().ShouldBe(4);
        var smokeJobId = Guid.Parse(smokeJson["jobId"]!.GetValue<string>());

        for (var i = 0; i < 100; i++)
        {
            var cur = await _http.GetFromJsonAsync<JsonObject>($"/api/jobs/{smokeJobId}");
            if (cur!["state"]!.GetValue<string>() == "Completed") break;
            await Task.Delay(100);
        }

        // Default template steps (10) in saved descriptor must remain unmutated
        var savedDetail = await _http.GetFromJsonAsync<JsonObject>($"/api/templates/{tplId}");
        var stepsBinding = savedDetail!["descriptor"]!["bindings"]!.AsArray()
            .First(b => b!["name"]!.GetValue<string>() == "steps");
        stepsBinding!["default"]!.GetValue<int>().ShouldBe(10);

        // Clip ingested as Archived with tag 'smoke-test' (not polluting Inbox)
        var inboxClips = await _http.GetFromJsonAsync<JsonObject>("/api/clips?status=Inbox");
        inboxClips!["items"]!.AsArray().Count.ShouldBe(0);

        var archivedClips = await _http.GetFromJsonAsync<JsonObject>("/api/clips?status=Archived");
        archivedClips!["items"]!.AsArray().Count.ShouldBe(1);
        var smokeClip = archivedClips["items"]![0]!.AsObject();
        smokeClip["tags"]!.AsArray().Select(t => t!.GetValue<string>()).ShouldContain("smoke-test");
    }
}
