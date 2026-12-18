using ComfyOrchestrator.Domain.Entities;
using ComfyOrchestrator.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace ComfyOrchestrator.Api.Infrastructure.Persistence;

public sealed class StudioDbContext(DbContextOptions<StudioDbContext> options) : DbContext(options)
{
    public DbSet<Project> Projects => Set<Project>();
    public DbSet<Collection> Collections => Set<Collection>();
    public DbSet<CollectionClip> CollectionClips => Set<CollectionClip>();
    public DbSet<Asset> Assets => Set<Asset>();
    public DbSet<AssetRemoteCopy> AssetRemoteCopies => Set<AssetRemoteCopy>();
    public DbSet<WorkflowTemplate> WorkflowTemplates => Set<WorkflowTemplate>();
    public DbSet<Batch> Batches => Set<Batch>();
    public DbSet<Job> Jobs => Set<Job>();
    public DbSet<JobAsset> JobAssets => Set<JobAsset>();
    public DbSet<JobRun> JobRuns => Set<JobRun>();
    public DbSet<OutputClip> OutputClips => Set<OutputClip>();
    public DbSet<Tag> Tags => Set<Tag>();
    public DbSet<ClipTag> ClipTags => Set<ClipTag>();
    public DbSet<AssetTag> AssetTags => Set<AssetTag>();
    public DbSet<Setting> Settings => Set<Setting>();
    public DbSet<ConnectionEvent> ConnectionEvents => Set<ConnectionEvent>();
    public DbSet<MaterialKit> MaterialKits => Set<MaterialKit>();
    public DbSet<ReelDraft> ReelDrafts => Set<ReelDraft>();
    public DbSet<ReelSlot> ReelSlots => Set<ReelSlot>();
    public DbSet<PromptPreset> PromptPresets => Set<PromptPreset>();
    public DbSet<SceneBoard> SceneBoards => Set<SceneBoard>();
    public DbSet<LookbookSubject> LookbookSubjects => Set<LookbookSubject>();
    public DbSet<FilmSequence> FilmSequences => Set<FilmSequence>();
    public DbSet<FilmSequenceShot> FilmSequenceShots => Set<FilmSequenceShot>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        var dtoConverter = new ValueConverter<DateTimeOffset, string>(
            v => v.ToUniversalTime().ToString("O"),
            v => DateTimeOffset.Parse(v, null, System.Globalization.DateTimeStyles.RoundtripKind));

        var nullableDtoConverter = new ValueConverter<DateTimeOffset?, string?>(
            v => v.HasValue ? v.Value.ToUniversalTime().ToString("O") : null,
            v => string.IsNullOrEmpty(v) ? null : DateTimeOffset.Parse(v, null, System.Globalization.DateTimeStyles.RoundtripKind));

        foreach (var entityType in b.Model.GetEntityTypes())
        {
            foreach (var prop in entityType.GetProperties())
            {
                if (prop.ClrType == typeof(DateTimeOffset))
                    prop.SetValueConverter(dtoConverter);
                else if (prop.ClrType == typeof(DateTimeOffset?))
                    prop.SetValueConverter(nullableDtoConverter);
            }
        }

