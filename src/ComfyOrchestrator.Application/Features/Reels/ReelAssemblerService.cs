using ComfyOrchestrator.Application.Abstractions.Storage;
using ComfyOrchestrator.Application.Features.SequenceAssembly;
using ComfyOrchestrator.Domain.Entities;
using ComfyOrchestrator.Domain.Enums;

namespace ComfyOrchestrator.Application.Features.Reels;

public sealed record ReelAssemblyResult(
    string RelMp4Path,
    double ActualDurationSec);

public sealed class ReelAssemblerService(
    SequenceAssemblerService sequenceAssembler,
    IBlobStorage blobStorage)
{
    public async Task<ReelAssemblyResult> AssembleSilentReelAsync(
        ReelDraft reel,
        IReadOnlyList<ReelSlot> orderedSlots,
        bool preferUpscaled = true,
        CancellationToken ct = default)
    {
        if (orderedSlots.Count == 0)
            throw new InvalidOperationException("Cannot assemble a reel with zero slots.");

        var slotInputs = new List<SequenceSlotInput>(orderedSlots.Count);
        var leases = new List<BlobScratchLease>(orderedSlots.Count);

        try
        {
            foreach (var slot in orderedSlots)
            {
                var clip = slot.OutputClip
                    ?? throw new InvalidOperationException($"Slot {slot.OrderIndex} is missing its OutputClip.");

                var upscaledKey = !string.IsNullOrWhiteSpace(clip.UpscaledFilePath)
                    ? BlobKeys.Normalize(clip.UpscaledFilePath)
                    : null;
                var useUpscaled = preferUpscaled &&
                    clip.UpscaleStatus == ClipUpscaleStatus.Ready &&
                    upscaledKey is not null &&
                    await blobStorage.ExistsAsync(upscaledKey, ct);
                var chosenKey = useUpscaled ? upscaledKey! : BlobKeys.Normalize(clip.StoragePath);
                if (!await blobStorage.ExistsAsync(chosenKey, ct))
                    throw new FileNotFoundException($"Source clip file not found: {chosenKey}", chosenKey);

                var lease = await blobStorage.MaterializeToTempFileAsync(chosenKey, ct);
                leases.Add(lease);

                slotInputs.Add(new SequenceSlotInput(
                    OrderIndex: slot.OrderIndex,
                    AbsFilePath: lease.FilePath,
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

            return new ReelAssemblyResult(result.RelMp4Path, result.ActualDurationSec);
        }
        finally
        {
            foreach (var lease in leases)
                await lease.DisposeAsync();
        }
    }
}
