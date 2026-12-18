using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using ComfyOrchestrator.Api.Features.MaterialKits;
using ComfyOrchestrator.Infrastructure.Persistence;
using ComfyOrchestrator.Infrastructure.Storage;
using ComfyOrchestrator.Application.Features.MaterialKits;
using ComfyOrchestrator.Domain.Catalogs;
using ComfyOrchestrator.Domain.Entities;
using ComfyOrchestrator.Domain.Enums;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace ComfyOrchestrator.IntegrationTests;

[Trait("Category", "Integration")]
public sealed class ReelFactoryScaleIntegrationTests : IAsyncLifetime
{
    private MockComfyServerHandle _mock = null!;
    private string _tempRoot = null!;
    private WebApplicationFactory<ComfyOrchestrator.Api.ApiEntryPoint> _factory = null!;
    private HttpClient _http = null!;

    public async ValueTask InitializeAsync()
    {
        _mock = await MockComfyServerHandle.StartAsync();
        _tempRoot = Path.Combine(Path.GetTempPath(), $"comfy_orch_s3_{Guid.NewGuid():N}");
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
        await _mock.DisposeAsync();
    }

    [Fact]
    public async Task S1_S2_S3_All12Archetypes_5Recipes_SemanticClaims_CsvUpsert_And_BulkCap_Work()
    {
        // 1. Verify all 12 archetypes generate distinct category-aware prompts
        var sampleKit = new MaterialKit { NameEn = "Fluted Oak", Category = "WoodAndFluted" };
        var prompts = Enum.GetValues<ShotArchetype>()
            .Select(a => ArchetypePromptLibrary.Generate(sampleKit, a))
            .ToList();
        prompts.Count.ShouldBe(12);
        prompts.Select(p => p.Prompt).Distinct().Count().ShouldBe(12);
        prompts.All(p => p.Prompt.Contains("tactile wood grain", StringComparison.OrdinalIgnoreCase)).ShouldBeTrue();

        // 2. Verify 5 built-in recipes via GET /api/reels/recipes
        var recipes = await _http.GetFromJsonAsync<JsonArray>("/api/reels/recipes");
        recipes!.Count.ShouldBe(5);

        // 3. Download CSV template & test idempotent UTF-8 Persian CSV import
        var tplCsvBytes = await _http.GetByteArrayAsync("/api/material-kits/import-template.csv");
        var tplCsvText = Encoding.UTF8.GetString(tplCsvBytes);
        tplCsvText.ShouldContain("Wire-Mesh Laminated Glass");
        tplCsvText.ShouldContain("شیشه‌ی سیمی");

        using (var form1 = new MultipartFormDataContent())
        {
            var fc1 = new ByteArrayContent(tplCsvBytes);
            fc1.Headers.ContentType = MediaTypeHeaderValue.Parse("text/csv");
            form1.Add(fc1, "file", "kits.csv");
            var imp1 = await _http.PostAsync("/api/material-kits/import-csv", form1);
            imp1.StatusCode.ShouldBe(HttpStatusCode.OK);
            var j1 = await imp1.Content.ReadFromJsonAsync<JsonObject>();
            j1!["createdCount"]!.GetValue<int>().ShouldBe(3);
            j1["updatedCount"]!.GetValue<int>().ShouldBe(0);
        }

        // Re-import same CSV -> 0 created, 3 updated (idempotent)
        using (var form2 = new MultipartFormDataContent())
        {
            var fc2 = new ByteArrayContent(tplCsvBytes);
            fc2.Headers.ContentType = MediaTypeHeaderValue.Parse("text/csv");
            form2.Add(fc2, "file", "kits.csv");
            var imp2 = await _http.PostAsync("/api/material-kits/import-csv", form2);
            imp2.StatusCode.ShouldBe(HttpStatusCode.OK);
            var j2 = await imp2.Content.ReadFromJsonAsync<JsonObject>();
            j2!["createdCount"]!.GetValue<int>().ShouldBe(0);
            j2["updatedCount"]!.GetValue<int>().ShouldBe(3);
        }

        var kitsList = await _http.GetFromJsonAsync<JsonArray>("/api/material-kits");
        kitsList!.Count.ShouldBe(3);
        var wireKit = kitsList.First(x => x!["slug"]!.GetValue<string>() == "wire-mesh-laminated-glass")!;
        var wireKitId = Guid.Parse(wireKit["id"]!.GetValue<string>());
        var allKitIds = kitsList.Select(x => Guid.Parse(x!["id"]!.GetValue<string>())).ToList();

        // 4. Test enqueue-bulk with maxTotalJobs cap (3 kits * 6 archetypes = 18 potential -> capped at 5)
        var fixturesDir = FindFixturesDir();
        var t2vWf = await File.ReadAllTextAsync(Path.Combine(fixturesDir, "mock_t2v.api.json"));
        var t2vDesc = await File.ReadAllTextAsync(Path.Combine(fixturesDir, "mock_t2v.descriptor.json"));
        var tplRes = await _http.PostAsJsonAsync("/api/templates/import", new { workflowJson = t2vWf, descriptorJson = t2vDesc, activate = true });
        tplRes.EnsureSuccessStatusCode();
        var tplId = Guid.Parse((await tplRes.Content.ReadFromJsonAsync<JsonObject>())!["id"]!.GetValue<string>());

        await _http.PostAsync("/api/queue/pause", null);
        var bulkRes = await _http.PostAsJsonAsync("/api/material-kits/enqueue-bulk", new
        {
            kitIds = allKitIds,
            workflowTemplateId = tplId,
            seedsPerArchetype = 1,
            maxTotalJobs = 5,
            onlyMissingArchetypes = true
        });
        bulkRes.StatusCode.ShouldBe(HttpStatusCode.OK);
        var bulkJson = await bulkRes.Content.ReadFromJsonAsync<JsonObject>();
        bulkJson!["enqueuedCount"]!.GetValue<int>().ShouldBe(5);
        bulkJson["cappedByLimit"]!.GetValue<bool>().ShouldBeTrue();
        await _http.PostAsync("/api/queue/clear-pending", null);

        // 5. Seed synthetic clips for all 6 archetypes of 'durability' recipe & verify semantic claim mapping
        var durabilityArchetypes = new[]
        {
            ShotArchetype.TortureTest,
            ShotArchetype.EdgeStrength,
            ShotArchetype.MaterialCompare,
            ShotArchetype.DetailInstall,
            ShotArchetype.HeroLuxury,
            ShotArchetype.AmbientCloser
        };

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StudioDbContext>();
            var now = DateTimeOffset.UtcNow;

            for (var i = 0; i < durabilityArchetypes.Length; i++)
            {
                var arch = durabilityArchetypes[i].ToString();
                var clipId = Guid.CreateVersion7();
                var relPath = $"clips/s2/{clipId:N}.mp4";
                var absPath = Path.Combine(_tempRoot, relPath);
                Directory.CreateDirectory(Path.GetDirectoryName(absPath)!);
                await GenerateSyntheticMp4Async(absPath, 3.0);

                var job = new Job
                {
                    Id = Guid.CreateVersion7(),
                    ProjectId = StorageInitializer.DefaultProjectId,
                    TemplateId = tplId,
                    ParamsJson = "{}",
                    State = JobState.Completed,
                    QueueOrder = 100_000 + i * 1024L,
                    MaterialKitId = wireKitId,
                    ShotArchetype = arch,
                    VisualCueSummary = $"Cue for {arch}",
                    CreatedAt = now,
                    UpdatedAt = now
                };
                var run = new JobRun
                {
                    Id = Guid.CreateVersion7(),
                    JobId = job.Id,
                    AttemptNo = 1,
                    ServerKey = "synth",
                    ClientId = "synth",
                    PromptId = Guid.NewGuid().ToString("N"),
                    State = JobRunState.Succeeded,
                    ResolvedWorkflowJson = "{}"
                };
                db.Jobs.Add(job);
                db.JobRuns.Add(run);
                db.OutputClips.Add(new OutputClip
                {
                    Id = clipId,
                    JobId = job.Id,
                    JobRunId = run.Id,
                    ProjectId = StorageInitializer.DefaultProjectId,
                    Status = ClipStatus.Approved,
                    StatusChangedAt = now,
                    StoragePath = relPath,
                    PosterPath = relPath,
                    Sha256 = Guid.NewGuid().ToString("N"),
                    SizeBytes = new FileInfo(absPath).Length,
                    DurationMs = 3000,
                    Width = 320,
                    Height = 240,
                    Fps = 24,
                    VideoCodec = "h264",
                    HasAudio = false,
                    Prompt = $"Prompt {arch}",
                    TemplateKey = "mock-t2v",
                    TemplateVersion = 1,
                    SourceFile = "s.mp4",
                    MaterialKitId = wireKitId,
                    ShotArchetype = arch,
                    VisualCueSummary = $"Cue for {arch}",
                    IngestedAt = now
                });
            }
            await db.SaveChangesAsync();
        }

