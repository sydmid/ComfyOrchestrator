using ComfyOrchestrator.Application.Abstractions.Taxonomies;
using ComfyOrchestrator.Application.Options;
using ComfyOrchestrator.Domain.Entities;
using ComfyOrchestrator.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ComfyOrchestrator.Infrastructure.Storage;

public sealed class StorageInitializer(
    IOptions<StorageOptions> storageOptions,
    IOptions<DatabaseOptions> databaseOptions,
    TimeProvider timeProvider,
    ITaxonomyRegistry taxonomyRegistry,
    ILogger<StorageInitializer> logger)
{
    public static readonly Guid DefaultProjectId = Guid.Parse("01900000-0000-7000-8000-000000000001");

    public string EnsureDirectories()
    {
        var localCacheRoot = string.IsNullOrWhiteSpace(storageOptions.Value.LocalCacheRoot)
            ? Path.GetFullPath(storageOptions.Value.MediaRoot)
            : Path.GetFullPath(storageOptions.Value.LocalCacheRoot);

        Directory.CreateDirectory(localCacheRoot);
        Directory.CreateDirectory(Path.Combine(localCacheRoot, "logs"));

        var tmpDir = Path.Combine(localCacheRoot, "tmp");
        Directory.CreateDirectory(tmpDir);

        var isSqlite = string.Equals(databaseOptions.Value.Provider, "Sqlite", StringComparison.OrdinalIgnoreCase);
        var isLocalBlobs = string.Equals(storageOptions.Value.Provider, "Local", StringComparison.OrdinalIgnoreCase);

        var root = Path.GetFullPath(storageOptions.Value.MediaRoot);
        if (isSqlite)
        {
            Directory.CreateDirectory(root);
            Directory.CreateDirectory(Path.Combine(root, "db"));
            Directory.CreateDirectory(Path.Combine(root, "backups"));
        }

        if (isLocalBlobs)
        {
            Directory.CreateDirectory(root);
            Directory.CreateDirectory(Path.Combine(root, "assets"));
            Directory.CreateDirectory(Path.Combine(root, "clips"));
            Directory.CreateDirectory(Path.Combine(root, "reels"));
            Directory.CreateDirectory(Path.Combine(root, "upscaled"));
            Directory.CreateDirectory(Path.Combine(root, "sequences"));
        }

        // Sweep leftover .part files from interrupted downloads
        foreach (var part in Directory.EnumerateFiles(tmpDir, "*.part"))
        {
            try
            {
                File.Delete(part);
                logger.LogInformation("Swept leftover temp file {File}", part);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Could not delete temp file {File}", part);
            }
        }

        return localCacheRoot;
    }

    public async Task InitializeDatabaseAsync(StudioDbContext db, CancellationToken ct = default)
    {
        await db.Database.MigrateAsync(ct);

        if (db.Database.IsSqlite())
        {
            // P0 hygiene: normalize any legacy/imported SQLite Jobs rows carrying JobRunState 'Succeeded'
            await db.Database.ExecuteSqlRawAsync("UPDATE Jobs SET State = 'Completed' WHERE State = 'Succeeded'", ct);
        }

        if (!await db.Projects.AnyAsync(ct))
        {
            db.Projects.Add(new Project
            {
                Id = DefaultProjectId,
                Name = "Default Studio",
                Description = "Default brainstorming project",
                CreatedAt = timeProvider.GetUtcNow()
            });
            await db.SaveChangesAsync(ct);
        }

        if (await db.Settings.FindAsync(["comfy.clientId"], ct) is null)
        {
            db.Settings.Add(new Setting
            {
                Key = "comfy.clientId",
                Value = Guid.NewGuid().ToString("N")
            });
            await db.SaveChangesAsync(ct);
        }

        await BuiltInFilmPresetSeeder.EnsureSeededAsync(db, timeProvider, ct);
        await TaxonomyBaseFeeder.EnsureSeededAsync(db, timeProvider, ct);
        taxonomyRegistry.Invalidate();
        await taxonomyRegistry.EnsureLoadedAsync(ct);
    }
}
