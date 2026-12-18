using System.Globalization;
using System.Text;
using System.Text.Json;
using ComfyOrchestrator.Api.Infrastructure.Options;
using ComfyOrchestrator.Api.Infrastructure.Persistence;
using ComfyOrchestrator.Domain.Catalogs;
using ComfyOrchestrator.Domain.Entities;
using ComfyOrchestrator.Domain.Enums;
using Microsoft.Extensions.Options;

namespace ComfyOrchestrator.Api.Features.Reels;

public sealed record ReelBeatDto(
    int OrderIndex,
    Guid SlotId,
    Guid ClipId,
    string Archetype,
    double StartSec,
    double EndSec,
    double DurationSec,
    string TimecodeRange,
    int MaxFarsiWords,
    string VisualCue,
    string SellingPoint,
    string RtlCaptionStub);

public sealed record ReelCueSheetDto(
    Guid ReelId,
    string Title,
    Guid MaterialKitId,
    string MaterialNameEn,
    string MaterialNameFa,
    string? CtaTextFa,
    double TotalDurationSec,
    double FarsiWordsPerSec,
    int TotalMaxFarsiWords,
    IReadOnlyList<ReelBeatDto> Beats);

public sealed record CueSheetGenerationResult(
    string RelCueSheetJsonPath,
    string RelElevenLabsPromptPath,
    ReelCueSheetDto CueSheet,
    string ElevenLabsPromptMarkdown);

public sealed class ReelCueSheetGenerator(IOptions<StorageOptions> storageOptions)
{
    private static readonly JsonSerializerOptions PrettyJson = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public async Task<CueSheetGenerationResult> GenerateAsync(
        ReelDraft reel,
        MaterialKit kit,
        IReadOnlyList<ReelSlot> orderedSlots,
        CancellationToken ct = default)
    {
        var sellingPoints = JsonSerializer.Deserialize<List<string>>(kit.SellingPointsJson) ?? [];
        var beats = new List<ReelBeatDto>(orderedSlots.Count);

        var cursorSec = 0.0;
        var totalWords = 0;
        var usedClaims = new HashSet<string>(StringComparer.Ordinal);

        for (var i = 0; i < orderedSlots.Count; i++)
        {
            var slot = orderedSlots[i];
            var dur = Math.Max(0.1, Math.Round(slot.TrimEndSec - slot.TrimStartSec, 3));
            var startSec = Math.Round(cursorSec, 3);
            var endSec = Math.Round(cursorSec + dur, 3);
            cursorSec = endSec;

            var maxWords = Math.Max(3, (int)Math.Floor(dur * reel.FarsiWordsPerSec));
            totalWords += maxWords;

            var visualCue = !string.IsNullOrWhiteSpace(slot.VisualCueOverride)
                ? slot.VisualCueOverride.Trim()
                : !string.IsNullOrWhiteSpace(slot.OutputClip?.VisualCueSummary)
                    ? slot.OutputClip.VisualCueSummary!.Trim()
                    : !string.IsNullOrWhiteSpace(slot.OutputClip?.Prompt)
                        ? slot.OutputClip.Prompt.Trim()
                        : $"{slot.ShotArchetype} shot of {kit.NameEn}";

            var semanticClaim = ReelRecipeCatalog.ResolveSemanticClaim(kit, slot.ShotArchetype, sellingPoints, i, usedClaims);
            var sellingPoint = (i > 0 && slot.SellingPointIndex is int idx && idx >= 0 && idx < sellingPoints.Count && string.IsNullOrWhiteSpace(GetDedicatedClaim(kit, slot.ShotArchetype)))
                ? sellingPoints[idx]
                : (semanticClaim ?? kit.NameFa);

            var timecodeRange = $"{FormatTimecode(startSec)}–{FormatTimecode(endSec)}";
            var rtlStub = BuildRtlCaptionStub(slot.ShotArchetype, sellingPoint, kit.NameFa);

            beats.Add(new ReelBeatDto(
                OrderIndex: slot.OrderIndex,
                SlotId: slot.Id,
                ClipId: slot.OutputClipId,
                Archetype: slot.ShotArchetype.ToString(),
                StartSec: startSec,
                EndSec: endSec,
                DurationSec: dur,
                TimecodeRange: timecodeRange,
                MaxFarsiWords: maxWords,
                VisualCue: visualCue,
                SellingPoint: sellingPoint,
                RtlCaptionStub: rtlStub));
        }

        var cueSheet = new ReelCueSheetDto(
            ReelId: reel.Id,
            Title: reel.Title,
            MaterialKitId: kit.Id,
            MaterialNameEn: kit.NameEn,
            MaterialNameFa: kit.NameFa,
            CtaTextFa: kit.CtaTextFa,
            TotalDurationSec: Math.Round(cursorSec, 3),
            FarsiWordsPerSec: reel.FarsiWordsPerSec,
            TotalMaxFarsiWords: totalWords,
            Beats: beats);

        var markdown = BuildElevenLabsMarkdown(cueSheet, sellingPoints);

        var mediaRoot = Path.GetFullPath(storageOptions.Value.MediaRoot);
        var relDir = Path.Combine("reels", reel.Id.ToString("N")).Replace('\\', '/');
        var absDir = Path.Combine(mediaRoot, relDir);
        Directory.CreateDirectory(absDir);

        var relJson = $"{relDir}/cue_sheet.json";
        var relMd = $"{relDir}/elevenlabs_prompt.md";

        await File.WriteAllTextAsync(Path.Combine(absDir, "cue_sheet.json"), JsonSerializer.Serialize(cueSheet, PrettyJson), Encoding.UTF8, ct);
        await File.WriteAllTextAsync(Path.Combine(absDir, "elevenlabs_prompt.md"), markdown, Encoding.UTF8, ct);

        return new CueSheetGenerationResult(relJson, relMd, cueSheet, markdown);
    }

