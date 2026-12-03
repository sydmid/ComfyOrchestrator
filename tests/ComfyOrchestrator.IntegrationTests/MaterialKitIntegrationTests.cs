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
public sealed class MaterialKitIntegrationTests : IAsyncLifetime
{
    private MockComfyServerHandle _mock = null!;
    private string _tempRoot = null!;
    private WebApplicationFactory<ComfyOrchestrator.Api.ApiEntryPoint> _factory = null!;
    private HttpClient _http = null!;

    public async ValueTask InitializeAsync()
    {
        _mock = await MockComfyServerHandle.StartAsync();
        _tempRoot = Path.Combine(Path.GetTempPath(), $"comfy_orch_r1_{Guid.NewGuid():N}");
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
        await _mock.DisposeAsync();
    }

    [Fact]
    public async Task R1_MaterialKit_Crud_Coverage_And_EnqueueKit_Works()
    {
        // 1. Create MaterialKit
        var createRes = await _http.PostAsJsonAsync("/api/material-kits", new
        {
            nameEn = "Calacatta Gold Quartz",
            nameFa = "کوارتز کالاکاتا گلد",
            sellingPoints = new[] { "ضد خش و ضد لک", "مقاوم در برابر حرارت", "نصب بدون درز" },
            ctaTextFa = "برای استعلام قیمت پیام بدید"
        });
        createRes.StatusCode.ShouldBe(HttpStatusCode.Created);
        var kit = await createRes.Content.ReadFromJsonAsync<JsonObject>();
        var kitId = Guid.Parse(kit!["id"]!.GetValue<string>());
        kit["slug"]!.GetValue<string>().ShouldBe("calacatta-gold-quartz");
        kit["coveredArchetypes"]!.GetValue<int>().ShouldBe(0);

        // 2. Update MaterialKit
        var putRes = await _http.PutAsJsonAsync($"/api/material-kits/{kitId}", new
        {
            nameEn = "Calacatta Gold Pro",
            nameFa = "کوارتز کالاکاتا پرو",
            sellingPoints = new[] { "ضد خش و ضد لک", "رگه طبیعی ایتالیایی" },
            ctaTextFa = "دایرکت بدید",
            defaultAspectRatio = "9:16"
        });
        putRes.StatusCode.ShouldBe(HttpStatusCode.OK);
        var updated = await putRes.Content.ReadFromJsonAsync<JsonObject>();
        updated!["nameEn"]!.GetValue<string>().ShouldBe("Calacatta Gold Pro");

        // 3. Upload an asset linked to this MaterialKit & HookMacro
        var pngBytes = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=");
        using var form = new MultipartFormDataContent();
        var fileContent = new ByteArrayContent(pngBytes);
        fileContent.Headers.ContentType = MediaTypeHeaderValue.Parse("image/png");
        form.Add(fileContent, "file", "swatch.png");
        form.Add(new StringContent(kitId.ToString()), "materialKitId");
        form.Add(new StringContent("HookMacro"), "suggestedArchetype");

        var assetRes = await _http.PostAsync("/api/assets", form);
        assetRes.StatusCode.ShouldBe(HttpStatusCode.Created);
        var assetJson = await assetRes.Content.ReadFromJsonAsync<JsonObject>();
        assetJson!["materialKitId"]!.GetValue<string>().ShouldBe(kitId.ToString());
        assetJson["suggestedArchetype"]!.GetValue<string>().ShouldBe("HookMacro");

        // 4. Import mock I2V template & enqueue-kit
        var fixturesDir = FindFixturesDir();
        var wf = await File.ReadAllTextAsync(Path.Combine(fixturesDir, "mock_i2v.api.json"));
        var desc = await File.ReadAllTextAsync(Path.Combine(fixturesDir, "mock_i2v.descriptor.json"));
        var tplRes = await _http.PostAsJsonAsync("/api/templates/import", new
        {
            workflowJson = wf,
            descriptorJson = desc,
            activate = true
        });
        tplRes.EnsureSuccessStatusCode();
        var tpl = await tplRes.Content.ReadFromJsonAsync<JsonObject>();
        var tplId = Guid.Parse(tpl!["id"]!.GetValue<string>());

        var enqRes = await _http.PostAsJsonAsync($"/api/material-kits/{kitId}/enqueue-kit", new
        {
            workflowTemplateId = tplId,
            seedsPerArchetype = 1,
            onlyMissingArchetypes = true
        });
        enqRes.StatusCode.ShouldBe(HttpStatusCode.OK);
        var enqJson = await enqRes.Content.ReadFromJsonAsync<JsonObject>();
        enqJson!["enqueuedCount"]!.GetValue<int>().ShouldBe(6);

        // 5. Wait for all 6 jobs to complete & verify coverage + clip filtering
        for (var i = 0; i < 120; i++)
        {
            var detail = await _http.GetFromJsonAsync<JsonObject>($"/api/material-kits/{kitId}");
            if (detail!["kit"]!["coveredArchetypes"]!.GetValue<int>() == 6)
                break;
            await Task.Delay(150);
        }

        var list = await _http.GetFromJsonAsync<JsonArray>("/api/material-kits");
        var kitRow = list!.First(x => x!["id"]!.GetValue<string>() == kitId.ToString())!.AsObject();
        kitRow["coveredArchetypes"]!.GetValue<int>().ShouldBe(6);
        kitRow["totalClips"]!.GetValue<int>().ShouldBe(6);

        var filteredClips = await _http.GetFromJsonAsync<JsonObject>($"/api/clips?materialKitId={kitId}&shotArchetype=HookMacro");
        filteredClips!["items"]!.AsArray().Count.ShouldBe(1);

        // 6. Enqueue again with onlyMissingArchetypes = true -> should enqueue 0
        var enqAgain = await _http.PostAsJsonAsync($"/api/material-kits/{kitId}/enqueue-kit", new
        {
            workflowTemplateId = tplId,
            seedsPerArchetype = 1,
            onlyMissingArchetypes = true
        });
        var enqAgainJson = await enqAgain.Content.ReadFromJsonAsync<JsonObject>();
        enqAgainJson!["enqueuedCount"]!.GetValue<int>().ShouldBe(0);

        // 6b. Regression: POST /api/jobs accepts string ShotArchetype ("HookMacro")
        var singleJobRes = await _http.PostAsJsonAsync("/api/jobs", new
        {
            templateId = tplId,
            @params = new { prompt = "single hook test", seed = 777, steps = 6 },
            assets = new Dictionary<string, string[]> { ["start_image"] = [assetJson["id"]!.GetValue<string>()] },
            materialKitId = kitId,
            shotArchetype = "HookMacro",
            visualCueSummary = "Single hook cue"
        });
        singleJobRes.StatusCode.ShouldBe(HttpStatusCode.Created);

        // 7. Delete kit -> returns 204
        var delRes = await _http.DeleteAsync($"/api/material-kits/{kitId}");
        delRes.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task U2_Smart_I2V_AutoBinding_Binds_Matched_Photos_And_Falls_Back_To_T2V()
    {
        var kitRes = await _http.PostAsJsonAsync("/api/material-kits", new
        {
            nameEn = "Smart I2V Stone",
            nameFa = "سنگ هوشمند",
            preferredRecipeId = "discovery"
        });
        kitRes.StatusCode.ShouldBe(HttpStatusCode.Created);
        var kitId = Guid.Parse((await kitRes.Content.ReadFromJsonAsync<JsonObject>())!["id"]!.GetValue<string>());

        var png1 = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=");
        var png2 = png1.Concat(new byte[] { 42 }).ToArray();

        Guid hookAssetId;
        Guid swatchAssetId;
        using (var f1 = new MultipartFormDataContent())
        {
            var c1 = new ByteArrayContent(png1);
            c1.Headers.ContentType = MediaTypeHeaderValue.Parse("image/png");
            f1.Add(c1, "file", "hook.png");
            f1.Add(new StringContent(kitId.ToString()), "materialKitId");
            f1.Add(new StringContent("HookMacro"), "suggestedArchetype");
            var r1 = await _http.PostAsync("/api/assets", f1);
            r1.StatusCode.ShouldBe(HttpStatusCode.Created);
            hookAssetId = Guid.Parse((await r1.Content.ReadFromJsonAsync<JsonObject>())!["id"]!.GetValue<string>());
        }
        using (var f2 = new MultipartFormDataContent())
        {
            var c2 = new ByteArrayContent(png2);
            c2.Headers.ContentType = MediaTypeHeaderValue.Parse("image/png");
            f2.Add(c2, "file", "swatch.png");
            f2.Add(new StringContent(kitId.ToString()), "materialKitId");
            f2.Add(new StringContent("SwatchGrid"), "suggestedArchetype");
            var r2 = await _http.PostAsync("/api/assets", f2);
            r2.StatusCode.ShouldBe(HttpStatusCode.Created);
            swatchAssetId = Guid.Parse((await r2.Content.ReadFromJsonAsync<JsonObject>())!["id"]!.GetValue<string>());
        }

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

        var t2vId = Guid.Parse(t2vTpl!["id"]!.GetValue<string>());
        var i2vId = Guid.Parse(i2vTpl!["id"]!.GetValue<string>());

        await _http.PostAsync("/api/queue/pause", null);
        var enqRes = await _http.PostAsJsonAsync($"/api/material-kits/{kitId}/enqueue-kit", new
        {
            workflowTemplateId = t2vId,
            i2vTemplateId = i2vId,
            i2vFallbackToAnyKitImage = false,
            seedsPerArchetype = 1,
            onlyMissingArchetypes = true
        });
        enqRes.StatusCode.ShouldBe(HttpStatusCode.OK);
        var enqJson = await enqRes.Content.ReadFromJsonAsync<JsonObject>();
        enqJson!["enqueuedCount"]!.GetValue<int>().ShouldBe(6);
        enqJson["i2vCount"]!.GetValue<int>().ShouldBe(2);
        enqJson["t2vCount"]!.GetValue<int>().ShouldBe(4);

        var queue = await _http.GetFromJsonAsync<JsonObject>("/api/queue");
        var items = queue!["items"]!.AsArray();
        var i2vJobs = items.Where(x => x!["templateId"]!.GetValue<string>() == i2vId.ToString()).ToList();
        var t2vJobs = items.Where(x => x!["templateId"]!.GetValue<string>() == t2vId.ToString()).ToList();
        i2vJobs.Count.ShouldBe(2);
        t2vJobs.Count.ShouldBe(4);

        var boundAssetIds = i2vJobs
            .SelectMany(j => j!["assets"]!.AsArray())
            .Select(a => Guid.Parse(a!["assetId"]!.GetValue<string>()))
            .ToHashSet();
        boundAssetIds.ShouldBe([hookAssetId, swatchAssetId]);

        foreach (var j in i2vJobs)
            j!["prompt"]!.GetValue<string>().ShouldStartWith("Preserve the exact material texture, color, and pattern from the input reference image");
    }

    private static string FindFixturesDir()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "tests", "fixtures", "workflows");
            if (Directory.Exists(candidate))
                return candidate;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Could not locate tests/fixtures/workflows.");
    }
}
