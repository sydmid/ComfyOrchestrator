using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using ComfyOrchestrator.Infrastructure.Media;
using ComfyOrchestrator.Infrastructure.Persistence;
using ComfyOrchestrator.Infrastructure.Storage;
using ComfyOrchestrator.Application.Abstractions.Media;
using ComfyOrchestrator.Application.Options;
using ComfyOrchestrator.Domain.Entities;
using ComfyOrchestrator.Domain.Enums;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Shouldly;
using Xunit;

namespace ComfyOrchestrator.IntegrationTests;

[Trait("Category", "Integration")]
public sealed class ReelAssemblyIntegrationTests : IAsyncLifetime
{
    private string _tempRoot = null!;
    private MockComfyServerHandle? _mock;
    private WebApplicationFactory<ComfyOrchestrator.Api.ApiEntryPoint> _factory = null!;
    private HttpClient _http = null!;

    public async ValueTask InitializeAsync()
    {
        _mock = await MockComfyServerHandle.StartAsync();
        _tempRoot = Path.Combine(Path.GetTempPath(), $"comfy_orch_r2_{Guid.NewGuid():N}");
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
    public async Task R2_AssembleSilentReel_StripsAudio_Normalizes1080x1920_AndGeneratesCueSheet()
    {
        // 1. Create MaterialKit
        var kitRes = await _http.PostAsJsonAsync("/api/material-kits", new
        {
            nameEn = "Travertine Ivory",
            nameFa = "تراورتن عاجی",
            sellingPoints = new[] { "مقاوم در برابر رطوبت", "بافت طبیعی سنگ", "اجرای سریع و تمیز" },
            ctaTextFa = "برای دریافت سمپل دایرکت بدید"
        });
        kitRes.StatusCode.ShouldBe(HttpStatusCode.Created);
        var kitJson = await kitRes.Content.ReadFromJsonAsync<JsonObject>();
        var kitId = Guid.Parse(kitJson!["id"]!.GetValue<string>());

        // 2. Generate 3 tiny synthetic MP4s via ffmpeg lavfi (including one with audio to prove -an strips it)
        var clipSpecs = new[]
        {
            (Arch: ShotArchetype.HookMacro, Size: "320x240", DurSec: 3.0, WithAudio: true, Prompt: "Macro pores"),
            (Arch: ShotArchetype.HeroLuxury, Size: "540x960", DurSec: 3.0, WithAudio: false, Prompt: "Luxury lobby"),
            (Arch: ShotArchetype.AmbientCloser, Size: "480x360", DurSec: 3.0, WithAudio: false, Prompt: "Warm dusk room")
        };

        var clipIds = new List<Guid>();
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StudioDbContext>();
            var now = DateTimeOffset.UtcNow;

            var tpl = new WorkflowTemplate
            {
                Id = Guid.CreateVersion7(),
                Key = "synth-t2v",
                Version = 1,
                Kind = TemplateKind.T2v,
                DisplayName = "Synth",
                WorkflowJson = "{}",
                WorkflowSha256 = Guid.NewGuid().ToString("N"),
                DescriptorJson = "{}",
                IsActive = true,
                CreatedAt = now
            };
            db.WorkflowTemplates.Add(tpl);

            for (var i = 0; i < clipSpecs.Length; i++)
            {
                var spec = clipSpecs[i];
                var clipId = Guid.CreateVersion7();
                var relPath = $"clips/test/{clipId:N}.mp4";
                var absPath = Path.Combine(_tempRoot, relPath);
                Directory.CreateDirectory(Path.GetDirectoryName(absPath)!);

                await GenerateSyntheticMp4Async(absPath, spec.Size, spec.DurSec, spec.WithAudio);

                var job = new Job
                {
                    Id = Guid.CreateVersion7(),
                    ProjectId = StorageInitializer.DefaultProjectId,
                    TemplateId = tpl.Id,
                    ParamsJson = "{}",
                    State = JobState.Completed,
                    QueueOrder = (i + 1) * 1024L,
                    MaterialKitId = kitId,
                    ShotArchetype = spec.Arch,
                    VisualCueSummary = spec.Prompt,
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
                var clip = new OutputClip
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
                    DurationMs = (int)(spec.DurSec * 1000),
                    Width = 320,
                    Height = 240,
                    Fps = 24,
                    VideoCodec = "h264",
                    HasAudio = spec.WithAudio,
                    Prompt = spec.Prompt,
                    TemplateKey = "synth-t2v",
                    TemplateVersion = 1,
                    SourceFile = "synth.mp4",
                    MaterialKitId = kitId,
                    ShotArchetype = spec.Arch,
                    VisualCueSummary = spec.Prompt,
                    IngestedAt = now
                };

                db.Jobs.Add(job);
                db.JobRuns.Add(run);
                db.OutputClips.Add(clip);
                clipIds.Add(clipId);
            }

            await db.SaveChangesAsync();
        }

        // 3. Auto-draft reel
        var draftRes = await _http.PostAsJsonAsync("/api/reels/auto-draft", new
        {
            materialKitId = kitId,
            title = "Travertine 6s Test",
            targetDurationSec = 6.0,
            farsiWordsPerSec = 2.6
        });
        draftRes.StatusCode.ShouldBe(HttpStatusCode.Created);
        var draftJson = await draftRes.Content.ReadFromJsonAsync<JsonObject>();
        var reelId = Guid.Parse(draftJson!["id"]!.GetValue<string>());
        draftJson["slots"]!.AsArray().Count.ShouldBe(3);

        // 4. Update explicit trims summing to 4.5s (1.5 + 1.2 + 1.8)
        var putSlotsRes = await _http.PutAsJsonAsync($"/api/reels/{reelId}/slots", new
        {
            slots = new object[]
            {
                new { outputClipId = clipIds[0], shotArchetype = "HookMacro", trimStartSec = 0.0, trimEndSec = 1.5, visualCueOverride = "Macro zoom", sellingPointIndex = 0 },
                new { outputClipId = clipIds[1], shotArchetype = "HeroLuxury", trimStartSec = 0.5, trimEndSec = 1.7, visualCueOverride = "Lobby wide", sellingPointIndex = 1 },
                new { outputClipId = clipIds[2], shotArchetype = "AmbientCloser", trimStartSec = 0.2, trimEndSec = 2.0, visualCueOverride = "Evening glow", sellingPointIndex = 2 }
            }
        });
        putSlotsRes.StatusCode.ShouldBe(HttpStatusCode.OK);

        // 5. Assemble silent MP4 + cue sheet
        var assembleRes = await _http.PostAsJsonAsync($"/api/reels/{reelId}/assemble", new { });
        assembleRes.StatusCode.ShouldBe(HttpStatusCode.OK);
        var assembled = await assembleRes.Content.ReadFromJsonAsync<JsonObject>();
        assembled!["status"]!.GetValue<string>().ShouldBe("Ready");
        var actualDur = assembled["actualDurationSec"]!.GetValue<double>();
        actualDur.ShouldBeInRange(4.3, 4.7);

        // 6. Verify MP4 via ffprobe (1080x1920, 0 audio streams)
        var mp4Abs = Path.Combine(_tempRoot, "reels", reelId.ToString("N"), "silent_reel.mp4");
        File.Exists(mp4Abs).ShouldBeTrue();

        var mediaTool = _factory.Services.GetRequiredService<IMediaTool>();
        var probe = await mediaTool.ProbeAsync(mp4Abs);
        probe.Width.ShouldBe(1080);
        probe.Height.ShouldBe(1920);
        probe.HasAudio.ShouldBeFalse();
        (probe.DurationMs / 1000.0).ShouldBeInRange(4.3, 4.7);

        // 7. Verify video stream endpoint
        var videoRes = await _http.GetAsync($"/api/reels/{reelId}/video");
        videoRes.StatusCode.ShouldBe(HttpStatusCode.OK);
        videoRes.Content.Headers.ContentType!.MediaType.ShouldBe("video/mp4");

        // 8. Verify cue sheet endpoint & files on disk
        var cueRes = await _http.GetFromJsonAsync<JsonObject>($"/api/reels/{reelId}/cue-sheet");
        cueRes!["cueSheet"]!["beats"]!.AsArray().Count.ShouldBe(3);
        cueRes["cueSheet"]!["beats"]![0]!["timecodeRange"]!.GetValue<string>().ShouldBe("00:00.0–00:01.5");
        cueRes["cueSheet"]!["beats"]![1]!["timecodeRange"]!.GetValue<string>().ShouldBe("00:01.5–00:02.7");
        cueRes["cueSheet"]!["beats"]![2]!["timecodeRange"]!.GetValue<string>().ShouldBe("00:02.7–00:04.5");
        cueRes["cueSheet"]!["beats"]![0]!["maxFarsiWords"]!.GetValue<int>().ShouldBe(3);

        var promptMd = cueRes["elevenLabsPromptMarkdown"]!.GetValue<string>();
        promptMd.ShouldContain("تراورتن عاجی");
        promptMd.ShouldContain("<break time=\"0.2s\" />");
        promptMd.ShouldContain("00:00.0–00:01.5");

        File.Exists(Path.Combine(_tempRoot, "reels", reelId.ToString("N"), "cue_sheet.json")).ShouldBeTrue();
        File.Exists(Path.Combine(_tempRoot, "reels", reelId.ToString("N"), "elevenlabs_prompt.md")).ShouldBeTrue();
    }

