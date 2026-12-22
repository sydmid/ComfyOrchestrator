using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Shouldly;
using Xunit;

namespace ComfyOrchestrator.IntegrationTests;

[Trait("Category", "Integration")]
public sealed class GalleryAndTriageIntegrationTests : IAsyncLifetime
{
    private MockComfyServerHandle _mock = null!;
    private string _tempRoot = null!;
    private WebApplicationFactory<ComfyOrchestrator.Api.ApiEntryPoint> _factory = null!;
    private HttpClient _http = null!;

    public async ValueTask InitializeAsync()
    {
        _mock = await MockComfyServerHandle.StartAsync();
        _tempRoot = Path.Combine(Path.GetTempPath(), $"comfy_orch_m4_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempRoot);

        _factory = new WebApplicationFactory<ComfyOrchestrator.Api.ApiEntryPoint>()
            .WithWebHostBuilder(b =>
            {
                b.UseEnvironment("Testing");
                b.UseSetting("Storage:MediaRoot", _tempRoot);
                b.UseSetting("ComfyUi:BaseUrl", _mock.BaseUrl);
                b.UseSetting("ComfyUi:HeartbeatSeconds", "1");
                b.UseSetting("Queue:IdleWakeMs", "100");
                b.UseSetting("Queue:PollIntervalMs", "100");
                b.UseSetting("Media:FfmpegPath", OperatingSystem.IsWindows() ? "tools/ffmpeg/ffmpeg.exe" : "ffmpeg");
                b.UseSetting("Media:FfprobePath", OperatingSystem.IsWindows() ? "tools/ffmpeg/ffprobe.exe" : "ffprobe");
            });

        _http = _factory.CreateClient();
        for (var i = 0; i < 40; i++)
        {
            var st = await _http.GetFromJsonAsync<JsonObject>("/api/server/status");
            if (st?["state"]?.GetValue<string>() == "Connected") break;
            await Task.Delay(100);
        }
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

    private static string LoadFixture(string name)
    {
        var path = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "fixtures", "workflows", name));
        if (!File.Exists(path))
            path = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "tests", "fixtures", "workflows", name));
        return File.ReadAllText(path);
    }

    [Fact]
    public async Task G4_1_Pagination_Bulk_Provenance_Rerun_ExtractFrame_SoftDelete()
    {
        var tplResp = await _http.PostAsJsonAsync("/api/templates/import", new
        {
            workflowJson = LoadFixture("mock_t2v.api.json"),
            descriptorJson = LoadFixture("mock_t2v.descriptor.json"),
            activate = true
        });
        tplResp.EnsureSuccessStatusCode();
        var tplId = Guid.Parse((await tplResp.Content.ReadFromJsonAsync<JsonObject>())!["id"]!.GetValue<string>());

        // Seed 3 clips via batch
        var batchResp = await _http.PostAsJsonAsync("/api/batches", new
        {
            templateId = tplId,
            mode = "cartesian",
            @base = new { steps = 4 },
            axes = new { prompt = new[] { "clip 1", "clip 2", "clip 3" }, seed = new { @fixed = new[] { 10L } } }
        });
        batchResp.EnsureSuccessStatusCode();
        var batchId = Guid.Parse((await batchResp.Content.ReadFromJsonAsync<JsonObject>())!["id"]!.GetValue<string>());

        var deadline = DateTimeOffset.UtcNow.AddSeconds(25);
        while (DateTimeOffset.UtcNow < deadline)
        {
            var b = await _http.GetFromJsonAsync<JsonObject>($"/api/batches/{batchId}");
            if ((b!["counts"]?["Completed"]?.GetValue<int>() ?? 0) == 3) break;
            await Task.Delay(100);
        }

        // Keyset pagination (limit=2 -> 2 + 1)
        var page1 = await _http.GetFromJsonAsync<JsonObject>("/api/clips?limit=2");
        page1!["items"]!.AsArray().Count.ShouldBe(2);
        var cursor = page1["nextCursor"]!.GetValue<string>();
        var page2 = await _http.GetFromJsonAsync<JsonObject>($"/api/clips?limit=2&cursor={cursor}");
        page2!["items"]!.AsArray().Count.ShouldBe(1);

        var allIds = page1["items"]!.AsArray().Concat(page2["items"]!.AsArray())
            .Select(x => Guid.Parse(x!["id"]!.GetValue<string>()))
            .ToList();

        // Bulk status + tag + collection
        var colResp = await _http.PostAsJsonAsync("/api/collections", new { name = "Best Reels" });
        colResp.EnsureSuccessStatusCode();
        var colId = Guid.Parse((await colResp.Content.ReadFromJsonAsync<JsonObject>())!["id"]!.GetValue<string>());

        var bulkResp = await _http.PostAsJsonAsync("/api/clips/bulk", new
        {
            ids = allIds.Take(2).ToArray(),
            status = "Starred",
            addTag = "social-ready",
            collectionId = colId
        });
        bulkResp.EnsureSuccessStatusCode();

        var filtered = await _http.GetFromJsonAsync<JsonObject>($"/api/clips?status=Starred&tag=social-ready&collection={colId}");
        filtered!["items"]!.AsArray().Count.ShouldBe(2);

        // Provenance completeness
        var firstClipId = allIds[0];
        var prov = await _http.GetFromJsonAsync<JsonObject>($"/api/clips/{firstClipId}/provenance");
        prov!["templateKey"]!.GetValue<string>().ShouldBe("mock-t2v");
        prov["resolvedWorkflow"].ShouldNotBeNull();
        prov["metrics"]!["promptId"].ShouldNotBeNull();

        // Rerun with new seed -> ParentClipId set, different seed
        var rerunResp = await _http.PostAsJsonAsync($"/api/clips/{firstClipId}/rerun", new { seed = "new" });
        rerunResp.StatusCode.ShouldBe(HttpStatusCode.Created);
        var rerunJobId = Guid.Parse((await rerunResp.Content.ReadFromJsonAsync<JsonObject>())!["id"]!.GetValue<string>());

        var rerunDeadline = DateTimeOffset.UtcNow.AddSeconds(15);
        while (DateTimeOffset.UtcNow < rerunDeadline)
        {
            var j = await _http.GetFromJsonAsync<JsonObject>($"/api/jobs/{rerunJobId}");
            if (j!["state"]!.GetValue<string>() == "Completed") break;
            await Task.Delay(80);
        }

        var detail = await _http.GetFromJsonAsync<JsonObject>($"/api/clips/{firstClipId}");
        detail!["children"]!.AsArray().Count.ShouldBe(1);

        // Extract frame -> Image asset with DerivedFromClipId
        var extractResp = await _http.PostAsJsonAsync($"/api/clips/{firstClipId}/extract-frame", new { atMs = 500 });
        extractResp.StatusCode.ShouldBe(HttpStatusCode.Created);
        var extracted = await extractResp.Content.ReadFromJsonAsync<JsonObject>();
        extracted!["mediaType"]!.GetValue<string>().ShouldBe("Image");
        extracted["derivedFromClipId"]!.GetValue<string>().ShouldBe(firstClipId.ToString());
        extracted["width"]!.GetValue<int>().ShouldBe(272);
        extracted["height"]!.GetValue<int>().ShouldBe(480);

        // Soft delete
        (await _http.DeleteAsync($"/api/clips/{allIds[2]}")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await _http.GetAsync($"/api/clips/{allIds[2]}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task E4_BatchPatch_Status_SceneBoard_And_Ordered_AutoNumbering_Works()
    {
        var ct = TestContext.Current.CancellationToken;
        var tplResp = await _http.PostAsJsonAsync("/api/templates/import", new
        {
            workflowJson = LoadFixture("mock_t2v.api.json"),
            descriptorJson = LoadFixture("mock_t2v.descriptor.json"),
            activate = true
        }, ct);
        tplResp.EnsureSuccessStatusCode();
        var tplId = Guid.Parse((await tplResp.Content.ReadFromJsonAsync<JsonObject>(ct))!["id"]!.GetValue<string>());

        var sbResp = await _http.PostAsJsonAsync("/api/scene-boards", new
        {
            sceneNumber = "SC14",
            title = "Batch Triage Test",
            defaultOutputProfile = "9:16"
        }, ct);
        sbResp.EnsureSuccessStatusCode();
        var sbId = Guid.Parse((await sbResp.Content.ReadFromJsonAsync<JsonObject>(ct))!["id"]!.GetValue<string>());

        var batchResp = await _http.PostAsJsonAsync("/api/batches", new
        {
            templateId = tplId,
            mode = "cartesian",
            @base = new { steps = 4 },
            axes = new { prompt = new[] { "shot alpha", "shot beta", "shot gamma" }, seed = new { @fixed = new[] { 21L } } }
        }, ct);
        batchResp.EnsureSuccessStatusCode();
        var batchId = Guid.Parse((await batchResp.Content.ReadFromJsonAsync<JsonObject>(ct))!["id"]!.GetValue<string>());

        var deadline = DateTimeOffset.UtcNow.AddSeconds(25);
        while (DateTimeOffset.UtcNow < deadline)
        {
            var b = await _http.GetFromJsonAsync<JsonObject>($"/api/batches/{batchId}", ct);
            if ((b!["counts"]?["Completed"]?.GetValue<int>() ?? 0) == 3) break;
            await Task.Delay(100, ct);
        }

        var list = await _http.GetFromJsonAsync<JsonObject>("/api/clips?limit=10", ct);
        var orderedIds = list!["items"]!.AsArray()
            .Take(3)
            .Select(x => Guid.Parse(x!["id"]!.GetValue<string>()))
            .Reverse()
            .ToArray();

        var patchReq = new HttpRequestMessage(HttpMethod.Patch, "/api/clips/batch")
        {
            Content = JsonContent.Create(new
            {
                ids = orderedIds,
                status = "Approved",
                sceneBoardId = sbId,
                autoNumberPrefix = "SC14",
                autoNumberStart = 10,
                autoNumberStep = 10,
                addTag = "dailies-select"
            })
        };
        var patchResp = await _http.SendAsync(patchReq, ct);
        patchResp.EnsureSuccessStatusCode();
        var patchBody = await patchResp.Content.ReadFromJsonAsync<JsonObject>(ct);
        patchBody!["updated"]!.GetValue<int>().ShouldBe(3);

        for (var i = 0; i < orderedIds.Length; i++)
        {
            var c = (await _http.GetFromJsonAsync<JsonObject>($"/api/clips/{orderedIds[i]}", ct))!["clip"]!.AsObject();
            c["status"]!.GetValue<string>().ShouldBe("Approved");
            c["sceneBoardId"]!.GetValue<string>().ShouldBe(sbId.ToString());
            c["shotCode"]!.GetValue<string>().ShouldBe($"SC14_{(10 + i * 10):D3}");
            c["tags"]!.AsArray().Select(t => t!.GetValue<string>()).ShouldContain("dailies-select");
        }
    }

    [Fact]
    public async Task L1_CaptureAssetFrame_VideoReturns201_ClampsEof_AndRejectsNonVideo()
    {
        var ct = TestContext.Current.CancellationToken;
        var mp4Path = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "fixtures", "sample.mp4"));
        if (!File.Exists(mp4Path))
            mp4Path = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "tests", "fixtures", "sample.mp4"));
        File.Exists(mp4Path).ShouldBeTrue();

        // 1. Upload video asset
        using var form = new MultipartFormDataContent();
        await using var fs = File.OpenRead(mp4Path);
        var fileContent = new StreamContent(fs);
        fileContent.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("video/mp4");
        form.Add(fileContent, "file", "sc04_take2.mp4");

        var uploadResp = await _http.PostAsync("/api/assets", form, ct);
        uploadResp.StatusCode.ShouldBe(HttpStatusCode.Created);
        var videoAsset = await uploadResp.Content.ReadFromJsonAsync<JsonObject>(ct);
        var videoId = Guid.Parse(videoAsset!["id"]!.GetValue<string>());
        var durationMs = videoAsset["durationMs"]?.GetValue<int?>() ?? 1000;

        // 2. Capture frame at valid timestamp -> 201 Created
        var capResp = await _http.PostAsJsonAsync($"/api/assets/{videoId}/capture-frame", new { atMs = 200 }, ct);
        capResp.StatusCode.ShouldBe(HttpStatusCode.Created);
        var captured = await capResp.Content.ReadFromJsonAsync<JsonObject>(ct);
        captured!["mediaType"]!.GetValue<string>().ShouldBe("Image");
        captured["origin"]!.GetValue<string>().ShouldBe("ExtractedFromAsset");
        captured["derivedFromAssetId"]!.GetValue<string>().ShouldBe(videoId.ToString());
        captured["derivedAtMs"]!.GetValue<int>().ShouldBe(200);
        captured["originalFileName"]!.GetValue<string>().ShouldStartWith("sc04_take2_frame_");
        captured["tags"]!.AsArray().Select(t => t!.GetValue<string>()).ShouldContain("frame-capture");

        var capturedId = Guid.Parse(captured["id"]!.GetValue<string>());

        // 3. Repeat capture at exact same timestamp -> idempotent SHA-256 dedup (no 500)
        var dupResp = await _http.PostAsJsonAsync($"/api/assets/{videoId}/capture-frame", new { atMs = 200 }, ct);
        dupResp.StatusCode.ShouldBe(HttpStatusCode.Created);
        var dup = await dupResp.Content.ReadFromJsonAsync<JsonObject>(ct);
        Guid.Parse(dup!["id"]!.GetValue<string>()).ShouldBe(capturedId);

        // 4. Capture past EOF -> clamps cleanly to <= durationMs - 120
        var eofResp = await _http.PostAsJsonAsync($"/api/assets/{videoId}/capture-frame", new { atMs = durationMs + 5000 }, ct);
        eofResp.StatusCode.ShouldBe(HttpStatusCode.Created);
        var eofCap = await eofResp.Content.ReadFromJsonAsync<JsonObject>(ct);
        eofCap!["derivedAtMs"]!.GetValue<int>().ShouldBeLessThanOrEqualTo(Math.Max(0, durationMs - 120));

        // 5. Capture on non-video (the captured PNG image) -> 400 BadRequest
        var badResp = await _http.PostAsJsonAsync($"/api/assets/{capturedId}/capture-frame", new { atMs = 0 }, ct);
        badResp.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }
}
