using ComfyOrchestrator.Api.Features.SequenceAssembly;
using ComfyOrchestrator.Infrastructure.Persistence;
using ComfyOrchestrator.Application.Features.SequenceAssembly;
using ComfyOrchestrator.Application.Options;
using ComfyOrchestrator.Domain.Entities;
using ComfyOrchestrator.Domain.Enums;
using Microsoft.Extensions.Options;

namespace ComfyOrchestrator.Api.Features.Reels;

public sealed record ReelAssemblyResult(
    string RelMp4Path,
    string AbsMp4Path,
    double ActualDurationSec);

public sealed class ReelAssemblerService(
    SequenceAssemblerService sequenceAssembler,
    IOptions<StorageOptions> storageOptions)
{
    public async Task<ReelAssemblyResult> AssembleSilentReelAsync(
        ReelDraft reel,
        IReadOnlyList<ReelSlot> orderedSlots,
        bool preferUpscaled = true,
        CancellationToken ct = default)
    {
        if (orderedSlots.Count == 0)
            throw new InvalidOperationException("Cannot assemble a reel with zero slots.");

        var mediaRoot = Path.GetFullPath(storageOptions.Value.MediaRoot);
        var slotInputs = new List<SequenceSlotInput>(orderedSlots.Count);

        foreach (var slot in orderedSlots)
        {
            var clip = slot.OutputClip
                ?? throw new InvalidOperationException($"Slot {slot.OrderIndex} is missing its OutputClip.");

            var useUpscaled = preferUpscaled &&
                clip.UpscaleStatus == ClipUpscaleStatus.Ready &&
                !string.IsNullOrWhiteSpace(clip.UpscaledFilePath) &&
                File.Exists(Path.Combine(mediaRoot, clip.UpscaledFilePath));
            var absClipPath = Path.Combine(mediaRoot, useUpscaled ? clip.UpscaledFilePath! : clip.StoragePath);
            if (!File.Exists(absClipPath))
                throw new FileNotFoundException($"Source clip file not found: {clip.StoragePath}", absClipPath);

            slotInputs.Add(new SequenceSlotInput(
                OrderIndex: slot.OrderIndex,
                AbsFilePath: absClipPath,
                MediaType: clip.MediaType,
                ClipDurationSec: clip.DurationMs / 1000.0,
                TrimStartSec: slot.TrimStartSec,
                TrimEndSec: slot.TrimEndSec,
                HoldDurationSec: Math.Max(0.2, slot.TrimEndSec - slot.TrimStartSec),
                ShotLabel: $"#{slot.OrderIndex + 1} {slot.ShotArchetype}",
                Seed: clip.Seed,
                TemplateKey: clip.TemplateKey));
        }

        var result = await sequenceAssembler.AssembleAsync(
            new SequenceAssemblyRequest(
                OutputRelDir: $"reels/{reel.Id:N}",
                OutputFileName: "silent_reel.mp4",
                OutputProfile: SequenceOutputProfile.InstagramVerticalReel,
                ScaleMode: SequenceScaleMode.FillCrop,
                BurnInSlate: false,
                StripAudio: true),
            slotInputs,
            ct);

        return new ReelAssemblyResult(result.RelMp4Path, result.AbsMp4Path, result.ActualDurationSec);
    }
}
