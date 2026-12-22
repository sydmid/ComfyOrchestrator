using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using ComfyOrchestrator.Infrastructure.Media;
using ComfyOrchestrator.Infrastructure.Persistence;
using ComfyOrchestrator.Application.Abstractions.Media;
using ComfyOrchestrator.Application.Features.SequenceAssembly;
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
public sealed class SequenceAssemblyAndImageMediaTests : IAsyncLifetime
{
    private string _tempRoot = null!;
    private MockComfyServerHandle? _mock;
    private WebApplicationFactory<ComfyOrchestrator.Api.ApiEntryPoint> _factory = null!;
    private HttpClient _http = null!;

    public async ValueTask InitializeAsync()
    {
        _mock = await MockComfyServerHandle.StartAsync();
        _tempRoot = Path.Combine(Path.GetTempPath(), $"comfy_orch_m1_{Guid.NewGuid():N}");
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
    public async Task M1_T2I_ImageWorkflow_IngestsAsImage_ServesPngMime_AndPromotesToAsset()
    {
        var fixturesDir = FindFixturesDir();
        var tplRes = await _http.PostAsJsonAsync("/api/templates/import", new
        {
            workflowJson = await File.ReadAllTextAsync(Path.Combine(fixturesDir, "mock_t2i_image.api.json")),
            descriptorJson = await File.ReadAllTextAsync(Path.Combine(fixturesDir, "mock_t2i_image.descriptor.json")),
            activate = true
        });
        tplRes.StatusCode.ShouldBe(HttpStatusCode.Created);
        var tplId = Guid.Parse((await tplRes.Content.ReadFromJsonAsync<JsonObject>())!["id"]!.GetValue<string>());

        var jobRes = await _http.PostAsJsonAsync("/api/jobs", new
        {
            templateId = tplId,
            @params = new { prompt = "chiaroscuro noir hallway concept", seed = 777, steps = 6, aspect_ratio = "16:9", megapixels = 1.0 }
        });
        jobRes.StatusCode.ShouldBe(HttpStatusCode.Created);
        var jobId = Guid.Parse((await jobRes.Content.ReadFromJsonAsync<JsonObject>())!["id"]!.GetValue<string>());

        for (var i = 0; i < 60; i++)
        {
            var j = await _http.GetFromJsonAsync<JsonObject>($"/api/jobs/{jobId}");
            if (j?["state"]?.GetValue<string>() == "Completed")
                break;
            await Task.Delay(150);
        }

        var clipsRes = await _http.GetFromJsonAsync<JsonObject>("/api/clips?mediaType=Image");
        var items = clipsRes!["items"]!.AsArray();
        items.Count.ShouldBe(1);

        var clip = items[0]!.AsObject();
        var clipId = clip["id"]!.GetValue<string>();
        clip["mediaType"]!.GetValue<string>().ShouldBe("Image");
        clip["mimeType"]!.GetValue<string>().ShouldBe("image/png");
        clip["durationMs"]!.GetValue<int>().ShouldBe(0);
        clip["width"]!.GetValue<int>().ShouldBeGreaterThan(0);

        // Both /media and backward-compat /video serve image/png
        var mediaResp = await _http.GetAsync($"/api/clips/{clipId}/media");
        mediaResp.StatusCode.ShouldBe(HttpStatusCode.OK);
        mediaResp.Content.Headers.ContentType!.MediaType.ShouldBe("image/png");

        var videoCompatResp = await _http.GetAsync($"/api/clips/{clipId}/video");
        videoCompatResp.StatusCode.ShouldBe(HttpStatusCode.OK);
        videoCompatResp.Content.Headers.ContentType!.MediaType.ShouldBe("image/png");

        // extract-frame rejects still image cleanly
        var extractRes = await _http.PostAsJsonAsync($"/api/clips/{clipId}/extract-frame", new { atMs = 0 });
        extractRes.StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        // promote-asset creates reusable Image Asset
        var promoteRes = await _http.PostAsync($"/api/clips/{clipId}/promote-asset", null);
        promoteRes.StatusCode.ShouldBe(HttpStatusCode.Created);
        var assetJson = await promoteRes.Content.ReadFromJsonAsync<JsonObject>();
        assetJson!["mediaType"]!.GetValue<string>().ShouldBe("Image");
        assetJson["derivedFromClipId"]!.GetValue<string>().ShouldBe(clipId);
    }

    [Fact]
    public async Task M1_SequenceAssembler_Supports239FitLetterbox_MixedStillAndVideo_AndBurnInSlate()
    {
        var vidPath = Path.Combine(_tempRoot, "shot_video.mp4");
        var imgPath = Path.Combine(_tempRoot, "shot_still.png");
        await RunFfmpegAsync($"-y -f lavfi -i testsrc=duration=2.0:size=320x240:rate=24 -c:v libx264 -pix_fmt yuv420p -an \"{vidPath}\"");
        await RunFfmpegAsync($"-y -f lavfi -i color=c=0x224488:s=320x180 -frames:v 1 \"{imgPath}\"");

        using var scope = _factory.Services.CreateScope();
        var assembler = scope.ServiceProvider.GetRequiredService<SequenceAssemblerService>();
        var mediaTool = scope.ServiceProvider.GetRequiredService<IMediaTool>();

        var result239 = await assembler.AssembleAsync(
            new SequenceAssemblyRequest(
                OutputRelDir: "test-seq/239",
                OutputFileName: "animatic_239.mp4",
                OutputProfile: SequenceOutputProfile.Anamorphic239,
                ScaleMode: SequenceScaleMode.FitLetterbox,
                BurnInSlate: true,
                StripAudio: true),
            [
                new SequenceSlotInput(0, vidPath, MediaType.Video, 2.0, 0.0, 1.2, 1.2, "SC01_010", 101, "mock-t2v"),
                new SequenceSlotInput(1, imgPath, MediaType.Image, 0.0, 0.0, 0.0, 1.5, "SC01_020", 202, "mock-t2i-image")
            ]);

        result239.Width.ShouldBe(1920);
        result239.Height.ShouldBe(804);
        result239.ActualDurationSec.ShouldBeInRange(2.5, 2.9);

        var blobStorage = scope.ServiceProvider.GetRequiredService<ComfyOrchestrator.Application.Abstractions.Storage.IBlobStorage>();
        await using var lease239 = await blobStorage.MaterializeToTempFileAsync(result239.RelMp4Path);
        var probe239 = await mediaTool.ProbeAsync(lease239.FilePath);
        probe239.Width.ShouldBe(1920);
        probe239.Height.ShouldBe(804);
        probe239.Fps.ShouldBeInRange(23.9, 24.1);
        probe239.HasAudio.ShouldBeFalse();

        var result169 = await assembler.AssembleAsync(
            new SequenceAssemblyRequest(
                OutputRelDir: "test-seq/169",
                OutputFileName: "animatic_169.mp4",
                OutputProfile: SequenceOutputProfile.CinemaFlat16x9,
                ScaleMode: SequenceScaleMode.FillCrop,
                BurnInSlate: false,
                StripAudio: true),
            [
                new SequenceSlotInput(0, vidPath, MediaType.Video, 2.0, 0.0, 1.0, 1.0, "SC02_010")
            ]);

        result169.Width.ShouldBe(1920);
        result169.Height.ShouldBe(1080);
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
