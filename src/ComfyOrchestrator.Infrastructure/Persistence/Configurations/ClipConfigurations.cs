using ComfyOrchestrator.Domain.Entities;
using ComfyOrchestrator.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ComfyOrchestrator.Infrastructure.Persistence.Configurations;

public sealed class OutputClipConfiguration : IEntityTypeConfiguration<OutputClip>
{
    public void Configure(EntityTypeBuilder<OutputClip> e)
    {
        e.HasKey(x => x.Id);
        e.Property(x => x.Status).HasConversion<string>();
        e.Property(x => x.MediaType).HasConversion<string>().HasDefaultValue(MediaType.Video).HasSentinel((MediaType)(-1));
        e.Property(x => x.MimeType).HasDefaultValue("video/mp4");
        e.Property(x => x.ShotArchetype).HasConversion<string?>();
        e.Property(x => x.UpscaleStatus).HasConversion<string>().HasDefaultValue(ClipUpscaleStatus.None);
        e.HasIndex(x => x.JobRunId).IsUnique();
        e.HasIndex(x => new { x.Status, x.IngestedAt });
        e.HasIndex(x => new { x.ProjectId, x.IngestedAt });
        e.HasIndex(x => new { x.IngestedAt, x.Id }).IsDescending(true, true);
        e.HasIndex(x => new { x.MaterialKitId, x.ShotArchetype });
        e.HasOne(x => x.JobRun).WithOne().HasForeignKey<OutputClip>(x => x.JobRunId).OnDelete(DeleteBehavior.Restrict);
        e.HasOne(x => x.Job).WithMany().HasForeignKey(x => x.JobId).OnDelete(DeleteBehavior.Restrict);
        e.HasOne(x => x.Project).WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Cascade);
        e.HasOne(x => x.ParentClip).WithMany().HasForeignKey(x => x.ParentClipId).OnDelete(DeleteBehavior.SetNull);
        e.HasOne(x => x.MaterialKit).WithMany().HasForeignKey(x => x.MaterialKitId).OnDelete(DeleteBehavior.SetNull);
        e.HasOne<SceneBoard>().WithMany().HasForeignKey(x => x.SceneBoardId).OnDelete(DeleteBehavior.SetNull);
        e.HasOne<LookbookSubject>().WithMany().HasForeignKey(x => x.LookbookSubjectId).OnDelete(DeleteBehavior.SetNull);
    }
}
