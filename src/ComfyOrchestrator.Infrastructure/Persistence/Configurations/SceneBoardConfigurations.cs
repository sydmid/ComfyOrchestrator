using ComfyOrchestrator.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ComfyOrchestrator.Infrastructure.Persistence.Configurations;

public sealed class SceneBoardConfiguration : IEntityTypeConfiguration<SceneBoard>
{
    public void Configure(EntityTypeBuilder<SceneBoard> e)
    {
        e.HasKey(x => x.Id);
        e.HasIndex(x => x.Slug).IsUnique();
        e.HasOne(x => x.Project).WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class LookbookSubjectConfiguration : IEntityTypeConfiguration<LookbookSubject>
{
    public void Configure(EntityTypeBuilder<LookbookSubject> e)
    {
        e.HasKey(x => x.Id);
        e.Property(x => x.Kind).HasConversion<string>();
        e.HasIndex(x => new { x.ProjectId, x.Slug });
        e.HasOne(x => x.Project).WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Cascade);
        e.HasOne(x => x.SceneBoard).WithMany(s => s.Lookbooks).HasForeignKey(x => x.SceneBoardId).OnDelete(DeleteBehavior.SetNull);
        e.HasOne(x => x.PrimaryReferenceAsset).WithMany().HasForeignKey(x => x.PrimaryReferenceAssetId).OnDelete(DeleteBehavior.SetNull);
    }
}
