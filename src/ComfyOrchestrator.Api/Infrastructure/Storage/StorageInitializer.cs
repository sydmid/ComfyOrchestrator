using ComfyOrchestrator.Api.Features.Presets;
using ComfyOrchestrator.Api.Infrastructure.Options;
using ComfyOrchestrator.Api.Infrastructure.Persistence;
using ComfyOrchestrator.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ComfyOrchestrator.Api.Infrastructure.Storage;

public sealed class StorageInitializer(
    IOptions<StorageOptions> storageOptions,
    TimeProvider timeProvider,
    ILogger<StorageInitializer> logger)
{
    public static readonly Guid DefaultProjectId = Guid.Parse("01900000-0000-7000-8000-000000000001");

    public string EnsureDirectories()
    {
        var root = Path.GetFullPath(storageOptions.Value.MediaRoot);
        Directory.CreateDirectory(root);
        Directory.CreateDirectory(Path.Combine(root, "db"));
        Directory.CreateDirectory(Path.Combine(root, "backups"));
        Directory.CreateDirectory(Path.Combine(root, "assets"));
        Directory.CreateDirectory(Path.Combine(root, "clips"));
        Directory.CreateDirectory(Path.Combine(root, "reels"));
        Directory.CreateDirectory(Path.Combine(root, "upscaled"));

        var tmpDir = Path.Combine(root, "tmp");
        Directory.CreateDirectory(tmpDir);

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

        return root;
    }

    public async Task InitializeDatabaseAsync(StudioDbContext db, CancellationToken ct = default)
    {
        await db.Database.MigrateAsync(ct);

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

        await BuiltInFilmPresets.EnsureSeededAsync(db, timeProvider, ct);
    }
}
