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
public sealed class PresetsIntegrationTests : IAsyncLifetime
{
    private string _tempRoot = null!;
    private MockComfyServerHandle? _mock;
    private WebApplicationFactory<ComfyOrchestrator.Api.ApiEntryPoint> _factory = null!;
    private HttpClient _http = null!;

    public async ValueTask InitializeAsync()
    {
        _mock = await MockComfyServerHandle.StartAsync();
        _tempRoot = Path.Combine(Path.GetTempPath(), $"comfy_orch_m2_{Guid.NewGuid():N}");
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
    public async Task M2_BuiltInFilmPresetsSeeded_CrudAndImportExport_AndBatchMetadataPropagation()
    {
        // 1. Built-in presets seeded
        var all = await _http.GetFromJsonAsync<JsonArray>("/api/presets");
        all!.Count.ShouldBeGreaterThanOrEqualTo(17);

        var lighting = await _http.GetFromJsonAsync<JsonArray>("/api/presets?category=LightingStock");
        lighting!.Count.ShouldBeGreaterThanOrEqualTo(5);

        // Invalid category -> 400 BadRequest
        var badCat = await _http.GetAsync("/api/presets?category=BogusCategory");
        badCat.StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        // Built-in delete -> 400 BadRequest
        var builtInId = all[0]!["id"]!.GetValue<string>();
        var delBuiltIn = await _http.DeleteAsync($"/api/presets/{builtInId}");
        delBuiltIn.StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        // 2. Create custom preset, export, import upsert, delete
        var createRes = await _http.PostAsJsonAsync("/api/presets", new
        {
            category = "LightingStock",
            label = "Neon Rain Wetdown",
            promptFragment = "wet neon asphalt reflections, cyan magenta rim light",
            cameraMetaJson = """{"lut":"noir-neon"}"""
        });
        createRes.StatusCode.ShouldBe(HttpStatusCode.Created);
        var created = await createRes.Content.ReadFromJsonAsync<JsonObject>();
        var customId = created!["id"]!.GetValue<string>();

        var exportObj = await _http.GetFromJsonAsync<JsonObject>("/api/presets/export");
        exportObj!["packVersion"]!.GetValue<int>().ShouldBe(1);

        var importRes = await _http.PostAsJsonAsync("/api/presets/import", new
        {
            presets = new[]
            {
                new { category = "LightingStock", key = "neon-rain-wetdown", label = "Neon Rain Wetdown v2", promptFragment = "updated wet neon" },
                new { category = "Custom", key = "smoke-haze", label = "Volumetric Haze", promptFragment = "dense volumetric stage haze" }
            }
        });
        importRes.StatusCode.ShouldBe(HttpStatusCode.OK);
        var importJson = await importRes.Content.ReadFromJsonAsync<JsonObject>();
        importJson!["createdCount"]!.GetValue<int>().ShouldBe(1);
        importJson["updatedCount"]!.GetValue<int>().ShouldBe(1);

        var delCustom = await _http.DeleteAsync($"/api/presets/{customId}");
        delCustom.StatusCode.ShouldBe(HttpStatusCode.NoContent);

        // 3. Batch with presetKeys & cameraMetaJson propagates to ingested OutputClip
        var fixturesDir = FindFixturesDir();
        var tplRes = await _http.PostAsJsonAsync("/api/templates/import", new
        {
            workflowJson = await File.ReadAllTextAsync(Path.Combine(fixturesDir, "mock_t2v.api.json")),
            descriptorJson = await File.ReadAllTextAsync(Path.Combine(fixturesDir, "mock_t2v.descriptor.json")),
            activate = true
        });
        tplRes.StatusCode.ShouldBe(HttpStatusCode.Created);
        var tplId = Guid.Parse((await tplRes.Content.ReadFromJsonAsync<JsonObject>())!["id"]!.GetValue<string>());

        var batchRes = await _http.PostAsJsonAsync("/api/batches", new
        {
            templateId = tplId,
            mode = "cartesian",
            @base = new { steps = 3 },
            axes = new { prompt = new[] { "noir alley chiaroscuro" }, seed = new { @fixed = new[] { 42 } } },
            presetKeys = new[] { "establishing-wide", "chiaroscuro" },
            cameraMetaJson = """{"lensMm":21}"""
        });
        batchRes.StatusCode.ShouldBe(HttpStatusCode.Created);
        var batchId = (await batchRes.Content.ReadFromJsonAsync<JsonObject>())!["id"]!.GetValue<string>();

        for (var i = 0; i < 60; i++)
        {
            var b = await _http.GetFromJsonAsync<JsonObject>($"/api/batches/{batchId}");
            if (b?["counts"]?["Completed"]?.GetValue<int>() == 1)
                break;
            await Task.Delay(150);
        }

        var clips = await _http.GetFromJsonAsync<JsonObject>("/api/clips");
        var clip = clips!["items"]!.AsArray()[0]!.AsObject();
        clip["presetKeys"]!.AsArray().Select(x => x!.GetValue<string>()).ShouldBe(["establishing-wide", "chiaroscuro"]);
        clip["cameraMetaJson"]!.GetValue<string>().ShouldBe("""{"lensMm":21}""");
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
