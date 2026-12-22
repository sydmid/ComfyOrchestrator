using ComfyOrchestrator.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ComfyOrchestrator.Infrastructure.Persistence.Configurations;

public sealed class PipelineGraphConfiguration : IEntityTypeConfiguration<PipelineGraph>
{
    public void Configure(EntityTypeBuilder<PipelineGraph> e)
    {
        e.HasKey(x => x.Id);
        e.Property(x => x.Name).HasMaxLength(200);
        e.Property(x => x.Scope).HasConversion<string>().HasMaxLength(32);
        e.HasIndex(x => new { x.Scope, x.DeletedAt, x.UpdatedAt });
        e.HasIndex(x => x.SceneBoardId);
        e.HasIndex(x => x.MaterialKitId);
        e.HasOne(x => x.Project).WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Cascade);
        e.HasOne(x => x.SceneBoard).WithMany().HasForeignKey(x => x.SceneBoardId).OnDelete(DeleteBehavior.SetNull);
        e.HasOne(x => x.MaterialKit).WithMany().HasForeignKey(x => x.MaterialKitId).OnDelete(DeleteBehavior.SetNull);
        e.HasOne(x => x.ReelDraft).WithMany().HasForeignKey(x => x.ReelDraftId).OnDelete(DeleteBehavior.SetNull);
        e.HasOne(x => x.FilmSequence).WithMany().HasForeignKey(x => x.FilmSequenceId).OnDelete(DeleteBehavior.SetNull);
    }
}

public sealed class PipelineRunConfiguration : IEntityTypeConfiguration<PipelineRun>
{
    public void Configure(EntityTypeBuilder<PipelineRun> e)
    {
        e.HasKey(x => x.Id);
        e.Property(x => x.Mode).HasConversion<string>().HasMaxLength(32);
        e.Property(x => x.Status).HasConversion<string>().HasMaxLength(32);
        e.Property(x => x.TargetNodeId).HasMaxLength(128);
        e.HasIndex(x => new { x.PipelineGraphId, x.CreatedAt });
        e.HasIndex(x => new { x.Status, x.CreatedAt });
        e.HasIndex(x => x.BatchId);
        e.HasOne(x => x.PipelineGraph).WithMany(g => g.Runs).HasForeignKey(x => x.PipelineGraphId).OnDelete(DeleteBehavior.Cascade);
        e.HasOne(x => x.Project).WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Cascade);
        e.HasOne(x => x.Batch).WithMany().HasForeignKey(x => x.BatchId).OnDelete(DeleteBehavior.SetNull);
    }
}

public sealed class PipelineNodeRunConfiguration : IEntityTypeConfiguration<PipelineNodeRun>
{
    public void Configure(EntityTypeBuilder<PipelineNodeRun> e)
    {
        e.HasKey(x => x.Id);
        e.Property(x => x.NodeId).HasMaxLength(128);
        e.Property(x => x.NodeType).HasMaxLength(128);
        e.Property(x => x.TemplateSha256).HasMaxLength(128);
        e.Property(x => x.InputHash).HasMaxLength(128);
        e.Property(x => x.Status).HasConversion<string>().HasMaxLength(32);
        e.HasIndex(x => new { x.PipelineRunId, x.NodeId }).IsUnique();
        e.HasIndex(x => new { x.InputHash, x.Status });
        e.HasIndex(x => x.JobId);
        e.HasOne(x => x.PipelineRun).WithMany(r => r.NodeRuns).HasForeignKey(x => x.PipelineRunId).OnDelete(DeleteBehavior.Cascade);
        e.HasOne(x => x.Template).WithMany().HasForeignKey(x => x.TemplateId).OnDelete(DeleteBehavior.SetNull);
        e.HasOne(x => x.Job).WithMany().HasForeignKey(x => x.JobId).OnDelete(DeleteBehavior.SetNull);
        e.HasOne(x => x.OutputAsset).WithMany().HasForeignKey(x => x.OutputAssetId).OnDelete(DeleteBehavior.SetNull);
        e.HasOne(x => x.OutputClip).WithMany().HasForeignKey(x => x.OutputClipId).OnDelete(DeleteBehavior.SetNull);
    }
}