        // Auto-draft with recipeId = "durability" & assemble
        var draftRes = await _http.PostAsJsonAsync("/api/reels/auto-draft", new
        {
            materialKitId = wireKitId,
            recipeId = "durability",
            targetDurationSec = 15.0
        });
        draftRes.StatusCode.ShouldBe(HttpStatusCode.Created);
        var draft = await draftRes.Content.ReadFromJsonAsync<JsonObject>();
        var reelId = Guid.Parse(draft!["id"]!.GetValue<string>());
        draft["slots"]![0]!["shotArchetype"]!.GetValue<string>().ShouldBe("TortureTest");
        draft["slots"]![2]!["shotArchetype"]!.GetValue<string>().ShouldBe("MaterialCompare");

        var asmRes = await _http.PostAsJsonAsync($"/api/reels/{reelId}/assemble", new { });
        asmRes.StatusCode.ShouldBe(HttpStatusCode.OK);

        var cueRes = await _http.GetFromJsonAsync<JsonObject>($"/api/reels/{reelId}/cue-sheet");
        var beats = cueRes!["cueSheet"]!["beats"]!.AsArray();
        beats[0]!["sellingPoint"]!.GetValue<string>().ShouldContain("این شیشه با بقیه فرق داره"); // Slot 0 -> HookClaimFa
        beats[1]!["sellingPoint"]!.GetValue<string>().ShouldContain("۱۰ برابر مقاوم‌تر"); // EdgeStrength -> DurabilityClaimFa
        beats[2]!["sellingPoint"]!.GetValue<string>().ShouldContain("تفاوت شفافیت"); // MaterialCompare -> ComparisonClaimFa
        beats[3]!["sellingPoint"]!.GetValue<string>().ShouldContain("درهای کابینت"); // DetailInstall -> UseCaseClaimFa
        beats[4]!["sellingPoint"]!.GetValue<string>().ShouldContain("فضاهای تجاری"); // HeroLuxury -> LuxuryClaimFa
        beats[5]!["sellingPoint"]!.GetValue<string>().ShouldContain("پیج ما رو دنبال کن"); // AmbientCloser -> CtaTextFa
        beats.Take(5).Select(b => b!["sellingPoint"]!.GetValue<string>()).Distinct().Count().ShouldBe(5);

