using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using ComfyOrchestrator.Infrastructure.Media;
using ComfyOrchestrator.Infrastructure.Persistence;
using ComfyOrchestrator.Application.Abstractions.Media;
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
public sealed class AuditRegressionIntegrationTests : IAsyncLifetime
{
    private string _tempRoot = null!;
    private MockComfyServerHandle? _mock;
    private WebApplicationFactory<ComfyOrchestrator.Api.ApiEntryPoint> _factory = null!;
    private HttpClient _http = null!;

    public async ValueTask InitializeAsync()
    {
        _mock = await MockComfyServerHandle.StartAsync();
        _tempRoot = Path.Combine(Path.GetTempPath(), $"comfy_orch_audit_{Guid.NewGuid():N}");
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
        try { if (Directory.Exists(_tempRoot)) Directory.Delete(_tempRoot, recursive: true); } catch { /* ignore */ }
        if (_mock is not null) await _mock.DisposeAsync();
    }

    private static string FixturePath(string fileName)
        => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "tests", "fixtures", "workflows", fileName));

    private async Task<Guid> ImportTemplateAsync(string name)
    {
        var wf = await File.ReadAllTextAsync(FixturePath($"{name}.api.json"));
        var desc = await File.ReadAllTextAsync(FixturePath($"{name}.descriptor.json"));
        var res = await _http.PostAsJsonAsync("/api/templates/import", new { workflowJson = wf, descriptorJson = desc, activate = true });
        res.EnsureSuccessStatusCode();
        var json = await res.Content.ReadFromJsonAsync<JsonObject>();
        return Guid.Parse(json!["id"]!.GetValue<string>());
    }

    private async Task<Guid> SeedDummyClipAsync(MediaType mediaType = MediaType.Video, string? sha = null, Guid? kitId = null)
    {
        var clipId = Guid.CreateVersion7();
        var relPath = mediaType == MediaType.Image ? $"clips/test/{clipId:N}.png" : $"clips/test/{clipId:N}.mp4";
        var absPath = Path.Combine(_tempRoot, relPath);
        Directory.CreateDirectory(Path.GetDirectoryName(absPath)!);
        await File.WriteAllBytesAsync(absPath, [0x01, 0x02, 0x03]);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StudioDbContext>();
        var tplId = await ImportTemplateAsync("mock_t2v");
        var jobId = Guid.CreateVersion7();
        var runId = Guid.CreateVersion7();
        var now = DateTimeOffset.UtcNow;

        var defaultProjId = Guid.Parse("01900000-0000-7000-8000-000000000001");
        db.Jobs.Add(new Job
        {
            Id = jobId,
            ProjectId = defaultProjId,
            TemplateId = tplId,
            ParamsJson = "{}",
            State = JobState.Completed,
            MaterialKitId = kitId,
            CreatedAt = now,
            UpdatedAt = now
        });
        db.JobRuns.Add(new JobRun { Id = runId, JobId = jobId, AttemptNo = 1, PromptId = Guid.NewGuid().ToString("N"), StartedAt = now, FinishedAt = now });
        db.OutputClips.Add(new OutputClip
        {
            Id = clipId,
            JobId = jobId,
            JobRunId = runId,
            ProjectId = defaultProjId,
            MediaType = mediaType,
            StoragePath = relPath,
            SourceFile = Path.GetFileName(relPath),
            Sha256 = sha ?? Guid.NewGuid().ToString("N"),
            SizeBytes = 3,
            Width = 384,
            Height = 672,
            DurationMs = mediaType == MediaType.Video ? 3000 : 0,
            Fps = 24,
            Prompt = "test clip",
            TemplateKey = "mock_t2v",
            TemplateVersion = 1,
            MaterialKitId = kitId,
            ShotArchetype = ShotArchetype.HookMacro,
            IngestedAt = now
        });
        await db.SaveChangesAsync();
        return clipId;
    }

    [Fact]
    public async Task Bug04_And_Bug05_CancelUpscale_ResetsStatus_And_SoftDeletedAsset_IsRestored()
    {
        var i2vTplId = await ImportTemplateAsync("mock_i2v");
        var sha = "deadbeef" + Guid.NewGuid().ToString("N")[..24];
        var clipId = await SeedDummyClipAsync(MediaType.Video, sha);

        // Pause queue so upscale job stays Pending and can be cancelled
        await _http.PostAsync("/api/queue/pause", null);

        var seqRes = await _http.PostAsJsonAsync("/api/film-sequences", new { title = "Upscale Cancel Seq", clipIds = new[] { clipId } });
        seqRes.EnsureSuccessStatusCode();
        var seqId = Guid.Parse((await seqRes.Content.ReadFromJsonAsync<JsonObject>())!["id"]!.GetValue<string>());

        var upRes = await _http.PostAsJsonAsync($"/api/film-sequences/{seqId}/upscale-shots", new { upscaleTemplateId = i2vTplId });
        upRes.EnsureSuccessStatusCode();
        var upJson = await upRes.Content.ReadFromJsonAsync<JsonObject>();
        var jobId = Guid.Parse(upJson!["jobIds"]![0]!.GetValue<string>());

        // Cancel pending upscale job -> UpscaleStatus must reset to None (BUG-04)
        var cancelRes = await _http.PostAsync($"/api/jobs/{jobId}/cancel", null);
        cancelRes.EnsureSuccessStatusCode();

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StudioDbContext>();
            var clip = await db.OutputClips.AsNoTracking().FirstAsync(c => c.Id == clipId);
            clip.UpscaleStatus.ShouldBe(ClipUpscaleStatus.None);
            clip.UpscaleJobId.ShouldBeNull();

            // Soft-delete the auto-created Asset with the same Sha256
            var asset = await db.Assets.FirstAsync(a => a.Sha256 == sha);
            asset.DeletedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync();
        }

        // Re-upscale same clip -> must restore soft-deleted Asset without 500 DbUpdateException (BUG-05)
        var upRes2 = await _http.PostAsJsonAsync($"/api/film-sequences/{seqId}/upscale-shots", new { upscaleTemplateId = i2vTplId });
        upRes2.StatusCode.ShouldBe(HttpStatusCode.OK);

        await _http.PostAsync("/api/queue/clear-pending", null);
        await _http.PostAsync("/api/queue/resume", null);
    }

    [Fact]
    public async Task Bug06_And_Bug08_And_Logic04_05_SequenceValidation_Conflict_And_Invalidation()
    {
        var clipId = await SeedDummyClipAsync(MediaType.Video);

        // LOGIC-05: Unknown OutputProfile returns 400
        var badProfile = await _http.PostAsJsonAsync("/api/film-sequences", new { title = "Bad Profile", outputProfile = "4:3" });
        badProfile.StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        var seqRes = await _http.PostAsJsonAsync("/api/film-sequences", new { title = "Invalidation Seq", outputProfile = "16:9", clipIds = new[] { clipId } });
        seqRes.EnsureSuccessStatusCode();
        var seqId = Guid.Parse((await seqRes.Content.ReadFromJsonAsync<JsonObject>())!["id"]!.GetValue<string>());

        // Simulate assembled MP4 on disk + Assembling status for BUG-06 & BUG-08
        var relMp4 = $"sequences/{seqId:N}/animatic.mp4";
        var absMp4 = Path.Combine(_tempRoot, relMp4);
        Directory.CreateDirectory(Path.GetDirectoryName(absMp4)!);
        await File.WriteAllBytesAsync(absMp4, [0x00, 0x01]);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StudioDbContext>();
            var seq = await db.FilmSequences.FirstAsync(s => s.Id == seqId);
            seq.Status = FilmSequenceStatus.Assembling;
            seq.OutputMp4Path = relMp4;
            seq.ActualDurationSec = 3.0;
            await db.SaveChangesAsync();
        }

        // BUG-06: Concurrent assemble while Assembling -> 409 Conflict
        var conflictRes = await _http.PostAsJsonAsync($"/api/film-sequences/{seqId}/assemble", new { });
        conflictRes.StatusCode.ShouldBe(HttpStatusCode.Conflict);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StudioDbContext>();
            var seq = await db.FilmSequences.FirstAsync(s => s.Id == seqId);
            seq.Status = FilmSequenceStatus.Ready;
            await db.SaveChangesAsync();
        }

        // BUG-08 & LOGIC-04: PUT with empty Shots saves Draft, clears OutputMp4Path, deletes stale file -> /video 404, /export.otio 400
        var putEmpty = await _http.PutAsJsonAsync($"/api/film-sequences/{seqId}", new { shots = Array.Empty<object>() });
        putEmpty.StatusCode.ShouldBe(HttpStatusCode.OK);
        File.Exists(absMp4).ShouldBeFalse();

        var videoRes = await _http.GetAsync($"/api/film-sequences/{seqId}/video");
        videoRes.StatusCode.ShouldBe(HttpStatusCode.NotFound);

        var otioEmpty = await _http.GetAsync($"/api/film-sequences/{seqId}/export.otio");
        otioEmpty.StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        // LOGIC-04: Still HoldDurationSec < 0.2 rejected with 400
        var stillId = await SeedDummyClipAsync(MediaType.Image);
        var badHold = await _http.PutAsJsonAsync($"/api/film-sequences/{seqId}", new
        {
            shots = new[] { new { outputClipId = stillId, trimStartSec = 0.0, trimEndSec = 0.0, holdDurationSec = 0.15 } }
        });
        badHold.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Logic01_Logic10_Logic11_MaterialKit_CsvSellingPoints_DeleteCleanup_And_BulkBind400()
    {
        // LOGIC-01: Explicit SellingPoints column takes precedence; blank falls back to semantic claims
        var csv = string.Join('\n',
            "NameEn,NameFa,HookClaimFa,DurabilityClaimFa,SellingPoints",
            "Explicit Kit,کیت صریح,قلاب تست,دوام تست,نقطه یک|نقطه دو",
            "Fallback Kit,کیت جایگزین,قلاب جایگزین,دوام جایگزین,");

        var importRes = await _http.PostAsJsonAsync("/api/material-kits/import-csv", new { csvText = csv });
        importRes.EnsureSuccessStatusCode();

        var kits = await _http.GetFromJsonAsync<JsonArray>("/api/material-kits");
        var explicitKit = kits!.First(k => k!["nameEn"]!.GetValue<string>() == "Explicit Kit")!;
        var fallbackKit = kits!.First(k => k!["nameEn"]!.GetValue<string>() == "Fallback Kit")!;

        explicitKit["sellingPoints"]!.AsArray().Select(x => x!.GetValue<string>()).ToArray()
            .ShouldBe(["نقطه یک", "نقطه دو"]);
        fallbackKit["sellingPoints"]!.AsArray().Select(x => x!.GetValue<string>()).ToArray()
            .ShouldBe(["قلاب جایگزین", "دوام جایگزین"]);

        // LOGIC-10: Delete MaterialKit removes orphaned reel directory on disk
        var explicitKitId = Guid.Parse(explicitKit["id"]!.GetValue<string>());
        await SeedDummyClipAsync(MediaType.Video, kitId: explicitKitId);
        var draftRes = await _http.PostAsJsonAsync("/api/reels/auto-draft", new { materialKitId = explicitKitId });
        draftRes.EnsureSuccessStatusCode();
        var reelId = Guid.Parse((await draftRes.Content.ReadFromJsonAsync<JsonObject>())!["id"]!.GetValue<string>());

        var reelDir = Path.Combine(_tempRoot, "reels", reelId.ToString("N"));
        Directory.CreateDirectory(reelDir);
        await File.WriteAllTextAsync(Path.Combine(reelDir, "silent_reel.mp4"), "stub");

        var delKitRes = await _http.DeleteAsync($"/api/material-kits/{explicitKitId}");
        delKitRes.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        Directory.Exists(reelDir).ShouldBeFalse();

        // LOGIC-11: enqueue-bulk returns 400 (not 500) on TemplateBindException (missing required parameter)
        var reqWf = await File.ReadAllTextAsync(FixturePath("mock_t2v.api.json"));
        var badDesc = (await File.ReadAllTextAsync(FixturePath("mock_t2v.descriptor.json")))
            .Replace("\"key\": \"mock-t2v\"", "\"key\": \"mock-t2v-req-steps\"")
            .Replace("\"default\": 10,", "\"required\": true,");
        var badTplRes = await _http.PostAsJsonAsync("/api/templates/import", new { workflowJson = reqWf, descriptorJson = badDesc, activate = true });
        badTplRes.EnsureSuccessStatusCode();
        var badTplId = Guid.Parse((await badTplRes.Content.ReadFromJsonAsync<JsonObject>())!["id"]!.GetValue<string>());

        var fallbackKitId = Guid.Parse(fallbackKit["id"]!.GetValue<string>());
        var bulkBadRes = await _http.PostAsJsonAsync("/api/material-kits/enqueue-bulk", new
        {
            kitIds = new[] { fallbackKitId },
            workflowTemplateId = badTplId
        });
        bulkBadRes.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Bug07_AssembleSequence_WithBurnInSlateAndSpecialCharsInShotCode_Succeeds()
    {
        var stillId = await SeedDummyClipAsync(MediaType.Image);

        // Overwrite dummy still with a real 320x180 PNG via ffmpeg so real assembly + ffprobe run
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StudioDbContext>();
            var clip = await db.OutputClips.FirstAsync(c => c.Id == stillId);
            var imgAbs = Path.Combine(_tempRoot, clip.StoragePath);
            await RunFfmpegAsync($"-y -f lavfi -i color=c=0x223344:s=320x180 -frames:v 1 \"{imgAbs}\"");
        }

        var seqRes = await _http.PostAsJsonAsync("/api/film-sequences", new
        {
            title = "BurnIn Special Chars",
            outputProfile = "16:9",
            burnInSlate = true,
            clipIds = new[] { stillId }
        });
        seqRes.EnsureSuccessStatusCode();
        var seqId = Guid.Parse((await seqRes.Content.ReadFromJsonAsync<JsonObject>())!["id"]!.GetValue<string>());

        // Set ShotCode containing ", ', :, \, and %
        var putRes = await _http.PutAsJsonAsync($"/api/film-sequences/{seqId}", new
        {
            shots = new[]
            {
                new
                {
                    outputClipId = stillId,
                    shotCode = "SC04 \"Hero\": A\\B 50% O'Brien",
                    trimStartSec = 0.0,
                    trimEndSec = 0.0,
                    holdDurationSec = 1.0
                }
            }
        });
        putRes.StatusCode.ShouldBe(HttpStatusCode.OK);

        var asmRes = await _http.PostAsJsonAsync($"/api/film-sequences/{seqId}/assemble", new { burnInSlate = true });
        var asmBody = await asmRes.Content.ReadAsStringAsync();
        asmRes.StatusCode.ShouldBe(HttpStatusCode.OK, asmBody);

        var mp4Abs = Path.Combine(_tempRoot, "sequences", seqId.ToString("N"), "animatic.mp4");
        File.Exists(mp4Abs).ShouldBeTrue();

        var mediaTool = _factory.Services.GetRequiredService<IMediaTool>();
        var probe = await mediaTool.ProbeAsync(mp4Abs);
        probe.Width.ShouldBe(1920);
        probe.Height.ShouldBe(1080);
        probe.DurationMs.ShouldBeGreaterThan(0);
        probe.HasAudio.ShouldBeFalse();
    }

    private static async Task RunFfmpegAsync(string args)
    {
        using var proc = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = "ffmpeg",
                Arguments = args,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            }
        };
        proc.Start();
        var stdoutTask = proc.StandardOutput.ReadToEndAsync();
        var stderrTask = proc.StandardError.ReadToEndAsync();
        await proc.WaitForExitAsync();
        _ = await stdoutTask;
        var stderr = await stderrTask;
        if (proc.ExitCode != 0)
            throw new InvalidOperationException($"ffmpeg failed ({proc.ExitCode}): {stderr}");
    }
}