    private static string BuildElevenLabsMarkdown(ReelCueSheetDto sheet, List<string> sellingPoints)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"# ElevenLabs Farsi Voiceover Cue Sheet — {sheet.Title}");
        sb.AppendLine();
        sb.AppendLine($"- **Material (EN):** {sheet.MaterialNameEn}");
        sb.AppendLine($"- **Material (FA):** {sheet.MaterialNameFa}");
        sb.AppendLine($"- **Total Duration:** {sheet.TotalDurationSec.ToString("0.0", CultureInfo.InvariantCulture)}s");
        sb.AppendLine($"- **Target Speaking Pace:** {sheet.FarsiWordsPerSec.ToString("0.0", CultureInfo.InvariantCulture)} Farsi words/sec (~{sheet.TotalMaxFarsiWords} words total)");
        if (!string.IsNullOrWhiteSpace(sheet.CtaTextFa))
            sb.AppendLine($"- **CTA (FA):** {sheet.CtaTextFa}");
        if (sellingPoints.Count > 0)
            sb.AppendLine($"- **Selling Points:** {string.Join(" | ", sellingPoints)}");
        sb.AppendLine();
        sb.AppendLine("## Timecoded Visual Cues");
        sb.AppendLine();
        sb.AppendLine("| Timecode | Archetype | Word Budget | Visual Clue | Selling Point |");
        sb.AppendLine("|---|---|---|---|---|");
        foreach (var b in sheet.Beats)
        {
            var clue = b.VisualCue.Replace("|", "/").Replace("\r", " ").Replace("\n", " ");
            var sp = b.SellingPoint.Replace("|", "/").Replace("\r", " ").Replace("\n", " ");
            sb.AppendLine($"| {b.TimecodeRange} | {b.Archetype} | Max {b.MaxFarsiWords} Farsi words | {clue} | {sp} |");
        }

        sb.AppendLine();
        sb.AppendLine("## Ready-to-Paste LLM → ElevenLabs Farsi Narration Prompt");
        sb.AppendLine();
        sb.AppendLine("```text");
        sb.AppendLine($"Write a punchy, energetic, conversational Persian (Farsi) Instagram Reel voiceover script for an interior-design material: {sheet.MaterialNameFa} ({sheet.MaterialNameEn}).");
        sb.AppendLine($"Total silent video length is {sheet.TotalDurationSec.ToString("0.0", CultureInfo.InvariantCulture)} seconds (~{sheet.TotalMaxFarsiWords} Farsi words max).");
        sb.AppendLine("Tone: Warm, confident Iranian interior-architecture narrator — natural Tehran conversational Persian, zero robotic phrasing.");
        sb.AppendLine("Formatting rules for ElevenLabs:");
        sb.AppendLine("- Insert `<break time=\"0.2s\" />` between every scene cut so pacing locks to the visual beats.");
        sb.AppendLine("- Strictly respect each beat's maximum Farsi word budget.");
        sb.AppendLine("- Also output a short 5–7 word RTL Persian on-screen caption line for each beat.");
        sb.AppendLine();
        sb.AppendLine("Scene Beats:");
        foreach (var b in sheet.Beats)
        {
            sb.AppendLine($"[{b.TimecodeRange}] ({b.Archetype}, max {b.MaxFarsiWords} words) Visual: {b.VisualCue} | Key point: {b.SellingPoint}");
        }
        if (!string.IsNullOrWhiteSpace(sheet.CtaTextFa))
            sb.AppendLine($"Closing CTA to weave into the final beat: {sheet.CtaTextFa}");
        sb.AppendLine("```");
        sb.AppendLine();
        sb.AppendLine("## RTL On-Screen Caption Stubs (5–7 Words / Beat)");
        sb.AppendLine();
        foreach (var b in sheet.Beats)
            sb.AppendLine($"- **{b.TimecodeRange} ({b.Archetype}):** {b.RtlCaptionStub}");

        return sb.ToString();
    }

    private static string? GetDedicatedClaim(MaterialKit kit, ShotArchetype arch) => arch switch
    {
        ShotArchetype.HookMacro or ShotArchetype.DramaticReveal => kit.HookClaimFa,
        ShotArchetype.EdgeStrength or ShotArchetype.TortureTest => kit.DurabilityClaimFa,
        ShotArchetype.PovDemo or ShotArchetype.DetailInstall => kit.UseCaseClaimFa,
        ShotArchetype.HeroLuxury or ShotArchetype.BeforeAfterSpace => kit.LuxuryClaimFa,
        ShotArchetype.MaterialCompare or ShotArchetype.SwatchGrid or ShotArchetype.HandPickSwatch => kit.ComparisonClaimFa,
        ShotArchetype.AmbientCloser => kit.CtaTextFa,
        _ => null
    };

    private static string BuildRtlCaptionStub(ShotArchetype arch, string sellingPoint, string nameFa)
    {
        var subject = string.IsNullOrWhiteSpace(nameFa) ? "این متریال" : nameFa;
        return arch switch
        {
            ShotArchetype.HookMacro => $"بافت واقعی {subject} از نزدیک",
            ShotArchetype.DramaticReveal => $"رونمایی از {subject} در فضا",
            ShotArchetype.HeroLuxury => $"نمای لوکس اجرا با {subject}",
            ShotArchetype.BeforeAfterSpace => $"تغییر فضا با {subject}",
            ShotArchetype.PovDemo => string.IsNullOrWhiteSpace(sellingPoint) ? $"لمس کیفیت {subject}" : sellingPoint,
            ShotArchetype.DetailInstall => "اجرای دقیق و اتصالات بدون درز",
            ShotArchetype.EdgeStrength or ShotArchetype.TortureTest => string.IsNullOrWhiteSpace(sellingPoint) ? "مقاومت و دوام فوق‌العاده" : sellingPoint,
            ShotArchetype.MaterialCompare => string.IsNullOrWhiteSpace(sellingPoint) ? $"تفاوت {subject} با نمونه معمولی" : sellingPoint,
            ShotArchetype.SwatchGrid or ShotArchetype.HandPickSwatch => $"تنوع رنگ و بافت {subject}",
            ShotArchetype.AmbientCloser => string.IsNullOrWhiteSpace(sellingPoint) ? $"برای مشاوره {subject} پیام بدید" : sellingPoint,
            _ => sellingPoint
        };
    }

    private static string FormatTimecode(double sec)
    {
        var mins = (int)(sec / 60);
        var rem = sec - (mins * 60);
        return $"{mins:00}:{rem.ToString("00.0", CultureInfo.InvariantCulture)}";
    }
}
