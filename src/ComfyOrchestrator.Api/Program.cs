using System.Net;
using ComfyOrchestrator.Api.Features.Assets;
using ComfyOrchestrator.Api.Features.Batches;
using ComfyOrchestrator.Api.Features.Clips;
using ComfyOrchestrator.Api.Features.FilmSequences;
using ComfyOrchestrator.Api.Features.Hub;
using ComfyOrchestrator.Api.Features.Jobs;
using ComfyOrchestrator.Api.Features.MaterialKits;
using ComfyOrchestrator.Api.Features.Organization;
using ComfyOrchestrator.Api.Features.Presets;
using ComfyOrchestrator.Api.Features.Queue;
using ComfyOrchestrator.Api.Features.Reels;
using ComfyOrchestrator.Api.Features.SceneBoards;
using ComfyOrchestrator.Api.Features.SequenceAssembly;
using ComfyOrchestrator.Api.Features.Server;
using ComfyOrchestrator.Api.Features.Templates;
using ComfyOrchestrator.Api.Infrastructure.Media;
using ComfyOrchestrator.Api.Infrastructure.Options;
using ComfyOrchestrator.Api.Infrastructure.Persistence;
using ComfyOrchestrator.Api.Infrastructure.Security;
using ComfyOrchestrator.Api.Infrastructure.Storage;
using ComfyOrchestrator.Application;
using ComfyOrchestrator.Comfy;
using ComfyOrchestrator.Infrastructure;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

builder.Host.UseWindowsService();

builder.Host.UseSerilog((ctx, lc) =>
{
    lc.MinimumLevel.Information()
      .MinimumLevel.Override("Microsoft.EntityFrameworkCore", Serilog.Events.LogEventLevel.Warning)
      .MinimumLevel.Override("Microsoft.AspNetCore", Serilog.Events.LogEventLevel.Warning)
      .WriteTo.Console();

    if (!ctx.HostingEnvironment.IsEnvironment("Testing"))
    {
        var mediaRoot = ctx.Configuration["Storage:MediaRoot"] ?? "./.data";
        var logPath = Path.Combine(Path.GetFullPath(mediaRoot), "logs", "studio-.log");
        lc.WriteTo.File(logPath, rollingInterval: RollingInterval.Day, retainedFileCountLimit: 14);
    }
});

builder.Services.AddSingleton(TimeProvider.System);

builder.Services.Configure<ComfyUiOptions>(builder.Configuration.GetSection(ComfyUiOptions.SectionName));
builder.Services.Configure<StorageOptions>(builder.Configuration.GetSection(StorageOptions.SectionName));
builder.Services.Configure<MediaOptions>(builder.Configuration.GetSection(MediaOptions.SectionName));
builder.Services.Configure<QueueOptions>(builder.Configuration.GetSection(QueueOptions.SectionName));
builder.Services.Configure<SecurityOptions>(builder.Configuration.GetSection(SecurityOptions.SectionName));
builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    // KnownProxies defaults to loopback (127.0.0.1, ::1); also trust standard Docker bridge subnets (172.16.0.0/12).
    options.KnownIPNetworks.Add(new System.Net.IPNetwork(IPAddress.Parse("172.16.0.0"), 12));
});

builder.Services.AddSingleton<SqlitePragmaInterceptor>();
builder.Services.AddSingleton<StorageInitializer>();

builder.Services.AddDbContext<StudioDbContext>((sp, opts) =>
{
    var storageOpts = sp.GetRequiredService<IOptions<StorageOptions>>().Value;
    var dbDir = Path.Combine(Path.GetFullPath(storageOpts.MediaRoot), "db");
    Directory.CreateDirectory(dbDir);
    var dbPath = Path.Combine(dbDir, "studio.db");
    opts.UseSqlite($"Data Source={dbPath}")
        .AddInterceptors(sp.GetRequiredService<SqlitePragmaInterceptor>());
});

