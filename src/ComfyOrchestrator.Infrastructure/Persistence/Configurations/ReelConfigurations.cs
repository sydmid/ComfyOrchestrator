using ComfyOrchestrator.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ComfyOrchestrator.Infrastructure.Persistence.Configurations;

public sealed class ReelDraftConfiguration : IEntityTypeConfiguration<ReelDraft>
{
    public void Configure(EntityTypeBuilder<ReelDraft> e)
    {
        e.HasKey(x => x.Id);
        e.Property(x => x.Status).HasConversion<string>();
        e.HasIndex(x => new { x.MaterialKitId, x.CreatedAt });
        e.HasOne(x => x.MaterialKit).WithMany().HasForeignKey(x => x.MaterialKitId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class ReelSlotConfiguration : IEntityTypeConfiguration<ReelSlot>
{
    public void Configure(EntityTypeBuilder<ReelSlot> e)
    {
        e.HasKey(x => x.Id);
        e.Property(x => x.ShotArchetype).HasMaxLength(64);
        e.HasIndex(x => new { x.ReelDraftId, x.OrderIndex });
        e.HasOne(x => x.ReelDraft).WithMany(d => d.Slots).HasForeignKey(x => x.ReelDraftId).OnDelete(DeleteBehavior.Cascade);
        e.HasOne(x => x.OutputClip).WithMany().HasForeignKey(x => x.OutputClipId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class ReelRecipeEntityConfiguration : IEntityTypeConfiguration<ReelRecipeEntity>
{
    public void Configure(EntityTypeBuilder<ReelRecipeEntity> e)
    {
        e.HasKey(x => x.Id);
        e.Property(x => x.Slug).IsRequired().HasMaxLength(64);
        e.Property(x => x.Name).IsRequired().HasMaxLength(160);
        e.Property(x => x.Description).IsRequired().HasMaxLength(500);
        e.Property(x => x.StepsJson).IsRequired().HasDefaultValue("[]");
        e.HasIndex(x => x.Slug).IsUnique();
    }
}
