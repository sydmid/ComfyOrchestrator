using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using ComfyOrchestrator.Infrastructure.Media;
using ComfyOrchestrator.Infrastructure.Persistence;
using ComfyOrchestrator.Infrastructure.Storage;
using ComfyOrchestrator.Application.Abstractions.Media;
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
public sealed class FilmSequenceIntegrationTests : IAsyncLifetime
{
    private string _tempRoot = null!;
    private MockComfyServerHandle? _mock;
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
    public async Task M4_FilmSequence_MixedVideoAndStill_SelectiveUpscale_Assemble239BurnIn_AndExportNle()
    {
        var fixturesDir = FindFixturesDir();
        var upscaleTpl = await (await _http.PostAsJsonAsync("/api/templates/import", new
        {
            workflowJson = await File.ReadAllTextAsync(Path.Combine(fixturesDir, "mock_i2v.api.json")),
            descriptorJson = await File.ReadAllTextAsync(Path.Combine(fixturesDir, "mock_i2v.descriptor.json")),
            activate = true
        })).Content.ReadFromJsonAsync<JsonObject>();
        var upscaleTplId = Guid.Parse(upscaleTpl!["id"]!.GetValue<string>());

        var sbRes = await _http.PostAsJsonAsync("/api/scene-boards", new
        {
            title = "Opening Sequence",
            sceneNumber = "SC01",
            defaultOutputProfile = "2.39:1"
        });
        var sbId = Guid.Parse((await sbRes.Content.ReadFromJsonAsync<JsonObject>())!["id"]!.GetValue<string>());

        Guid vidClipId;
        Guid imgClipId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StudioDbContext>();
            var now = DateTimeOffset.UtcNow;

            vidClipId = Guid.CreateVersion7();
            var vidRel = $"clips/m4/{vidClipId:N}.mp4";
            var vidAbs = Path.Combine(_tempRoot, vidRel);
            Directory.CreateDirectory(Path.GetDirectoryName(vidAbs)!);
            await RunFfmpegAsync($"-y -f lavfi -i testsrc=duration=2.5:size=320x240:rate=24 -f lavfi -i sine=frequency=440:duration=2.5 -c:v libx264 -pix_fmt yuv420p -c:a aac \"{vidAbs}\"");

            var j1 = new Job { Id = Guid.CreateVersion7(), ProjectId = StorageInitializer.DefaultProjectId, TemplateId = upscaleTplId, ParamsJson = "{}", State = JobState.Completed, QueueOrder = 1024, SceneBoardId = sbId, ShotCode = "SC01_010", CreatedAt = now, UpdatedAt = now };
            var r1 = new JobRun { Id = Guid.CreateVersion7(), JobId = j1.Id, AttemptNo = 1, ServerKey = "mock", ClientId = "mock", PromptId = Guid.NewGuid().ToString("N"), State = JobRunState.Succeeded, ResolvedWorkflowJson = "{}" };
            db.Jobs.Add(j1);
            db.JobRuns.Add(r1);
            db.OutputClips.Add(new OutputClip
            {
                Id = vidClipId, JobId = j1.Id, JobRunId = r1.Id, ProjectId = StorageInitializer.DefaultProjectId,
                Status = ClipStatus.Approved, StatusChangedAt = now, StoragePath = vidRel, PosterPath = vidRel,
                MediaType = MediaType.Video, MimeType = "video/mp4",
                Sha256 = Guid.NewGuid().ToString("N"), SizeBytes = new FileInfo(vidAbs).Length,
                DurationMs = 2500, Width = 320, Height = 240, Fps = 24, VideoCodec = "h264", HasAudio = true,
                Prompt = "Alley tracking shot", Seed = 101, TemplateKey = "mock-i2v", TemplateVersion = 1,
                SourceFile = "vid.mp4", SceneBoardId = sbId, ShotCode = "SC01_010", IngestedAt = now
            });

            imgClipId = Guid.CreateVersion7();
            var imgRel = $"clips/m4/{imgClipId:N}.png";
            var imgAbs = Path.Combine(_tempRoot, imgRel);
            await RunFfmpegAsync($"-y -f lavfi -i color=c=0x112244:s=320x180 -frames:v 1 \"{imgAbs}\"");

            var j2 = new Job { Id = Guid.CreateVersion7(), ProjectId = StorageInitializer.DefaultProjectId, TemplateId = upscaleTplId, ParamsJson = "{}", State = JobState.Completed, QueueOrder = 2048, SceneBoardId = sbId, ShotCode = "SC01_020", CreatedAt = now, UpdatedAt = now };
            var r2 = new JobRun { Id = Guid.CreateVersion7(), JobId = j2.Id, AttemptNo = 1, ServerKey = "mock", ClientId = "mock", PromptId = Guid.NewGuid().ToString("N"), State = JobRunState.Succeeded, ResolvedWorkflowJson = "{}" };
            db.Jobs.Add(j2);
            db.JobRuns.Add(r2);
            db.OutputClips.Add(new OutputClip
            {
                Id = imgClipId, JobId = j2.Id, JobRunId = r2.Id, ProjectId = StorageInitializer.DefaultProjectId,
                Status = ClipStatus.Approved, StatusChangedAt = now, StoragePath = imgRel, PosterPath = imgRel,
                MediaType = MediaType.Image, MimeType = "image/png",
                Sha256 = Guid.NewGuid().ToString("N"), SizeBytes = new FileInfo(imgAbs).Length,
                DurationMs = 0, Width = 320, Height = 180, Fps = 0, VideoCodec = "png", HasAudio = false,
                Prompt = "Noir concept frame", Seed = 202, TemplateKey = "mock-t2i-image", TemplateVersion = 1,
                SourceFile = "img.png", SceneBoardId = sbId, ShotCode = "SC01_020", IngestedAt = now
            });

            await db.SaveChangesAsync();
        }

