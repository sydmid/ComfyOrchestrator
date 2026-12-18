using ComfyOrchestrator.Application.Abstractions.Comfy;
using ComfyOrchestrator.Application.Abstractions.Media;
using ComfyOrchestrator.Application.Abstractions.Persistence;
using ComfyOrchestrator.Application.Abstractions.Queue;
using ComfyOrchestrator.Application.Abstractions.Server;
using ComfyOrchestrator.Application.Abstractions.Storage;
using ComfyOrchestrator.Application.Abstractions.Taxonomies;
using ComfyOrchestrator.Application.Options;
using ComfyOrchestrator.Comfy;
using ComfyOrchestrator.Infrastructure.Comfy;
using ComfyOrchestrator.Infrastructure.Media;
using ComfyOrchestrator.Infrastructure.Persistence;
using ComfyOrchestrator.Infrastructure.Queue;
using ComfyOrchestrator.Infrastructure.Server;
using ComfyOrchestrator.Infrastructure.Storage;
using ComfyOrchestrator.Infrastructure.Taxonomies;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace ComfyOrchestrator.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        services.TryAddSingleton(TimeProvider.System);

        services.Configure<ComfyUiOptions>(configuration.GetSection(ComfyUiOptions.SectionName));
        services.Configure<StorageOptions>(configuration.GetSection(StorageOptions.SectionName));
        services.Configure<MediaOptions>(configuration.GetSection(MediaOptions.SectionName));
        services.Configure<QueueOptions>(configuration.GetSection(QueueOptions.SectionName));

        services.AddSingleton<SqlitePragmaInterceptor>();
        services.AddSingleton<ITaxonomyRegistry, TaxonomyRegistryService>();
        services.AddSingleton<StorageInitializer>();

        services.AddDbContext<StudioDbContext>((sp, opts) =>
        {
            var storageOpts = sp.GetRequiredService<IOptions<StorageOptions>>().Value;
            var dbDir = Path.Combine(Path.GetFullPath(storageOpts.MediaRoot), "db");
            Directory.CreateDirectory(dbDir);
            var dbPath = Path.Combine(dbDir, "studio.db");
            opts.UseSqlite($"Data Source={dbPath}")
                .AddInterceptors(sp.GetRequiredService<SqlitePragmaInterceptor>());
        });
        services.AddScoped<IStudioDbContext>(sp => sp.GetRequiredService<StudioDbContext>());

        services.AddComfyClient();
        services.AddSingleton<IComfyGateway, ComfyGatewayAdapter>();

        services.AddSingleton<IMediaTool, FfmpegMediaTool>();
        services.AddSingleton<IAssetTransferStrategy, HttpUploadStrategy>();
        services.AddSingleton<IAssetTransferStrategy, SharedPathStrategy>();

        services.AddSingleton<ServerStatusMonitor>();
        services.AddSingleton<IServerStatusMonitor>(sp => sp.GetRequiredService<ServerStatusMonitor>());

        services.AddSingleton<QueueWakeupSignal>();
        services.AddSingleton<IQueueWakeupSignal>(sp => sp.GetRequiredService<QueueWakeupSignal>());

        services.AddScoped<IngestPipeline>();

        services.AddHostedService<HeartbeatService>();
        services.AddHostedService<GpuWorker>();

        return services;
    }
}
