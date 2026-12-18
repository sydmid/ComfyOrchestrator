using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using ComfyOrchestrator.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace ComfyOrchestrator.IntegrationTests;

[Trait("Category", "Integration")]
public sealed class TaxonomyIntegrationTests : IAsyncLifetime
{
    private string _tempRoot = null!;
    private MockComfyServerHandle? _mock;
    private WebApplicationFactory<ComfyOrchestrator.Api.ApiEntryPoint> _factory = null!;
    private HttpClient _http = null!;

    public async ValueTask InitializeAsync()
    {
        _mock = await MockComfyServerHandle.StartAsync();
        _tempRoot = Path.Combine(Path.GetTempPath(), $"comfy_orch_tax_{Guid.NewGuid():N}");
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
    }

    public async ValueTask DisposeAsync()
    {
        _http.Dispose();
        await _factory.DisposeAsync();
        if (_mock is not null) await _mock.DisposeAsync();
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_tempRoot))
        {
            try { Directory.Delete(_tempRoot, recursive: true); } catch { /* best-effort Windows handle release */ }
        }
    }

    [Fact]
    public async Task Dynamic_Taxonomy_Crud_SystemProtection_SeedDefaults_And_CustomArchetype_Enqueue_Work()
    {
        // 1. All 28 seeded defaults exist on startup
        var all = await _http.GetFromJsonAsync<JsonArray>("/api/taxonomies");
        all!.Count.ShouldBe(28);

        var archetypes = await _http.GetFromJsonAsync<JsonArray>("/api/taxonomies/shot-archetype");
        archetypes!.Count.ShouldBe(12);

        // 2. System items cannot be hard-deleted, but can be deactivated
        var firstSystem = archetypes[0]!.AsObject();
        var sysId = Guid.Parse(firstSystem["id"]!.GetValue<string>());
        var delSysRes = await _http.DeleteAsync($"/api/taxonomies/shot-archetype/{sysId}");
        delSysRes.StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        // 3. Create 13th custom ShotArchetype ("NightGlow")
        var createRes = await _http.PostAsJsonAsync("/api/taxonomies/shot-archetype", new
        {
            code = "NightGlow",
            displayNameEn = "13. Night Glow",
            displayNameFa = "نورپردازی شب",
            shortLabel = "Night",
            badgeColor = "#6366f1",
            sortOrder = 130,
            metadata = new
            {
                promptTemplate = "Photorealistic vertical 9:16 night architectural glow on {name}, {cue}",
                visualCueTemplate = "Night architectural glow showcase of {name}",
                semanticClaimSlot = "Luxury"
            }
        });
        createRes.StatusCode.ShouldBe(HttpStatusCode.Created);
        var createdObj = await createRes.Content.ReadFromJsonAsync<JsonObject>();
        var customId = Guid.Parse(createdObj!["id"]!.GetValue<string>());
        createdObj["code"]!.GetValue<string>().ShouldBe("NightGlow");

        // 4. Create a MaterialKit + import mock_t2v template, then enqueue with custom "NightGlow" archetype
        var fixturesDir = FindFixturesDir();
        var tplRes = await _http.PostAsJsonAsync("/api/templates/import", new
        {
            workflowJson = await File.ReadAllTextAsync(Path.Combine(fixturesDir, "mock_t2v.api.json")),
            descriptorJson = await File.ReadAllTextAsync(Path.Combine(fixturesDir, "mock_t2v.descriptor.json")),
            activate = true
        });
        tplRes.StatusCode.ShouldBe(HttpStatusCode.Created);
        var tplId = Guid.Parse((await tplRes.Content.ReadFromJsonAsync<JsonObject>())!["id"]!.GetValue<string>());

        var kitRes = await _http.PostAsJsonAsync("/api/material-kits", new
        {
            nameEn = "Backlit Onyx",
            nameFa = "اونیکس نورگذر",
            category = "StoneAndMarble"
        });
        kitRes.StatusCode.ShouldBe(HttpStatusCode.Created);
        var kitId = Guid.Parse((await kitRes.Content.ReadFromJsonAsync<JsonObject>())!["id"]!.GetValue<string>());

        var enqueueRes = await _http.PostAsJsonAsync($"/api/material-kits/{kitId}/enqueue-kit", new
        {
            workflowTemplateId = tplId,
            archetypes = new[] { "NightGlow" },
            seedsPerArchetype = 1
        });
        enqueueRes.StatusCode.ShouldBe(HttpStatusCode.OK);
        var enqueueBody = await enqueueRes.Content.ReadFromJsonAsync<JsonObject>();
        enqueueBody!["enqueuedCount"]!.GetValue<int>().ShouldBe(1);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StudioDbContext>();
            var job = await db.Jobs.AsNoTracking().FirstAsync(j => j.MaterialKitId == kitId);
            job.ShotArchetype.ShouldBe("NightGlow");
            job.ParamsJson.ShouldContain("night architectural glow on Backlit Onyx");
            job.ParamsJson.ShouldContain("natural mineral veining");
        }

        // 5. Non-destructive seed-defaults + export/import + deactivate + delete custom
        var seedRes = await _http.PostAsync("/api/taxonomies/seed-defaults", null);
        seedRes.StatusCode.ShouldBe(HttpStatusCode.OK);
        var seedBody = await seedRes.Content.ReadFromJsonAsync<JsonObject>();
        seedBody!["addedCount"]!.GetValue<int>().ShouldBe(0);
        seedBody["existingCount"]!.GetValue<int>().ShouldBe(28);

        var patchActive = await _http.PatchAsJsonAsync($"/api/taxonomies/shot-archetype/{customId}/active", new { isActive = false });
        patchActive.StatusCode.ShouldBe(HttpStatusCode.OK);

        var activeList = await _http.GetFromJsonAsync<JsonArray>("/api/taxonomies/shot-archetype");
        activeList!.Count.ShouldBe(12);

        var fullList = await _http.GetFromJsonAsync<JsonArray>("/api/taxonomies/shot-archetype?includeInactive=true");
        fullList!.Count.ShouldBe(13);

        var delCustomRes = await _http.DeleteAsync($"/api/taxonomies/shot-archetype/{customId}");
        delCustomRes.StatusCode.ShouldBe(HttpStatusCode.NoContent);

        // 6. T4: Custom ShotArchetype + Custom ReelRecipe -> Auto-Draft selects custom archetype clip
        var arch2Res = await _http.PostAsJsonAsync("/api/taxonomies/shot-archetype", new
        {
            code = "TwilightFacade",
            displayNameEn = "14. Twilight Facade",
            shortLabel = "Twilight",
            metadata = new
            {
                promptTemplate = "Twilight architectural exterior of {name}, {cue}",
                visualCueTemplate = "Twilight exterior of {name}",
                semanticClaimSlot = "Luxury"
            }
        });
        arch2Res.StatusCode.ShouldBe(HttpStatusCode.Created);

        var recipeRes = await _http.PostAsJsonAsync("/api/reels/recipes", new
        {
            slug = "twilight-loop",
            name = "Twilight Loop",
            steps = new[] { new { archetype = "TwilightFacade", durationSec = 2.5 } }
        });
        recipeRes.StatusCode.ShouldBe(HttpStatusCode.Created);

        // Seed a completed clip tagged TwilightFacade for kitId
        using (var scope2 = _factory.Services.CreateScope())
        {
            var db2 = scope2.ServiceProvider.GetRequiredService<StudioDbContext>();
            var now2 = DateTimeOffset.UtcNow;
            var j2 = new ComfyOrchestrator.Domain.Entities.Job
            {
                Id = Guid.CreateVersion7(),
                ProjectId = ComfyOrchestrator.Infrastructure.Storage.StorageInitializer.DefaultProjectId,
                TemplateId = tplId,
                State = ComfyOrchestrator.Domain.Enums.JobState.Completed,
                QueueOrder = 99999,
                MaterialKitId = kitId,
                ShotArchetype = "TwilightFacade",
                CreatedAt = now2,
                UpdatedAt = now2
            };
            var r2 = new ComfyOrchestrator.Domain.Entities.JobRun
            {
                Id = Guid.CreateVersion7(),
                JobId = j2.Id,
                AttemptNo = 1,
                ServerKey = "mock",
                ClientId = "mock",
                PromptId = Guid.NewGuid().ToString("N"),
                State = ComfyOrchestrator.Domain.Enums.JobRunState.Succeeded,
                ResolvedWorkflowJson = "{}"
            };
            db2.Jobs.Add(j2);
            db2.JobRuns.Add(r2);
            db2.OutputClips.Add(new ComfyOrchestrator.Domain.Entities.OutputClip
            {
                Id = Guid.CreateVersion7(),
                JobId = j2.Id,
                JobRunId = r2.Id,
                ProjectId = ComfyOrchestrator.Infrastructure.Storage.StorageInitializer.DefaultProjectId,
                Status = ComfyOrchestrator.Domain.Enums.ClipStatus.Approved,
                StatusChangedAt = now2,
                StoragePath = "clips/twilight.mp4",
                PosterPath = "clips/twilight.jpg",
                Sha256 = Guid.NewGuid().ToString("N"),
                SizeBytes = 512,
                DurationMs = 3000,
                Width = 384,
                Height = 672,
                Fps = 24,
                VideoCodec = "h264",
                Prompt = "Twilight",
                TemplateKey = "mock-t2v",
                TemplateVersion = 1,
                SourceFile = "twilight.mp4",
                MaterialKitId = kitId,
                ShotArchetype = "TwilightFacade",
                IngestedAt = now2
            });
            await db2.SaveChangesAsync();
        }

        var draftRes = await _http.PostAsJsonAsync("/api/reels/auto-draft", new
        {
            materialKitId = kitId,
            recipeId = "twilight-loop",
            targetDurationSec = 3.0
        });
        draftRes.StatusCode.ShouldBe(HttpStatusCode.Created);
        var draftObj = await draftRes.Content.ReadFromJsonAsync<JsonObject>();
        draftObj!["slots"]!.AsArray()[0]!["shotArchetype"]!.GetValue<string>().ShouldBe("TwilightFacade");

        var delRecipe = await _http.DeleteAsync("/api/reels/recipes/twilight-loop");
        delRecipe.StatusCode.ShouldBe(HttpStatusCode.NoContent);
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
