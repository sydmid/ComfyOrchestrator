using ComfyOrchestrator.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace ComfyOrchestrator.Application.Abstractions.Persistence;

public interface IStudioDbContext
{
    DbSet<Project> Projects { get; }
    DbSet<Collection> Collections { get; }
    DbSet<CollectionClip> CollectionClips { get; }
    DbSet<Asset> Assets { get; }
    DbSet<AssetRemoteCopy> AssetRemoteCopies { get; }
    DbSet<WorkflowTemplate> WorkflowTemplates { get; }
    DbSet<Batch> Batches { get; }
    DbSet<Job> Jobs { get; }
    DbSet<JobAsset> JobAssets { get; }
    DbSet<JobRun> JobRuns { get; }
    DbSet<OutputClip> OutputClips { get; }
    DbSet<Tag> Tags { get; }
    DbSet<ClipTag> ClipTags { get; }
    DbSet<AssetTag> AssetTags { get; }
    DbSet<Setting> Settings { get; }
    DbSet<ConnectionEvent> ConnectionEvents { get; }
    DbSet<MaterialKit> MaterialKits { get; }
    DbSet<ReelDraft> ReelDrafts { get; }
    DbSet<ReelSlot> ReelSlots { get; }
    DbSet<ReelRecipeEntity> ReelRecipes { get; }
    DbSet<PromptPreset> PromptPresets { get; }
    DbSet<SceneBoard> SceneBoards { get; }
    DbSet<LookbookSubject> LookbookSubjects { get; }
    DbSet<FilmSequence> FilmSequences { get; }
    DbSet<FilmSequenceShot> FilmSequenceShots { get; }
    DbSet<TaxonomyItem> TaxonomyItems { get; }
    DbSet<PipelineGraph> PipelineGraphs { get; }
    DbSet<PipelineRun> PipelineRuns { get; }
    DbSet<PipelineNodeRun> PipelineNodeRuns { get; }

    DatabaseFacade Database { get; }
    Task<int> SaveChangesAsync(CancellationToken ct = default);
}
