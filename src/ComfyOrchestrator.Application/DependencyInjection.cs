using ComfyOrchestrator.Application.Abstractions.Storage;
using ComfyOrchestrator.Application.Features.Assets;
using ComfyOrchestrator.Application.Features.Batches;
using ComfyOrchestrator.Application.Features.Clips;
using ComfyOrchestrator.Application.Features.FilmSequences;
using ComfyOrchestrator.Application.Features.Jobs;
using ComfyOrchestrator.Application.Features.MaterialKits;
using ComfyOrchestrator.Application.Features.Organization;
using ComfyOrchestrator.Application.Features.Pipelines;
using ComfyOrchestrator.Application.Features.Presets;
using ComfyOrchestrator.Application.Features.Queue;
using ComfyOrchestrator.Application.Features.Reels;
using ComfyOrchestrator.Application.Features.SceneBoards;
using ComfyOrchestrator.Application.Features.SequenceAssembly;
using ComfyOrchestrator.Application.Features.Server;
using ComfyOrchestrator.Application.Features.Taxonomies;
using ComfyOrchestrator.Application.Features.Templates;
using Microsoft.Extensions.DependencyInjection;

namespace ComfyOrchestrator.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddScoped<OrganizationService>();
        services.AddScoped<PresetService>();
        services.AddScoped<ServerService>();
        services.AddScoped<TemplateService>();
        services.AddScoped<AssetService>();
        services.AddScoped<IAssetRemoteSyncService>(sp => sp.GetRequiredService<AssetService>());
        services.AddScoped<BatchService>();
        services.AddScoped<JobService>();
        services.AddScoped<QueueService>();
        services.AddScoped<ClipService>();
        services.AddScoped<SequenceAssemblerService>();
        services.AddScoped<ReelAssemblerService>();
        services.AddScoped<ReelCueSheetGenerator>();
        services.AddScoped<MaterialKitService>();
        services.AddScoped<ReelService>();
        services.AddScoped<SceneBoardService>();
        services.AddScoped<FilmSequenceService>();
        services.AddScoped<TaxonomyService>();
        services.AddScoped<PipelineService>();
        services.AddScoped<PipelineOrchestrator>();
        return services;
    }
}
