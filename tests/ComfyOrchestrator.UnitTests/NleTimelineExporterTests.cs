using System.Text.Json.Nodes;
using ComfyOrchestrator.Api.Features.SequenceAssembly;
using ComfyOrchestrator.Infrastructure.Persistence;
using ComfyOrchestrator.Application.Features.FilmSequences;
using ComfyOrchestrator.Domain.Entities;
using ComfyOrchestrator.Domain.Enums;
using Shouldly;
using Xunit;

namespace ComfyOrchestrator.UnitTests;

[Trait("Category", "Unit")]
public sealed class NleTimelineExporterTests
{
    [Fact]
    public void SmpteTimecode_And_RationalFrames_Compute_Accurately_At_24fps()
    {
        NleTimelineExporter.ToRationalFrames(1.5, 24.0).ShouldBe(36);
        NleTimelineExporter.FormatSmpteTimecode(0.0, 24.0).ShouldBe("00:00:00:00");
        NleTimelineExporter.FormatSmpteTimecode(1.5, 24.0).ShouldBe("00:00:01:12");
        NleTimelineExporter.FormatSmpteTimecode(62.25, 24.0).ShouldBe("00:01:02:06");
    }

    [Fact]
    public void BuildOtioAndEdl_Emit_Valid_Schemas_And_UriModes()
    {
        var mediaRoot = Path.Combine(Path.GetTempPath(), "comfy_otio_unit");
        var seqId = Guid.CreateVersion7();
        var clip1Id = Guid.CreateVersion7();
        var clip2Id = Guid.CreateVersion7();

        var seq = new FilmSequence
        {
            Id = seqId,
            ProjectId = Guid.CreateVersion7(),
            Title = "Noir Diner Cut",
            OutputProfile = "2.39:1",
            ScaleMode = SequenceScaleMode.FitLetterbox,
            TargetFps = 24.0,
            PreferUpscaled = true
        };

        var shots = new List<FilmSequenceShot>
        {
            new()
            {
                Id = Guid.CreateVersion7(),
                FilmSequenceId = seqId,
                OrderIndex = 0,
                OutputClipId = clip1Id,
                ShotCode = "SC01_010",
                DirectorNote = "Wide rain push",
                TrimStartSec = 0.5,
                TrimEndSec = 2.0,
                HoldDurationSec = 1.5,
                OutputClip = new OutputClip
                {
                    Id = clip1Id,
                    MediaType = MediaType.Video,
                    StoragePath = "clips/2026/12/a/clip.mp4",
                    UpscaledFilePath = "upscaled/a.mp4",
                    UpscaleStatus = ClipUpscaleStatus.Ready,
                    DurationMs = 3000,
                    Seed = 42,
                    Prompt = "wide rain street",
                    TemplateKey = "mock-t2v"
                }
            },
            new()
            {
                Id = Guid.CreateVersion7(),
                FilmSequenceId = seqId,
                OrderIndex = 1,
                OutputClipId = clip2Id,
                ShotCode = "SC01_020",
                TrimStartSec = 0.0,
                TrimEndSec = 0.0,
                HoldDurationSec = 2.5,
                OutputClip = new OutputClip
                {
                    Id = clip2Id,
                    MediaType = MediaType.Image,
                    StoragePath = "clips/2026/12/b/clip.png",
                    DurationMs = 0,
                    Seed = 101,
                    Prompt = "concept board still",
                    TemplateKey = "mock-t2i-image"
                }
            }
        };

        var absOtio = JsonNode.Parse(NleTimelineExporter.BuildOtioJson(seq, shots, mediaRoot, relativeUri: false))!.AsObject();
        absOtio["OTIO_SCHEMA"]!.GetValue<string>().ShouldBe("Timeline.1");
        var otioClips = absOtio["tracks"]!["children"]![0]!["children"]!.AsArray();
        otioClips.Count.ShouldBe(2);
        otioClips[0]!["media_reference"]!["target_url"]!.GetValue<string>().ShouldStartWith("file:///");
        otioClips[0]!["media_reference"]!["target_url"]!.GetValue<string>().ShouldContain("upscaled/a.mp4");
        otioClips[0]!["source_range"]!["start_time"]!["value"]!.GetValue<long>().ShouldBe(12);
        otioClips[0]!["source_range"]!["duration"]!["value"]!.GetValue<long>().ShouldBe(36);
        otioClips[1]!["source_range"]!["duration"]!["value"]!.GetValue<long>().ShouldBe(60);

        var relOtio = JsonNode.Parse(NleTimelineExporter.BuildOtioJson(seq, shots, mediaRoot, relativeUri: true))!.AsObject();
        relOtio["tracks"]!["children"]![0]!["children"]![0]!["media_reference"]!["target_url"]!.GetValue<string>()
            .ShouldBe("upscaled/a.mp4");

        var edl = NleTimelineExporter.BuildCmx3600Edl(seq, shots, mediaRoot);
        edl.ShouldContain("TITLE: Noir Diner Cut");
        edl.ShouldContain("FCM: NON-DROP FRAME");
        edl.ShouldContain("001  SC01_010 V     C        00:00:00:12 00:00:02:00 00:00:00:00 00:00:01:12");
        edl.ShouldContain("002  SC01_020 V     C        00:00:00:00 00:00:02:12 00:00:01:12 00:00:04:00");
        edl.ShouldContain("* COMMENT: Seed=42 | Wide rain push");
    }
}
