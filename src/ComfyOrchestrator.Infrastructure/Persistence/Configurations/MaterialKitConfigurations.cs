using ComfyOrchestrator.Domain.Entities;
using ComfyOrchestrator.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ComfyOrchestrator.Infrastructure.Persistence.Configurations;

public sealed class MaterialKitConfiguration : IEntityTypeConfiguration<MaterialKit>
{
    public void Configure(EntityTypeBuilder<MaterialKit> e)
    {
        e.HasKey(x => x.Id);
        e.Property(x => x.Category).HasConversion<string>().HasDefaultValue(MaterialCategory.Other);
        e.HasIndex(x => x.Slug).IsUnique();
    }
}
