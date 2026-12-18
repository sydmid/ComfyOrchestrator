using ComfyOrchestrator.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ComfyOrchestrator.Infrastructure.Persistence.Configurations;

public sealed class PromptPresetConfiguration : IEntityTypeConfiguration<PromptPreset>
{
    public void Configure(EntityTypeBuilder<PromptPreset> e)
    {
        e.HasKey(x => x.Id);
        e.Property(x => x.Category).HasConversion<string>();
        e.HasIndex(x => new { x.Category, x.Key }).IsUnique();
        e.HasOne(x => x.Project).WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.SetNull);
    }
}