builder.Services.AddComfyClient();
builder.Services.AddSignalR();
builder.Services.AddOpenApi();
builder.Services.AddCors(o => o.AddDefaultPolicy(p =>
    p.WithOrigins("http://localhost:4200", "http://127.0.0.1:4200")
     .AllowAnyHeader()
     .AllowAnyMethod()
     .AllowCredentials()));

builder.Services.AddSingleton<ServerStatusMonitor>();
builder.Services.AddSingleton<IStudioEventBus, StudioHubNotifier>();
builder.Services.AddSingleton<QueueWakeupSignal>();
builder.Services.AddSingleton<IMediaTool, FfmpegMediaTool>();
builder.Services.AddSingleton<IAssetTransferStrategy, HttpUploadStrategy>();
builder.Services.AddSingleton<IAssetTransferStrategy, SharedPathStrategy>();
builder.Services.AddScoped<AssetService>();
builder.Services.AddScoped<IngestPipeline>();
builder.Services.AddScoped<SequenceAssemblerService>();
builder.Services.AddScoped<ReelAssemblerService>();
builder.Services.AddScoped<ReelCueSheetGenerator>();
builder.Services.AddHostedService<HeartbeatService>();
builder.Services.AddHostedService<GpuWorker>();

if (string.IsNullOrEmpty(builder.Configuration["urls"]) &&
    string.IsNullOrEmpty(Environment.GetEnvironmentVariable("ASPNETCORE_URLS")))
{
    builder.WebHost.UseUrls("http://127.0.0.1:5080");
}

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var storageInit = scope.ServiceProvider.GetRequiredService<StorageInitializer>();
    storageInit.EnsureDirectories();
    var db = scope.ServiceProvider.GetRequiredService<StudioDbContext>();
    await storageInit.InitializeDatabaseAsync(db);
}

app.UseForwardedHeaders();
app.UseCors();
app.UseMiddleware<ApiKeyMiddleware>();

app.UseDefaultFiles();
app.UseStaticFiles();

app.MapOpenApi("/openapi/v1.json");
app.MapHub<StudioHub>("/hubs/studio");
app.MapServerEndpoints();
app.MapTemplateEndpoints();
app.MapAssetEndpoints();
app.MapQueueEndpoints();
app.MapJobEndpoints();
app.MapBatchEndpoints();
app.MapClipEndpoints();
app.MapOrganizationEndpoints();
app.MapMaterialKitEndpoints();
app.MapReelEndpoints();
app.MapPresetEndpoints();
app.MapSceneBoardEndpoints();
app.MapFilmSequenceEndpoints();

if (app.Environment.IsEnvironment("Testing"))
{
    app.MapPost("/api/__test/reset", async (StudioDbContext db, StorageInitializer init, CancellationToken ct) =>
    {
        await db.Database.ExecuteSqlRawAsync("""
            PRAGMA foreign_keys = OFF;
            DELETE FROM ReelSlots;
            DELETE FROM ReelDrafts;
            DELETE FROM FilmSequenceShots;
            DELETE FROM FilmSequences;
            DELETE FROM PromptPresets;
            DELETE FROM CollectionClips;
            DELETE FROM ClipTags;
            DELETE FROM AssetTags;
            DELETE FROM OutputClips;
            DELETE FROM JobRuns;
            DELETE FROM JobAssets;
            DELETE FROM Jobs;
            DELETE FROM Batches;
            DELETE FROM AssetRemoteCopies;
            DELETE FROM Assets;
            DELETE FROM LookbookSubjects;
            DELETE FROM SceneBoards;
            DELETE FROM MaterialKits;
            DELETE FROM WorkflowTemplates;
            DELETE FROM Collections;
            DELETE FROM Tags;
            DELETE FROM Projects;
            DELETE FROM Settings;
            DELETE FROM ConnectionEvents;
            PRAGMA foreign_keys = ON;
            """, ct);
        init.EnsureDirectories();
        await init.InitializeDatabaseAsync(db, ct);
        return Results.Ok(new { reset = true });
    });
}

app.MapFallbackToFile("index.html");

app.Run();

namespace ComfyOrchestrator.Api
{
    public sealed class ApiEntryPoint;
}