        // Also verify transformation recipe: Slot 0 gets HookClaimFa and Slots 0..4 have 0 duplicates
        var transKit = kitsList.First(x => x!["slug"]!.GetValue<string>() == "fluted-walnut-thermowood")!;
        var transKitId = Guid.Parse(transKit["id"]!.GetValue<string>());
        var transArchetypes = new[]
        {
            ShotArchetype.BeforeAfterSpace,
            ShotArchetype.DramaticReveal,
            ShotArchetype.PovDemo,
            ShotArchetype.HandPickSwatch,
            ShotArchetype.HeroLuxury,
            ShotArchetype.AmbientCloser
        };
        using (var scope2 = _factory.Services.CreateScope())
        {
            var db2 = scope2.ServiceProvider.GetRequiredService<StudioDbContext>();
            var now2 = DateTimeOffset.UtcNow;
            for (var i = 0; i < transArchetypes.Length; i++)
            {
                var arch = transArchetypes[i].ToString();
                var clipId = Guid.CreateVersion7();
                var relPath = $"clips/s2t/{clipId:N}.mp4";
                var absPath = Path.Combine(_tempRoot, relPath);
                Directory.CreateDirectory(Path.GetDirectoryName(absPath)!);
                await GenerateSyntheticMp4Async(absPath, 3.0);
                var j = new Job { Id = Guid.CreateVersion7(), ProjectId = StorageInitializer.DefaultProjectId, TemplateId = tplId, ParamsJson = "{}", State = JobState.Completed, QueueOrder = 200_000 + i * 1024L, MaterialKitId = transKitId, ShotArchetype = arch, CreatedAt = now2, UpdatedAt = now2 };
                var r = new JobRun { Id = Guid.CreateVersion7(), JobId = j.Id, AttemptNo = 1, ServerKey = "synth", ClientId = "synth", PromptId = Guid.NewGuid().ToString("N"), State = JobRunState.Succeeded, ResolvedWorkflowJson = "{}" };
                db2.Jobs.Add(j);
                db2.JobRuns.Add(r);
                db2.OutputClips.Add(new OutputClip { Id = clipId, JobId = j.Id, JobRunId = r.Id, ProjectId = StorageInitializer.DefaultProjectId, Status = ClipStatus.Approved, StatusChangedAt = now2, StoragePath = relPath, PosterPath = relPath, Sha256 = Guid.NewGuid().ToString("N"), SizeBytes = new FileInfo(absPath).Length, DurationMs = 3000, Width = 320, Height = 240, Fps = 24, VideoCodec = "h264", HasAudio = false, Prompt = $"Prompt {arch}", TemplateKey = "mock-t2v", TemplateVersion = 1, SourceFile = "s.mp4", MaterialKitId = transKitId, ShotArchetype = arch, IngestedAt = now2 });
            }
            await db2.SaveChangesAsync();
        }

