using ComfyOrchestrator.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ComfyOrchestrator.Infrastructure.Persistence.Configurations;

public sealed class TaxonomyItemConfiguration : IEntityTypeConfiguration<TaxonomyItem>
{
    public void Configure(EntityTypeBuilder<TaxonomyItem> e)
    {
        e.HasKey(x => x.Id);
        e.Property(x => x.Domain).IsRequired().HasMaxLength(64);
        e.Property(x => x.GroupKey).IsRequired().HasMaxLength(64);
        e.Property(x => x.Code).IsRequired().HasMaxLength(64);
        e.Property(x => x.LegacyName).HasMaxLength(64);
        e.Property(x => x.DisplayNameEn).IsRequired().HasMaxLength(160);
        e.Property(x => x.DisplayNameFa).HasMaxLength(160);
        e.Property(x => x.ShortLabel).HasMaxLength(48);
        e.Property(x => x.BadgeColor).HasMaxLength(32);
        e.Property(x => x.MetadataJson).IsRequired().HasDefaultValue("{}");

        e.HasIndex(x => new { x.GroupKey, x.Code }).IsUnique();
        e.HasIndex(x => new { x.Domain, x.GroupKey, x.SortOrder });
    }
}
