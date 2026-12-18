using ComfyOrchestrator.Domain.Entities;
using ComfyOrchestrator.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace ComfyOrchestrator.Infrastructure.Persistence.Configurations;

public sealed class BatchConfiguration : IEntityTypeConfiguration<Batch>
{
    public void Configure(EntityTypeBuilder<Batch> e)
    {
        e.HasKey(x => x.Id);
        e.HasOne(x => x.Project).WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Cascade);
        e.HasOne(x => x.Template).WithMany().HasForeignKey(x => x.TemplateId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class JobConfiguration : IEntityTypeConfiguration<Job>
{
    public static JobState ParseJobState(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return JobState.Failed;
        if (string.Equals(raw, "Succeeded", StringComparison.OrdinalIgnoreCase))
            return JobState.Completed;
        return Enum.TryParse<JobState>(raw, ignoreCase: true, out var parsed)
            ? parsed
            : JobState.Failed;
    }

    public void Configure(EntityTypeBuilder<Job> e)
    {
        e.HasKey(x => x.Id);
        var stateConverter = new ValueConverter<JobState, string>(
            v => v.ToString(),
            raw => ParseJobState(raw));
        e.Property(x => x.State).HasConversion(stateConverter);
        e.Property(x => x.FailureKind).HasConversion<string?>();
        e.Property(x => x.ShotArchetype).HasMaxLength(64);
        e.HasIndex(x => new { x.State, x.QueueOrder });
        e.HasIndex(x => x.BatchId);
        e.HasOne(x => x.Project).WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Cascade);
        e.HasOne(x => x.Batch).WithMany().HasForeignKey(x => x.BatchId).OnDelete(DeleteBehavior.SetNull);
        e.HasOne(x => x.Template).WithMany().HasForeignKey(x => x.TemplateId).OnDelete(DeleteBehavior.Restrict);
        e.HasOne(x => x.ParentClip).WithMany().HasForeignKey(x => x.ParentClipId).OnDelete(DeleteBehavior.SetNull);
        e.HasOne(x => x.MaterialKit).WithMany().HasForeignKey(x => x.MaterialKitId).OnDelete(DeleteBehavior.SetNull);
        e.HasOne<SceneBoard>().WithMany().HasForeignKey(x => x.SceneBoardId).OnDelete(DeleteBehavior.SetNull);
        e.HasOne<LookbookSubject>().WithMany().HasForeignKey(x => x.LookbookSubjectId).OnDelete(DeleteBehavior.SetNull);
    }
}

public sealed class JobAssetConfiguration : IEntityTypeConfiguration<JobAsset>
{
    public void Configure(EntityTypeBuilder<JobAsset> e)
    {
        e.HasKey(x => new { x.JobId, x.Role, x.Ordinal });
        e.HasOne(x => x.Job).WithMany(j => j.Assets).HasForeignKey(x => x.JobId).OnDelete(DeleteBehavior.Cascade);
        e.HasOne(x => x.Asset).WithMany().HasForeignKey(x => x.AssetId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class JobRunConfiguration : IEntityTypeConfiguration<JobRun>
{
    public void Configure(EntityTypeBuilder<JobRun> e)
    {
        e.HasKey(x => x.Id);
        e.Property(x => x.State).HasConversion<string>();
        e.HasIndex(x => x.PromptId).IsUnique();
        e.HasIndex(x => new { x.JobId, x.AttemptNo }).IsUnique();
        e.HasOne(x => x.Job).WithMany(j => j.Runs).HasForeignKey(x => x.JobId).OnDelete(DeleteBehavior.Cascade);
    }
}
