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
public sealed class SceneBoardsIntegrationTests : IAsyncLifetime
{
    private static readonly byte[] TinyPng = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=");

    private string _tempRoot = null!;
    private MockComfyServerHandle? _mock;
    private WebApplicationFactory<ComfyOrchestrator.Api.ApiEntryPoint> _factory = null!;
    private HttpClient _http = null!;

    public async ValueTask InitializeAsync()
    {
        _mock = await MockComfyServerHandle.StartAsync();
        _tempRoot = Path.Combine(Path.GetTempPath(), $"comfy_orch_m3_{Guid.NewGuid():N}");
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
        if (Directory.Exists(_tempRoot))
            Directory.Delete(_tempRoot, recursive: true);
        if (_mock is not null)
            await _mock.DisposeAsync();
    }

    [Fact]
    public async Task M3_SceneBoard_LookbookReferenceAutoBinding_And_ProvenancePropagation()
    {
        var fixturesDir = FindFixturesDir();
        var t2vTpl = await (await _http.PostAsJsonAsync("/api/templates/import", new
        {
            workflowJson = await File.ReadAllTextAsync(Path.Combine(fixturesDir, "mock_t2v.api.json")),
            descriptorJson = await File.ReadAllTextAsync(Path.Combine(fixturesDir, "mock_t2v.descriptor.json")),
            activate = true
        })).Content.ReadFromJsonAsync<JsonObject>();
        var i2vTpl = await (await _http.PostAsJsonAsync("/api/templates/import", new
        {
            workflowJson = await File.ReadAllTextAsync(Path.Combine(fixturesDir, "mock_i2v.api.json")),
            descriptorJson = await File.ReadAllTextAsync(Path.Combine(fixturesDir, "mock_i2v.descriptor.json")),
            activate = true
        })).Content.ReadFromJsonAsync<JsonObject>();

        // 1. Create SceneBoard
        var sbRes = await _http.PostAsJsonAsync("/api/scene-boards", new
        {
            title = "Neon Alley Rain",
            sceneNumber = "SC04",
            timeOfDay = "Night",
            defaultOutputProfile = "2.39:1",
            synopsis = "Detective inspects neon reflection"
        });
        sbRes.StatusCode.ShouldBe(HttpStatusCode.Created);
        var sbJson = await sbRes.Content.ReadFromJsonAsync<JsonObject>();
        var sbId = sbJson!["id"]!.GetValue<string>();

        // 2. Upload reference still tagged to SceneBoard
        using var form = new MultipartFormDataContent();
        var fileContent = new ByteArrayContent(TinyPng);
        fileContent.Headers.ContentType = MediaTypeHeaderValue.Parse("image/png");
        form.Add(fileContent, "file", "mara_ref.png");
        form.Add(new StringContent(sbId), "sceneBoardId");
        var assetRes = await _http.PostAsync("/api/assets", form);
        assetRes.StatusCode.ShouldBe(HttpStatusCode.Created);
        var assetId = (await assetRes.Content.ReadFromJsonAsync<JsonObject>())!["id"]!.GetValue<string>();

        // Invalid LookbookKind -> 400 BadRequest
        var badLb = await _http.PostAsJsonAsync($"/api/scene-boards/{sbId}/lookbooks", new
        {
            kind = "InvalidKind",
            name = "Test",
            promptAnchorText = "anchor"
        });
        badLb.StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        // 3. Create LookbookSubject with PrimaryReferenceAssetId
        var lbRes = await _http.PostAsJsonAsync($"/api/scene-boards/{sbId}/lookbooks", new
        {
            kind = "Character",
            name = "Detective Mara",
            promptAnchorText = "woman in dark wet trenchcoat, silver bob haircut",
            primaryReferenceAssetId = assetId
        });
        lbRes.StatusCode.ShouldBe(HttpStatusCode.Created);
        var lbId = (await lbRes.Content.ReadFromJsonAsync<JsonObject>())!["id"]!.GetValue<string>();

        // 4. Enqueue exploration with Lookbook ref auto-binding to I2V template + film presets
        var expRes = await _http.PostAsJsonAsync($"/api/scene-boards/{sbId}/enqueue-exploration", new
        {
            workflowTemplateId = Guid.Parse(t2vTpl!["id"]!.GetValue<string>()),
            i2vTemplateId = Guid.Parse(i2vTpl!["id"]!.GetValue<string>()),
            lookbookSubjectId = Guid.Parse(lbId),
            shotCode = "SC04_020A",
            prompts = new[] { "turns slowly toward flickering neon sign" },
            presetKeys = new[] { "anamorphic-cu", "chiaroscuro" },
            seedsPerPrompt = 1,
            useLookbookReference = true
        });
        expRes.StatusCode.ShouldBe(HttpStatusCode.OK);
        var expJson = await expRes.Content.ReadFromJsonAsync<JsonObject>();
        expJson!["enqueuedCount"]!.GetValue<int>().ShouldBe(1);
        expJson["i2vCount"]!.GetValue<int>().ShouldBe(1);
        var jobId = expJson["jobIds"]!.AsArray()[0]!.GetValue<string>();

        // Wait for completion
        for (var i = 0; i < 60; i++)
        {
            var j = await _http.GetFromJsonAsync<JsonObject>($"/api/jobs/{jobId}");
            if (j?["state"]?.GetValue<string>() == "Completed")
                break;
            await Task.Delay(150);
        }

        // 5. Verify OutputClip carries SceneBoardId, LookbookSubjectId, ShotCode, PresetKeys & combined prompt
        var clips = await _http.GetFromJsonAsync<JsonObject>($"/api/clips?sceneBoardId={sbId}");
        var items = clips!["items"]!.AsArray();
        items.Count.ShouldBe(1);
        var clip = items[0]!.AsObject();
        clip["sceneBoardId"]!.GetValue<string>().ShouldBe(sbId);
        clip["lookbookSubjectId"]!.GetValue<string>().ShouldBe(lbId);
        clip["shotCode"]!.GetValue<string>().ShouldBe("SC04_020A");
        clip["prompt"]!.GetValue<string>().ShouldContain("woman in dark wet trenchcoat");
        clip["prompt"]!.GetValue<string>().ShouldContain("high-contrast chiaroscuro");
        clip["presetKeys"]!.AsArray().Select(x => x!.GetValue<string>()).ShouldContain("chiaroscuro");

        // 6. Verify SceneBoard detail aggregates lookbooks, assets, and clips
        var detail = await _http.GetFromJsonAsync<JsonObject>($"/api/scene-boards/{sbId}");
        detail!["board"]!["totalClips"]!.GetValue<int>().ShouldBe(1);
        detail["board"]!["lookbookCount"]!.GetValue<int>().ShouldBe(1);
        detail["lookbooks"]!.AsArray().Count.ShouldBe(1);
        detail["clips"]!.AsArray().Count.ShouldBe(1);
    }

