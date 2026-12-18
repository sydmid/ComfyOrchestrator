using ComfyOrchestrator.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ComfyOrchestrator.Infrastructure.Persistence.Configurations;

public sealed class ProjectConfiguration : IEntityTypeConfiguration<Project>
{
    public void Configure(EntityTypeBuilder<Project> e)
    {
        e.HasKey(x => x.Id);
    }
}

public sealed class CollectionConfiguration : IEntityTypeConfiguration<Collection>
{
    public void Configure(EntityTypeBuilder<Collection> e)
    {
        e.HasKey(x => x.Id);
        e.HasIndex(x => new { x.ProjectId, x.Name }).IsUnique();
        e.HasOne(x => x.Project).WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class CollectionClipConfiguration : IEntityTypeConfiguration<CollectionClip>
{
    public void Configure(EntityTypeBuilder<CollectionClip> e)
    {
        e.HasKey(x => new { x.CollectionId, x.ClipId });
        e.HasOne(x => x.Collection).WithMany().HasForeignKey(x => x.CollectionId).OnDelete(DeleteBehavior.Cascade);
        e.HasOne(x => x.Clip).WithMany().HasForeignKey(x => x.ClipId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class TagConfiguration : IEntityTypeConfiguration<Tag>
{
    public void Configure(EntityTypeBuilder<Tag> e)
    {
        e.HasKey(x => x.Id);
        e.Property(x => x.Name).UseCollation("NOCASE");
        e.HasIndex(x => x.Name).IsUnique();
    }
}

public sealed class ClipTagConfiguration : IEntityTypeConfiguration<ClipTag>
{
    public void Configure(EntityTypeBuilder<ClipTag> e)
    {
        e.HasKey(x => new { x.ClipId, x.TagId });
        e.HasOne(x => x.Clip).WithMany().HasForeignKey(x => x.ClipId).OnDelete(DeleteBehavior.Cascade);
        e.HasOne(x => x.Tag).WithMany().HasForeignKey(x => x.TagId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class AssetTagConfiguration : IEntityTypeConfiguration<AssetTag>
{
    public void Configure(EntityTypeBuilder<AssetTag> e)
    {
        e.HasKey(x => new { x.AssetId, x.TagId });
        e.HasOne(x => x.Asset).WithMany().HasForeignKey(x => x.AssetId).OnDelete(DeleteBehavior.Cascade);
        e.HasOne(x => x.Tag).WithMany().HasForeignKey(x => x.TagId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class SettingConfiguration : IEntityTypeConfiguration<Setting>
{
    public void Configure(EntityTypeBuilder<Setting> e)
    {
        e.HasKey(x => x.Key);
    }
}

public sealed class ConnectionEventConfiguration : IEntityTypeConfiguration<ConnectionEvent>
{
    public void Configure(EntityTypeBuilder<ConnectionEvent> e)
    {
        e.HasKey(x => x.Id);
        e.Property(x => x.State).HasConversion<string>();
        e.HasIndex(x => x.At);
    }
}
