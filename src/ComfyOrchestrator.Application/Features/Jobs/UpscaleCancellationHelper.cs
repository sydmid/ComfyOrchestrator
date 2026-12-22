using ComfyOrchestrator.Application.Abstractions.Events;
using ComfyOrchestrator.Application.Abstractions.Persistence;
using ComfyOrchestrator.Application.Abstractions.Storage;
using ComfyOrchestrator.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace ComfyOrchestrator.Application.Features.Jobs;

public static class UpscaleCancellationHelper
{
    public static async Task ResetCancelledUpscaleAsync(
        IStudioDbContext db,
        IStudioEventBus bus,
        IBlobStorage blobStorage,
        Guid clipId,
        CancellationToken ct)
    {
        var clip = await db.OutputClips.FirstOrDefaultAsync(c => c.Id == clipId, ct);
        if (clip is null) return;

        var hasValidUpscaled = !string.IsNullOrWhiteSpace(clip.UpscaledFilePath)
            && await blobStorage.ExistsAsync(BlobKeys.Normalize(clip.UpscaledFilePath), ct);
        clip.UpscaleStatus = hasValidUpscaled ? ClipUpscaleStatus.Ready : ClipUpscaleStatus.None;
        clip.UpscaleJobId = null;
        await db.SaveChangesAsync(ct);

        await bus.PublishClipUpscaledAsync(new ClipUpscaledEvent(
            bus.NextSeq(),
            clip.Id,
            clip.UpscaleStatus.ToString(),
            hasValidUpscaled ? clip.UpscaledWidth : null,
            hasValidUpscaled ? clip.UpscaledHeight : null,
            null), ct);
    }
}