        var transDraft = await (await _http.PostAsJsonAsync("/api/reels/auto-draft", new { materialKitId = transKitId, recipeId = "transformation", targetDurationSec = 15.0 })).Content.ReadFromJsonAsync<JsonObject>();
        var transReelId = Guid.Parse(transDraft!["id"]!.GetValue<string>());
        (await _http.PostAsJsonAsync($"/api/reels/{transReelId}/assemble", new { })).EnsureSuccessStatusCode();
        var transCue = await _http.GetFromJsonAsync<JsonObject>($"/api/reels/{transReelId}/cue-sheet");
        var transBeats = transCue!["cueSheet"]!["beats"]!.AsArray();
        transBeats[0]!["sellingPoint"]!.GetValue<string>().ShouldContain("دیوار ساده رو توی یک روز متحول کن"); // Slot 0 -> HookClaimFa
        transBeats.Take(5).Select(b => b!["sellingPoint"]!.GetValue<string>()).Distinct().Count().ShouldBe(5);
    }

    private static async Task GenerateSyntheticMp4Async(string outPath, double durationSec)
    {
        var durStr = durationSec.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
        using var proc = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = "ffmpeg",
                Arguments = $"-y -f lavfi -i testsrc=duration={durStr}:size=320x240:rate=24 -c:v libx264 -pix_fmt yuv420p -an \"{outPath}\"",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            }
        };
        proc.Start();
        var stderrTask = proc.StandardError.ReadToEndAsync();
        var stdoutTask = proc.StandardOutput.ReadToEndAsync();
        await proc.WaitForExitAsync();
        var stderr = await stderrTask;
        await stdoutTask;
        if (proc.ExitCode != 0) throw new InvalidOperationException($"ffmpeg failed: {stderr}");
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
