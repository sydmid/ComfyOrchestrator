using ComfyOrchestrator.Application.Abstractions.Persistence;
using ComfyOrchestrator.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace ComfyOrchestrator.Infrastructure.Persistence;

public class StudioDbContext : DbContext, IStudioDbContext
{
    public StudioDbContext(DbContextOptions<StudioDbContext> options) : base(options) { }
    protected StudioDbContext(DbContextOptions options) : base(options) { }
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
    public DbSet<ReelRecipeEntity> ReelRecipes => Set<ReelRecipeEntity>();
    public DbSet<PromptPreset> PromptPresets => Set<PromptPreset>();
    public DbSet<SceneBoard> SceneBoards => Set<SceneBoard>();
    public DbSet<LookbookSubject> LookbookSubjects => Set<LookbookSubject>();
    public DbSet<FilmSequence> FilmSequences => Set<FilmSequence>();
    public DbSet<FilmSequenceShot> FilmSequenceShots => Set<FilmSequenceShot>();
    public DbSet<TaxonomyItem> TaxonomyItems => Set<TaxonomyItem>();
    public DbSet<PipelineGraph> PipelineGraphs => Set<PipelineGraph>();
    public DbSet<PipelineRun> PipelineRuns => Set<PipelineRun>();
    public DbSet<PipelineNodeRun> PipelineNodeRuns => Set<PipelineNodeRun>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        if (Database.IsSqlite())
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
        }

        b.ApplyConfigurationsFromAssembly(typeof(StudioDbContext).Assembly);

        if (!Database.IsSqlite())
        {
            // Remove SQLite-only collations (e.g. NOCASE on Tags.Name) when targeting PostgreSQL.
            foreach (var entityType in b.Model.GetEntityTypes())
            {
                foreach (var prop in entityType.GetProperties())
                {
                    if (string.Equals(prop.GetCollation(), "NOCASE", StringComparison.OrdinalIgnoreCase))
                        prop.SetCollation(null);
                }
            }
        }
    }
}

public sealed class StudioDbContextFactory : IDesignTimeDbContextFactory<StudioDbContext>
{
    public StudioDbContext CreateDbContext(string[] args)
    {
        var opts = new DbContextOptionsBuilder<StudioDbContext>()
            .UseSqlite("Data Source=design-time.db")
            .Options;
        return new StudioDbContext(opts);
    }
}