    [Fact]
    public async Task U3_SelectiveUpscale_QueuesIdempotently_IngestsWithoutDuplicateClips_AndAssemblesSilent1080x1920()
    {
        var kitRes = await _http.PostAsJsonAsync("/api/material-kits", new
        {
            nameEn = "Upscale Test Glass",
            nameFa = "شیشه تست"
        });
        kitRes.StatusCode.ShouldBe(HttpStatusCode.Created);
        var kitId = Guid.Parse((await kitRes.Content.ReadFromJsonAsync<JsonObject>())!["id"]!.GetValue<string>());

        var fixturesDir = FindFixturesDir();
        var upscaleTpl = await (await _http.PostAsJsonAsync("/api/templates/import", new
        {
            workflowJson = await File.ReadAllTextAsync(Path.Combine(fixturesDir, "mock_i2v.api.json")),
            descriptorJson = await File.ReadAllTextAsync(Path.Combine(fixturesDir, "mock_i2v.descriptor.json")),
            activate = true
        })).Content.ReadFromJsonAsync<JsonObject>();
        var upscaleTplId = Guid.Parse(upscaleTpl!["id"]!.GetValue<string>());

        Guid clipId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StudioDbContext>();
            var now = DateTimeOffset.UtcNow;
            clipId = Guid.CreateVersion7();
            var relPath = $"clips/u3/{clipId:N}.mp4";
            var absPath = Path.Combine(_tempRoot, relPath);
            Directory.CreateDirectory(Path.GetDirectoryName(absPath)!);
            await GenerateSyntheticMp4Async(absPath, "320x240", 3.0, false);

            var job = new Job { Id = Guid.CreateVersion7(), ProjectId = StorageInitializer.DefaultProjectId, TemplateId = upscaleTplId, ParamsJson = "{}", State = JobState.Completed, QueueOrder = 1024, MaterialKitId = kitId, ShotArchetype = ShotArchetype.HookMacro, CreatedAt = now, UpdatedAt = now };
            var run = new JobRun { Id = Guid.CreateVersion7(), JobId = job.Id, AttemptNo = 1, ServerKey = "mock", ClientId = "mock", PromptId = Guid.NewGuid().ToString("N"), State = JobRunState.Succeeded, ResolvedWorkflowJson = "{}" };
            db.Jobs.Add(job);
            db.JobRuns.Add(run);
            db.OutputClips.Add(new OutputClip { Id = clipId, JobId = job.Id, JobRunId = run.Id, ProjectId = StorageInitializer.DefaultProjectId, Status = ClipStatus.Approved, StatusChangedAt = now, StoragePath = relPath, PosterPath = relPath, Sha256 = Guid.NewGuid().ToString("N"), SizeBytes = new FileInfo(absPath).Length, DurationMs = 3000, Width = 320, Height = 240, Fps = 24, VideoCodec = "h264", HasAudio = false, Prompt = "Hook test", TemplateKey = "mock-i2v", TemplateVersion = 1, SourceFile = "u3.mp4", MaterialKitId = kitId, ShotArchetype = ShotArchetype.HookMacro, IngestedAt = now });
            await db.SaveChangesAsync();
        }

