using ComfyOrchestrator.Domain.Catalogs;
using ComfyOrchestrator.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace ComfyOrchestrator.Infrastructure.Persistence;

public sealed record TaxonomySeedResult(int AddedCount, int ExistingCount);

public static class TaxonomyBaseFeeder
{
    public static async Task<TaxonomySeedResult> EnsureSeededAsync(
        StudioDbContext db,
        TimeProvider timeProvider,
        CancellationToken ct = default)
    {
        var existingPairs = await db.TaxonomyItems
            .AsNoTracking()
            .Select(t => new { t.GroupKey, t.Code })
            .ToListAsync(ct);

        var existingSet = existingPairs
            .Select(x => (GroupKey: x.GroupKey.ToLowerInvariant(), Code: x.Code.ToLowerInvariant()))
            .ToHashSet();

        var now = timeProvider.GetUtcNow();
        var added = 0;
        var existing = 0;

        foreach (var seed in TaxonomyBaseDefaults.All)
        {
            var key = (seed.GroupKey.ToLowerInvariant(), seed.Code.ToLowerInvariant());
            if (existingSet.Contains(key))
            {
                existing++;
                continue;
            }

            db.TaxonomyItems.Add(new TaxonomyItem
            {
                Id = Guid.CreateVersion7(),
                Domain = seed.Domain,
                GroupKey = seed.GroupKey,
                Code = seed.Code,
                LegacyName = seed.LegacyName,
                LegacyIntId = seed.LegacyIntId,
                DisplayNameEn = seed.DisplayNameEn,
                DisplayNameFa = seed.DisplayNameFa,
                ShortLabel = seed.ShortLabel,
                BadgeColor = seed.BadgeColor,
                SortOrder = seed.SortOrder,
                IsSystem = true,
                IsActive = true,
                MetadataJson = seed.MetadataJson,
                CreatedAt = now,
                UpdatedAt = now
            });
            existingSet.Add(key);
            added++;
        }

        if (added > 0)
            await db.SaveChangesAsync(ct);

        return new TaxonomySeedResult(added, existing);
    }
}
