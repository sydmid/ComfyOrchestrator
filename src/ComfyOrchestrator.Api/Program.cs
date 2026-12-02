using ComfyOrchestrator.Api.Features.Hub;
using ComfyOrchestrator.Api.Features.Server;
using ComfyOrchestrator.Api.Infrastructure.Options;
using ComfyOrchestrator.Api.Infrastructure.Persistence;
using ComfyOrchestrator.Api.Infrastructure.Security;
using ComfyOrchestrator.Api.Infrastructure.Storage;
using ComfyOrchestrator.Comfy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

builder.Host.UseWindowsService();

builder.Host.UseSerilog((ctx, lc) =>
{
    var mediaRoot = ctx.Configuration["Storage:MediaRoot"] ?? "./.data";
    var logPath = Path.Combine(Path.GetFullPath(mediaRoot), "logs", "studio-.log");
    lc.MinimumLevel.Information()
      .MinimumLevel.Override("Microsoft.EntityFrameworkCore", Serilog.Events.LogEventLevel.Warning)
      .MinimumLevel.Override("Microsoft.AspNetCore", Serilog.Events.LogEventLevel.Warning)
      .WriteTo.Console()
      .WriteTo.File(logPath, rollingInterval: RollingInterval.Day, retainedFileCountLimit: 14);
});

builder.Services.AddSingleton(TimeProvider.System);

builder.Services.Configure<ComfyUiOptions>(builder.Configuration.GetSection(ComfyUiOptions.SectionName));
builder.Services.Configure<StorageOptions>(builder.Configuration.GetSection(StorageOptions.SectionName));
builder.Services.Configure<MediaOptions>(builder.Configuration.GetSection(MediaOptions.SectionName));
builder.Services.Configure<QueueOptions>(builder.Configuration.GetSection(QueueOptions.SectionName));
builder.Services.Configure<SecurityOptions>(builder.Configuration.GetSection(SecurityOptions.SectionName));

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
builder.Services.AddHostedService<HeartbeatService>();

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

app.UseCors();
app.UseMiddleware<ApiKeyMiddleware>();

app.UseDefaultFiles();
app.UseStaticFiles();

app.MapOpenApi("/openapi/v1.json");
app.MapHub<StudioHub>("/hubs/studio");
app.MapServerEndpoints();

if (app.Environment.IsEnvironment("Testing"))
{
    app.MapPost("/api/__test/reset", async (StudioDbContext db, StorageInitializer init, CancellationToken ct) =>
    {
        await db.Database.EnsureDeletedAsync(ct);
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