        var draftRes = await _http.PostAsJsonAsync("/api/reels/auto-draft", new { materialKitId = kitId, targetDurationSec = 1.5 });
        draftRes.StatusCode.ShouldBe(HttpStatusCode.Created);
        var reelId = Guid.Parse((await draftRes.Content.ReadFromJsonAsync<JsonObject>())!["id"]!.GetValue<string>());

        // 1. Trigger selective upscale
        var up1 = await _http.PostAsJsonAsync($"/api/reels/{reelId}/upscale-clips", new { upscaleTemplateId = upscaleTplId });
        up1.StatusCode.ShouldBe(HttpStatusCode.OK);
        var up1Json = await up1.Content.ReadFromJsonAsync<JsonObject>();
        up1Json!["queuedCount"]!.GetValue<int>().ShouldBe(1);
        up1Json["skippedCount"]!.GetValue<int>().ShouldBe(0);

        // 2. Immediate repeat call is idempotent (skippedCount == 1, queuedCount == 0)
        var up2 = await _http.PostAsJsonAsync($"/api/reels/{reelId}/upscale-clips", new { upscaleTemplateId = upscaleTplId });
        up2.StatusCode.ShouldBe(HttpStatusCode.OK);
        var up2Json = await up2.Content.ReadFromJsonAsync<JsonObject>();
        up2Json!["queuedCount"]!.GetValue<int>().ShouldBe(0);
        up2Json["skippedCount"]!.GetValue<int>().ShouldBe(1);

