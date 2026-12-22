using ComfyOrchestrator.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ComfyOrchestrator.Infrastructure.Persistence.Configurations;

public sealed class AssetConfiguration : IEntityTypeConfiguration<Asset>
{
    public void Configure(EntityTypeBuilder<Asset> e)
    {
        e.HasKey(x => x.Id);
        e.Property(x => x.MediaType).HasConversion<string>();
        e.Property(x => x.Origin).HasConversion<string>();
        e.Property(x => x.SuggestedArchetype).HasMaxLength(64);
        e.Property(x => x.IsReusableMotionRef).HasDefaultValue(false);
        e.HasIndex(x => x.Sha256).IsUnique();
        e.HasIndex(x => new { x.MediaType, x.CreatedAt });
        e.HasOne(x => x.Project).WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.SetNull);
        e.HasOne(x => x.DerivedFromClip).WithMany().HasForeignKey(x => x.DerivedFromClipId).OnDelete(DeleteBehavior.SetNull);
        e.HasOne(x => x.DerivedFromAsset).WithMany().HasForeignKey(x => x.DerivedFromAssetId).OnDelete(DeleteBehavior.SetNull);
        e.HasOne(x => x.MaterialKit).WithMany().HasForeignKey(x => x.MaterialKitId).OnDelete(DeleteBehavior.SetNull);
        e.HasOne(x => x.SceneBoard).WithMany().HasForeignKey(x => x.SceneBoardId).OnDelete(DeleteBehavior.SetNull);
        e.HasOne(x => x.LookbookSubject).WithMany().HasForeignKey(x => x.LookbookSubjectId).OnDelete(DeleteBehavior.SetNull);
    }
}

public sealed class AssetRemoteCopyConfiguration : IEntityTypeConfiguration<AssetRemoteCopy>
{
    public void Configure(EntityTypeBuilder<AssetRemoteCopy> e)
    {
        e.HasKey(x => new { x.AssetId, x.ServerKey });
        e.HasOne(x => x.Asset).WithMany().HasForeignKey(x => x.AssetId).OnDelete(DeleteBehavior.Cascade);
    }
}