        // 1. Create FilmSequence seeded from SceneBoard
        var createRes = await _http.PostAsJsonAsync("/api/film-sequences", new
        {
            title = "SC01 Animatic Cut",
            sceneBoardId = sbId,
            outputProfile = "2.39:1",
            scaleMode = "FitLetterbox",
            burnInSlate = true,
            preferUpscaled = true
        });
        createRes.StatusCode.ShouldBe(HttpStatusCode.Created);
        var created = await createRes.Content.ReadFromJsonAsync<JsonObject>();
        var seqId = Guid.Parse(created!["id"]!.GetValue<string>());

        // 2. Put explicit shots (1.5s video trim + 1.2s still hold)
        var putRes = await _http.PutAsJsonAsync($"/api/film-sequences/{seqId}", new
        {
            shots = new object[]
            {
                new { outputClipId = vidClipId, shotCode = "SC01_010", directorNote = "Hold rain", trimStartSec = 0.0, trimEndSec = 1.5, holdDurationSec = 1.5 },
                new { outputClipId = imgClipId, shotCode = "SC01_020", directorNote = "Storyboard card", trimStartSec = 0.0, trimEndSec = 0.0, holdDurationSec = 1.2 }
            }
        });
        putRes.StatusCode.ShouldBe(HttpStatusCode.OK);

        // 3. Selective upscale -> queues only the 1 video shot, skips still image cleanly
        var upRes = await _http.PostAsJsonAsync($"/api/film-sequences/{seqId}/upscale-shots", new { upscaleTemplateId = upscaleTplId });
        upRes.StatusCode.ShouldBe(HttpStatusCode.OK);
        var upJson = await upRes.Content.ReadFromJsonAsync<JsonObject>();
        upJson!["queuedCount"]!.GetValue<int>().ShouldBe(1);

        for (var i = 0; i < 60; i++)
        {
            var detail = await _http.GetFromJsonAsync<JsonObject>($"/api/film-sequences/{seqId}");
            if (detail!["shots"]![0]!["clip"]!["upscaleStatus"]!.GetValue<string>() == "Ready")
                break;
            await Task.Delay(150);
        }

        // 4. Assemble 2.39:1 FitLetterbox + BurnInSlate (-an)
        var asmRes = await _http.PostAsJsonAsync($"/api/film-sequences/{seqId}/assemble", new { preferUpscaled = true, burnInSlate = true });
        asmRes.StatusCode.ShouldBe(HttpStatusCode.OK);
        var assembled = await asmRes.Content.ReadFromJsonAsync<JsonObject>();
        assembled!["status"]!.GetValue<string>().ShouldBe("Ready");

        var mp4Abs = Path.Combine(_tempRoot, "sequences", seqId.ToString("N"), "animatic.mp4");
        File.Exists(mp4Abs).ShouldBeTrue();

        var mediaTool = _factory.Services.GetRequiredService<IMediaTool>();
        var probe = await mediaTool.ProbeAsync(mp4Abs);
        probe.Width.ShouldBe(1920);
        probe.Height.ShouldBe(804);
        probe.HasAudio.ShouldBeFalse();
        (probe.DurationMs / 1000.0).ShouldBeInRange(2.5, 2.9);

        // 5. Verify video endpoint + OTIO (absolute & relative) + EDL + shotlist JSON
        var videoResp = await _http.GetAsync($"/api/film-sequences/{seqId}/video");
        videoResp.StatusCode.ShouldBe(HttpStatusCode.OK);
        videoResp.Content.Headers.ContentType!.MediaType.ShouldBe("video/mp4");

        var otioAbs = await _http.GetStringAsync($"/api/film-sequences/{seqId}/export.otio");
        otioAbs.ShouldContain("\"OTIO_SCHEMA\": \"Timeline.1\"");
        otioAbs.ShouldContain("file:///");
        otioAbs.ShouldContain("upscaled/");

        var otioRel = await _http.GetStringAsync($"/api/film-sequences/{seqId}/export.otio?uriMode=relative");
        otioRel.ShouldContain($"upscaled/{vidClipId:N}.mp4");
        otioRel.ShouldNotContain("file:///");

        var edl = await _http.GetStringAsync($"/api/film-sequences/{seqId}/export.edl");
        edl.ShouldContain("TITLE: SC01 Animatic Cut");
        edl.ShouldContain("001  SC01_010 V     C");
        edl.ShouldContain("002  SC01_020 V     C");

        var shotList = await _http.GetFromJsonAsync<JsonObject>($"/api/film-sequences/{seqId}/export-shotlist.json");
        shotList!["shots"]!.AsArray().Count.ShouldBe(2);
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
        await stdoutTask;
        var stderr = await stderrTask;
        if (proc.ExitCode != 0)
            throw new InvalidOperationException($"ffmpeg failed ({proc.ExitCode}): {stderr}");
    }
}
