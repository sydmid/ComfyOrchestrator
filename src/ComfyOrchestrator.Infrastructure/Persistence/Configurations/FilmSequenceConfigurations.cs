using ComfyOrchestrator.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ComfyOrchestrator.Infrastructure.Persistence.Configurations;

public sealed class FilmSequenceConfiguration : IEntityTypeConfiguration<FilmSequence>
{
    public void Configure(EntityTypeBuilder<FilmSequence> e)
    {
        e.HasKey(x => x.Id);
        e.Property(x => x.ScaleMode).HasConversion<string>();
        e.Property(x => x.Status).HasConversion<string>();
        e.HasIndex(x => new { x.ProjectId, x.CreatedAt });
        e.HasOne(x => x.Project).WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Cascade);
        e.HasOne(x => x.SceneBoard).WithMany().HasForeignKey(x => x.SceneBoardId).OnDelete(DeleteBehavior.SetNull);
    }
}

public sealed class FilmSequenceShotConfiguration : IEntityTypeConfiguration<FilmSequenceShot>
{
    public void Configure(EntityTypeBuilder<FilmSequenceShot> e)
    {
        e.HasKey(x => x.Id);
        e.HasIndex(x => new { x.FilmSequenceId, x.OrderIndex });
        e.HasOne(x => x.FilmSequence).WithMany(s => s.Shots).HasForeignKey(x => x.FilmSequenceId).OnDelete(DeleteBehavior.Cascade);
        e.HasOne(x => x.OutputClip).WithMany().HasForeignKey(x => x.OutputClipId).OnDelete(DeleteBehavior.Restrict);
    }
}