    [Fact]
    public async Task E3_MultiBeat_AutoIncrement_MultiLookbook_And_ImportExternalTake_Work()
    {
        var fixturesDir = FindFixturesDir();
        var t2vTpl = await (await _http.PostAsJsonAsync("/api/templates/import", new
        {
            workflowJson = await File.ReadAllTextAsync(Path.Combine(fixturesDir, "mock_t2v.api.json")),
            descriptorJson = await File.ReadAllTextAsync(Path.Combine(fixturesDir, "mock_t2v.descriptor.json")),
            activate = true
        })).Content.ReadFromJsonAsync<JsonObject>();

        var sb = await (await _http.PostAsJsonAsync("/api/scene-boards", new
        {
            title = "Beat Sheet Scene",
            sceneNumber = "SC07",
            defaultOutputProfile = "9:16"
        })).Content.ReadFromJsonAsync<JsonObject>();
        var sbId = sb!["id"]!.GetValue<string>();

        var lbChar = await (await _http.PostAsJsonAsync($"/api/scene-boards/{sbId}/lookbooks", new
        {
            kind = "Character",
            name = "Mara",
            promptAnchorText = "mara-trenchcoat-anchor"
        })).Content.ReadFromJsonAsync<JsonObject>();
        var lbLoc = await (await _http.PostAsJsonAsync($"/api/scene-boards/{sbId}/lookbooks", new
        {
            kind = "Location",
            name = "Diner",
            promptAnchorText = "chrome-diner-anchor"
        })).Content.ReadFromJsonAsync<JsonObject>();

        var lbCharId = Guid.Parse(lbChar!["id"]!.GetValue<string>());
        var lbLocId = Guid.Parse(lbLoc!["id"]!.GetValue<string>());

        // 1. Enqueue 2 structured beats with auto-incremented shot codes & multi-lookbook binding on Beat 1
        var enqRes = await _http.PostAsJsonAsync($"/api/scene-boards/{sbId}/enqueue-exploration", new
        {
            workflowTemplateId = Guid.Parse(t2vTpl!["id"]!.GetValue<string>()),
            autoIncrementShotCodes = true,
            startShotNumber = 10,
            shotStep = 10,
            beats = new object[]
            {
                new { shotCode = (string?)null, prompt = "arrives outside", lookbookSubjectIds = new[] { lbCharId, lbLocId }, presetKeys = new[] { "sodium-night" } },
                new { shotCode = (string?)null, prompt = "enters booth", lookbookSubjectIds = new[] { lbCharId }, presetKeys = new[] { "anamorphic-cu" } }
            }
        });
        enqRes.StatusCode.ShouldBe(HttpStatusCode.OK);
        var enqJson = await enqRes.Content.ReadFromJsonAsync<JsonObject>();
        enqJson!["enqueuedCount"]!.GetValue<int>().ShouldBe(2);

        foreach (var jNode in enqJson["jobIds"]!.AsArray())
        {
            var jid = jNode!.GetValue<string>();
            for (var i = 0; i < 60; i++)
            {
                var j = await _http.GetFromJsonAsync<JsonObject>($"/api/jobs/{jid}");
                if (j?["state"]?.GetValue<string>() == "Completed") break;
                await Task.Delay(100);
            }
        }

        // 2. Import an external MP4 take directly onto SC07_030
        var sampleMp4Path = Path.GetFullPath(Path.Combine(fixturesDir, "..", "sample.mp4"));
        using var mp4Form = new MultipartFormDataContent();
        var mp4Bytes = await File.ReadAllBytesAsync(sampleMp4Path);
        var mp4Content = new ByteArrayContent(mp4Bytes);
        mp4Content.Headers.ContentType = MediaTypeHeaderValue.Parse("video/mp4");
        mp4Form.Add(mp4Content, "file", "external_broll.mp4");
        mp4Form.Add(new StringContent("SC07_030"), "shotCode");
        mp4Form.Add(new StringContent("Approved"), "status");
        mp4Form.Add(new StringContent("Live-action rain B-roll"), "prompt");

        var impRes = await _http.PostAsync($"/api/scene-boards/{sbId}/import-take", mp4Form);
        impRes.StatusCode.ShouldBe(HttpStatusCode.Created);
        var impClip = await impRes.Content.ReadFromJsonAsync<JsonObject>();
        impClip!["shotCode"]!.GetValue<string>().ShouldBe("SC07_030");
        impClip["mediaType"]!.GetValue<string>().ShouldBe("Video");
        impClip["width"]!.GetValue<int>().ShouldBeGreaterThan(0);

        // Provenance endpoint works cleanly on imported external take
        var provRes = await _http.GetAsync($"/api/clips/{impClip["id"]!.GetValue<string>()}/provenance");
        provRes.StatusCode.ShouldBe(HttpStatusCode.OK);

        // Guard: __external-import system template MUST NOT leak into GET /api/templates (even with includeInactive=true)
        var allTpls = await _http.GetFromJsonAsync<JsonArray>("/api/templates?includeInactive=true");
        allTpls!.Any(t => t!["key"]!.GetValue<string>() == "__external-import").ShouldBeFalse();

        // Verify all 3 shots (SC07_010, SC07_020, SC07_030) and multi-lookbook anchors
        var detail = await _http.GetFromJsonAsync<JsonObject>($"/api/scene-boards/{sbId}");
        var clips = detail!["clips"]!.AsArray();
        clips.Count.ShouldBe(3);

        var beat1Clip = clips.Select(x => x!.AsObject()).First(c => c["shotCode"]!.GetValue<string>() == "SC07_010");
        beat1Clip["prompt"]!.GetValue<string>().ShouldContain("mara-trenchcoat-anchor");
        beat1Clip["prompt"]!.GetValue<string>().ShouldContain("chrome-diner-anchor");
        beat1Clip["lookbookSubjectIds"]!.AsArray().Count.ShouldBe(2);
    }

    private static string FindFixturesDir()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "tests", "fixtures", "workflows");
            if (Directory.Exists(candidate)) return candidate;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Could not locate tests/fixtures/workflows.");
    }
}
