using ComfyOrchestrator.Api.Infrastructure.Persistence;
using ComfyOrchestrator.Domain.Catalogs;
using ComfyOrchestrator.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace ComfyOrchestrator.Api.Features.Presets;

public static class BuiltInFilmPresets
{
    public static async Task EnsureSeededAsync(StudioDbContext db, TimeProvider timeProvider, CancellationToken ct = default)
    {
        var existing = await db.PromptPresets
            .AsNoTracking()
            .Select(p => new { p.Category, p.Key })
            .ToListAsync(ct);

        var existingSet = existing.Select(x => (x.Category, x.Key)).ToHashSet();
        var now = timeProvider.GetUtcNow();
        var added = false;

        foreach (var s in BuiltInFilmPresetCatalog.All)
        {
            if (existingSet.Contains((s.Category, s.Key)))
                continue;

            db.PromptPresets.Add(new PromptPreset
            {
                Id = Guid.CreateVersion7(),
                PackKey = s.PackKey,
                Category = s.Category,
                Key = s.Key,
                Label = s.Label,
                PromptFragment = s.PromptFragment,
                CameraMetaJson = s.CameraMetaJson,
                IsBuiltIn = true,
                SortOrder = s.SortOrder,
                CreatedAt = now
            });
            added = true;
        }

        if (added)
            await db.SaveChangesAsync(ct);
    }
}