        // Explicitly configure enum string converters cleanly
        b.Entity<Asset>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.MediaType).HasConversion<string>();
            e.Property(x => x.Origin).HasConversion<string>();
            e.Property(x => x.SuggestedArchetype).HasConversion<string?>();
            e.Property(x => x.IsReusableMotionRef).HasDefaultValue(false);
            e.HasIndex(x => x.Sha256).IsUnique();
            e.HasIndex(x => new { x.MediaType, x.CreatedAt });
            e.HasOne(x => x.Project).WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne(x => x.DerivedFromClip).WithMany().HasForeignKey(x => x.DerivedFromClipId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne(x => x.MaterialKit).WithMany().HasForeignKey(x => x.MaterialKitId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne(x => x.SceneBoard).WithMany().HasForeignKey(x => x.SceneBoardId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne(x => x.LookbookSubject).WithMany().HasForeignKey(x => x.LookbookSubjectId).OnDelete(DeleteBehavior.SetNull);
        });

        b.Entity<Project>(e =>
        {
            e.HasKey(x => x.Id);
        });

        b.Entity<Collection>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.ProjectId, x.Name }).IsUnique();
            e.HasOne(x => x.Project).WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<CollectionClip>(e =>
        {
            e.HasKey(x => new { x.CollectionId, x.ClipId });
            e.HasOne(x => x.Collection).WithMany().HasForeignKey(x => x.CollectionId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Clip).WithMany().HasForeignKey(x => x.ClipId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<AssetRemoteCopy>(e =>
        {
            e.HasKey(x => new { x.AssetId, x.ServerKey });
            e.HasOne(x => x.Asset).WithMany().HasForeignKey(x => x.AssetId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<WorkflowTemplate>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Kind).HasConversion<string>();
            e.HasIndex(x => new { x.Key, x.Version }).IsUnique();
        });

        b.Entity<Batch>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasOne(x => x.Project).WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Template).WithMany().HasForeignKey(x => x.TemplateId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<Job>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.State).HasConversion<string>();
            e.Property(x => x.FailureKind).HasConversion<string?>();
            e.Property(x => x.ShotArchetype).HasConversion<string?>();
            e.HasIndex(x => new { x.State, x.QueueOrder });
            e.HasIndex(x => x.BatchId);
            e.HasOne(x => x.Project).WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Batch).WithMany().HasForeignKey(x => x.BatchId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne(x => x.Template).WithMany().HasForeignKey(x => x.TemplateId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.ParentClip).WithMany().HasForeignKey(x => x.ParentClipId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne(x => x.MaterialKit).WithMany().HasForeignKey(x => x.MaterialKitId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne<SceneBoard>().WithMany().HasForeignKey(x => x.SceneBoardId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne<LookbookSubject>().WithMany().HasForeignKey(x => x.LookbookSubjectId).OnDelete(DeleteBehavior.SetNull);
        });

        b.Entity<JobAsset>(e =>
        {
            e.HasKey(x => new { x.JobId, x.Role, x.Ordinal });
            e.HasOne(x => x.Job).WithMany(j => j.Assets).HasForeignKey(x => x.JobId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Asset).WithMany().HasForeignKey(x => x.AssetId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<JobRun>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.State).HasConversion<string>();
            e.HasIndex(x => x.PromptId).IsUnique();
            e.HasIndex(x => new { x.JobId, x.AttemptNo }).IsUnique();
            e.HasOne(x => x.Job).WithMany(j => j.Runs).HasForeignKey(x => x.JobId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<OutputClip>(e =>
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
        });

        b.Entity<Tag>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Name).UseCollation("NOCASE");
            e.HasIndex(x => x.Name).IsUnique();
        });

        b.Entity<ClipTag>(e =>
        {
            e.HasKey(x => new { x.ClipId, x.TagId });
            e.HasOne(x => x.Clip).WithMany().HasForeignKey(x => x.ClipId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Tag).WithMany().HasForeignKey(x => x.TagId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<AssetTag>(e =>
        {
            e.HasKey(x => new { x.AssetId, x.TagId });
            e.HasOne(x => x.Asset).WithMany().HasForeignKey(x => x.AssetId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Tag).WithMany().HasForeignKey(x => x.TagId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<Setting>(e =>
        {
            e.HasKey(x => x.Key);
        });

        b.Entity<ConnectionEvent>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.State).HasConversion<string>();
            e.HasIndex(x => x.At);
        });

        b.Entity<MaterialKit>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Category).HasConversion<string>().HasDefaultValue(MaterialCategory.Other);
            e.HasIndex(x => x.Slug).IsUnique();
        });

        b.Entity<ReelDraft>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Status).HasConversion<string>();
            e.HasIndex(x => new { x.MaterialKitId, x.CreatedAt });
            e.HasOne(x => x.MaterialKit).WithMany().HasForeignKey(x => x.MaterialKitId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<ReelSlot>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.ShotArchetype).HasConversion<string>();
            e.HasIndex(x => new { x.ReelDraftId, x.OrderIndex });
            e.HasOne(x => x.ReelDraft).WithMany(d => d.Slots).HasForeignKey(x => x.ReelDraftId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.OutputClip).WithMany().HasForeignKey(x => x.OutputClipId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<PromptPreset>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Category).HasConversion<string>();
            e.HasIndex(x => new { x.Category, x.Key }).IsUnique();
            e.HasOne(x => x.Project).WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.SetNull);
        });

        b.Entity<SceneBoard>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.Slug).IsUnique();
            e.HasOne(x => x.Project).WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<LookbookSubject>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Kind).HasConversion<string>();
            e.HasIndex(x => new { x.ProjectId, x.Slug });
            e.HasOne(x => x.Project).WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.SceneBoard).WithMany(s => s.Lookbooks).HasForeignKey(x => x.SceneBoardId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne(x => x.PrimaryReferenceAsset).WithMany().HasForeignKey(x => x.PrimaryReferenceAssetId).OnDelete(DeleteBehavior.SetNull);
        });

        b.Entity<FilmSequence>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.ScaleMode).HasConversion<string>();
            e.Property(x => x.Status).HasConversion<string>();
            e.HasIndex(x => new { x.ProjectId, x.CreatedAt });
            e.HasOne(x => x.Project).WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.SceneBoard).WithMany().HasForeignKey(x => x.SceneBoardId).OnDelete(DeleteBehavior.SetNull);
        });

        b.Entity<FilmSequenceShot>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.FilmSequenceId, x.OrderIndex });
            e.HasOne(x => x.FilmSequence).WithMany(s => s.Shots).HasForeignKey(x => x.FilmSequenceId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.OutputClip).WithMany().HasForeignKey(x => x.OutputClipId).OnDelete(DeleteBehavior.Restrict);
        });
    }
}