        // 3. Wait for upscale job to finish
        for (var i = 0; i < 60; i++)
        {
            var detail = await _http.GetFromJsonAsync<JsonObject>($"/api/reels/{reelId}");
            if (detail!["slots"]![0]!["clip"]!["upscaleStatus"]!.GetValue<string>() == "Ready")
                break;
            await Task.Delay(150);
        }

        var reelAfter = await _http.GetFromJsonAsync<JsonObject>($"/api/reels/{reelId}");
        reelAfter!["slots"]![0]!["clip"]!["upscaleStatus"]!.GetValue<string>().ShouldBe("Ready");
        File.Exists(Path.Combine(_tempRoot, "upscaled", $"{clipId:N}.mp4")).ShouldBeTrue();

        // Verify gallery did NOT create a duplicate OutputClip
        var clipsRes = await _http.GetFromJsonAsync<JsonObject>($"/api/clips?materialKitId={kitId}");
        clipsRes!["items"]!.AsArray().Count.ShouldBe(1);

        // 4. Assemble with preferUpscaled = true -> silent 1080x1920 @ 0 audio
        var asmRes = await _http.PostAsJsonAsync($"/api/reels/{reelId}/assemble", new { preferUpscaled = true });
        asmRes.StatusCode.ShouldBe(HttpStatusCode.OK);

        var mp4Abs = Path.Combine(_tempRoot, "reels", reelId.ToString("N"), "silent_reel.mp4");
        var mediaTool = _factory.Services.GetRequiredService<IMediaTool>();
        var probe = await mediaTool.ProbeAsync(mp4Abs);
        probe.Width.ShouldBe(1080);
        probe.Height.ShouldBe(1920);
        probe.HasAudio.ShouldBeFalse();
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

    private static async Task GenerateSyntheticMp4Async(string outPath, string size, double durationSec, bool withAudio)
    {
        var durStr = durationSec.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
        var args = withAudio
            ? $"-y -f lavfi -i testsrc=duration={durStr}:size={size}:rate=24 -f lavfi -i sine=frequency=440:duration={durStr} -c:v libx264 -pix_fmt yuv420p -c:a aac \"{outPath}\""
            : $"-y -f lavfi -i testsrc=duration={durStr}:size={size}:rate=24 -c:v libx264 -pix_fmt yuv420p -an \"{outPath}\"";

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
        var stderr = await proc.StandardError.ReadToEndAsync();
        await proc.WaitForExitAsync();
        if (proc.ExitCode != 0)
            throw new InvalidOperationException($"Synthetic ffmpeg failed: {stderr}");
    }
}
