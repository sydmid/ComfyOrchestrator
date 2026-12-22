using System.Net;
using ComfyOrchestrator.Api.Features.Assets;
using ComfyOrchestrator.Api.Features.Batches;
using ComfyOrchestrator.Api.Features.Clips;
using ComfyOrchestrator.Api.Features.FilmSequences;
using ComfyOrchestrator.Api.Features.Hub;
using ComfyOrchestrator.Api.Features.Jobs;
using ComfyOrchestrator.Api.Features.MaterialKits;
using ComfyOrchestrator.Api.Features.Organization;
using ComfyOrchestrator.Api.Features.Pipelines;
using ComfyOrchestrator.Api.Features.Presets;
using ComfyOrchestrator.Api.Features.Queue;
using ComfyOrchestrator.Api.Features.Reels;
using ComfyOrchestrator.Api.Features.SceneBoards;
using ComfyOrchestrator.Api.Features.Server;
using ComfyOrchestrator.Api.Features.Taxonomies;
using ComfyOrchestrator.Api.Features.Templates;
using ComfyOrchestrator.Api.Infrastructure.Security;
using ComfyOrchestrator.Application;
using ComfyOrchestrator.Application.Abstractions.Events;
using ComfyOrchestrator.Application.Options;
using ComfyOrchestrator.Infrastructure;
using ComfyOrchestrator.Infrastructure.Persistence;
using ComfyOrchestrator.Infrastructure.Storage;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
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
        var localCacheRoot = ctx.Configuration["Storage:LocalCacheRoot"];
        if (string.IsNullOrWhiteSpace(localCacheRoot))
            localCacheRoot = ctx.Configuration["Storage:MediaRoot"] ?? "./.data";
        var logPath = Path.Combine(Path.GetFullPath(localCacheRoot), "logs", "studio-.log");
        lc.WriteTo.File(logPath, rollingInterval: RollingInterval.Day, retainedFileCountLimit: 14);
    }
});

builder.Services.Configure<SecurityOptions>(builder.Configuration.GetSection(SecurityOptions.SectionName));
builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    // KnownProxies defaults to loopback (127.0.0.1, ::1); also trust standard Docker bridge subnets (172.16.0.0/12).
    options.KnownIPNetworks.Add(new System.Net.IPNetwork(IPAddress.Parse("172.16.0.0"), 12));
});

builder.Services.AddSignalR();
builder.Services.AddOpenApi();
builder.Services.AddCors(o => o.AddDefaultPolicy(p =>
    p.WithOrigins("http://localhost:4200", "http://127.0.0.1:4200")
     .AllowAnyHeader()
     .AllowAnyMethod()
     .AllowCredentials()));

builder.Services.AddSingleton<IStudioEventBus, StudioHubNotifier>();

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
app.MapTaxonomyEndpoints();
app.MapPipelineEndpoints();

if (app.Environment.IsEnvironment("Testing"))
{
    app.MapPost("/api/__test/reset", async (StudioDbContext db, StorageInitializer init, CancellationToken ct) =>
    {
        if (db.Database.IsSqlite())
        {
            await db.Database.ExecuteSqlRawAsync("""
                PRAGMA foreign_keys = OFF;
                DELETE FROM PipelineNodeRuns;
                DELETE FROM PipelineRuns;
                DELETE FROM PipelineGraphs;
                DELETE FROM ReelSlots;
                DELETE FROM ReelDrafts;
                DELETE FROM ReelRecipes;
                DELETE FROM FilmSequenceShots;
                DELETE FROM FilmSequences;
                DELETE FROM PromptPresets;
                DELETE FROM TaxonomyItems;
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
        }
        else
        {
            await db.Database.ExecuteSqlRawAsync("""
                TRUNCATE TABLE
                    "PipelineNodeRuns", "PipelineRuns", "PipelineGraphs",
                    "ReelSlots", "ReelDrafts", "ReelRecipes",
                    "FilmSequenceShots", "FilmSequences",
                    "PromptPresets", "TaxonomyItems",
                    "CollectionClips", "ClipTags", "AssetTags",
                    "OutputClips", "JobRuns", "JobAssets", "Jobs", "Batches",
                    "AssetRemoteCopies", "Assets",
                    "LookbookSubjects", "SceneBoards", "MaterialKits",
                    "WorkflowTemplates", "Collections", "Tags",
                    "Projects", "Settings", "ConnectionEvents"
                RESTART IDENTITY CASCADE;
                """, ct);
        }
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
