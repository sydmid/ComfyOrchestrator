using ComfyOrchestrator.Application.Abstractions.Storage;
using ComfyOrchestrator.Application.Options;
using ComfyOrchestrator.Domain.Entities;
using ComfyOrchestrator.Infrastructure.Persistence;
using ComfyOrchestrator.Infrastructure.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

var parsed = ParseArgs(args);
if (parsed.ShowHelp)
{
    PrintHelp();
    return 0;
}

if (string.IsNullOrWhiteSpace(parsed.MediaRoot) ||
    string.IsNullOrWhiteSpace(parsed.PostgresConnection) ||
    string.IsNullOrWhiteSpace(parsed.S3ServiceUrl) ||
    string.IsNullOrWhiteSpace(parsed.S3Bucket))
{
    Console.Error.WriteLine("Missing required arguments.");
    PrintHelp();
    return 1;
}

var mediaRoot = Path.GetFullPath(parsed.MediaRoot);
var sqlitePath = string.IsNullOrWhiteSpace(parsed.SqlitePath)
    ? Path.Combine(mediaRoot, "db", "studio.db")
    : Path.GetFullPath(parsed.SqlitePath);

if (!File.Exists(sqlitePath))
{
    Console.Error.WriteLine($"SQLite database not found: {sqlitePath}");
    return 1;
}

Console.WriteLine($"=== ComfyOrchestrator Migrator {(parsed.DryRun ? "(DRY RUN)" : "(LIVE)")} ===");
Console.WriteLine($"SQLite source : {sqlitePath}");
Console.WriteLine($"MediaRoot     : {mediaRoot}");
Console.WriteLine($"Postgres dest : {RedactConnection(parsed.PostgresConnection)}");
Console.WriteLine($"SeaweedFS S3  : {parsed.S3ServiceUrl} / bucket={parsed.S3Bucket}");
Console.WriteLine();

// Build SQLite source context
var sqliteMode = parsed.ApplySqliteMigrations ? "ReadWrite" : "ReadOnly";
var sqliteOpts = new DbContextOptionsBuilder<StudioDbContext>()
    .UseSqlite($"Data Source={sqlitePath};Mode={sqliteMode}")
    .Options;
await using var sqlite = new StudioDbContext(sqliteOpts);

var pendingSqlite = (await sqlite.Database.GetPendingMigrationsAsync()).ToList();
if (pendingSqlite.Count > 0)
{
    if (parsed.ApplySqliteMigrations)
    {
        Console.WriteLine($"Applying {pendingSqlite.Count} pending migration(s) to source SQLite DB...");
        await sqlite.Database.MigrateAsync();
        Console.WriteLine("Source SQLite DB upgraded successfully.");
    }
    else
    {
        Console.Error.WriteLine($"ERROR: Source SQLite database has {pendingSqlite.Count} pending migration(s):");
        foreach (var m in pendingSqlite)
            Console.Error.WriteLine($"  - {m}");
        Console.Error.WriteLine("Re-run with --apply-sqlite-migrations (after backing up studio.db) or start the API once against this SQLite DB.");
        return 1;
    }
}

// Build Postgres destination context
var pgOpts = new DbContextOptionsBuilder<PostgresStudioDbContext>()
    .UseNpgsql(parsed.PostgresConnection)
    .Options;
await using var pg = new PostgresStudioDbContext(pgOpts);

// Build SeaweedFS S3 client
var storageOpts = Options.Create(new StorageOptions
{
    Provider = "SeaweedS3",
    MediaRoot = mediaRoot,
    LocalCacheRoot = mediaRoot,
    S3 = new S3StorageOptions
    {
        ServiceURL = parsed.S3ServiceUrl,
        Bucket = parsed.S3Bucket,
        AccessKey = parsed.S3AccessKey,
        SecretKey = parsed.S3SecretKey,
        Region = parsed.S3Region,
        ForcePathStyle = true,
        UseHttp = parsed.S3ServiceUrl.StartsWith("http://", StringComparison.OrdinalIgnoreCase),
        AutoCreateBucket = true
    }
});
using var s3 = new SeaweedS3BlobStorage(storageOpts, NullLogger<SeaweedS3BlobStorage>.Instance);

if (!parsed.DryRun)
{
    Console.WriteLine("Applying PostgreSQL EF Core migrations...");
    await pg.Database.MigrateAsync();
}

Console.WriteLine("--- Database Table Migration ---");
var dbReport = new List<(string Table, int Source, int Target, int Inserted)>();

await MigrateTableAsync("Projects", sqlite.Projects, pg.Projects, x => x.Id);
await MigrateTableAsync("Settings", sqlite.Settings, pg.Settings, x => x.Key);
await MigrateTableAsync("ConnectionEvents", sqlite.ConnectionEvents, pg.ConnectionEvents, x => x.Id);
await MigrateTableAsync("Tags", sqlite.Tags, pg.Tags, x => x.Id);
await MigrateTableAsync("TaxonomyItems", sqlite.TaxonomyItems, pg.TaxonomyItems, x => x.Id);
await MigrateTableAsync("PromptPresets", sqlite.PromptPresets, pg.PromptPresets, x => x.Id);
await MigrateTableAsync("ReelRecipes", sqlite.ReelRecipes, pg.ReelRecipes, x => x.Id);
await MigrateTableAsync("WorkflowTemplates", sqlite.WorkflowTemplates, pg.WorkflowTemplates, x => x.Id);

await MigrateTableAsync("Collections", sqlite.Collections, pg.Collections, x => x.Id);
await MigrateTableAsync("MaterialKits", sqlite.MaterialKits, pg.MaterialKits, x => x.Id);
await MigrateTableAsync("SceneBoards", sqlite.SceneBoards, pg.SceneBoards, x => x.Id);
await MigrateTableAsync("LookbookSubjects", sqlite.LookbookSubjects, pg.LookbookSubjects, x => x.Id);

// Assets <-> OutputClips has a cycle via Assets.DerivedFromClipId and JobAssets.AssetId.
// Insert Assets with DerivedFromClipId = null first, then backfill after OutputClips are inserted.
var assetClipBackfills = (await sqlite.Assets.AsNoTracking()
    .Where(a => a.DerivedFromClipId.HasValue)
    .Select(a => new { a.Id, a.DerivedFromClipId })
    .ToListAsync())
    .ToDictionary(x => x.Id, x => x.DerivedFromClipId);

// Self-referencing Assets: insert roots before derived frames
await MigrateTableAsync("Assets", sqlite.Assets, pg.Assets, x => x.Id,
    rows => rows
        .OrderBy(a => a.DerivedFromAssetId.HasValue ? 1 : 0)
        .ThenBy(a => a.CreatedAt)
        .Select(a => { a.DerivedFromClipId = null; return a; })
        .ToList());
await MigrateTableAsync("AssetRemoteCopies", sqlite.AssetRemoteCopies, pg.AssetRemoteCopies, x => new { x.AssetId, x.ServerKey });
await MigrateTableAsync("AssetTags", sqlite.AssetTags, pg.AssetTags, x => new { x.AssetId, x.TagId });

await MigrateTableAsync("Batches", sqlite.Batches, pg.Batches, x => x.Id);
await MigrateTableAsync("Jobs", sqlite.Jobs, pg.Jobs, x => x.Id);
await MigrateTableAsync("JobAssets", sqlite.JobAssets, pg.JobAssets, x => new { x.JobId, x.Role, x.Ordinal });
await MigrateTableAsync("JobRuns", sqlite.JobRuns, pg.JobRuns, x => x.Id);

// Self-referencing OutputClips: insert roots before children
await MigrateTableAsync("OutputClips", sqlite.OutputClips, pg.OutputClips, x => x.Id,
    rows => rows.OrderBy(c => c.ParentClipId.HasValue ? 1 : 0).ThenBy(c => c.IngestedAt).ToList());

// Backfill Assets.DerivedFromClipId now that OutputClips exist
if (!parsed.DryRun && assetClipBackfills.Count > 0)
{
    var assetsToUpdate = await pg.Assets
        .Where(a => assetClipBackfills.Keys.Contains(a.Id) && a.DerivedFromClipId == null)
        .ToListAsync();
    foreach (var asset in assetsToUpdate)
        asset.DerivedFromClipId = assetClipBackfills[asset.Id];
    if (assetsToUpdate.Count > 0)
    {
        await pg.SaveChangesAsync();
        pg.ChangeTracker.Clear();
        Console.WriteLine($"  Backfilled {assetsToUpdate.Count} Assets.DerivedFromClipId link(s).");
    }
}
await MigrateTableAsync("CollectionClips", sqlite.CollectionClips, pg.CollectionClips, x => new { x.CollectionId, x.ClipId });
await MigrateTableAsync("ClipTags", sqlite.ClipTags, pg.ClipTags, x => new { x.ClipId, x.TagId });

await MigrateTableAsync("ReelDrafts", sqlite.ReelDrafts, pg.ReelDrafts, x => x.Id);
await MigrateTableAsync("ReelSlots", sqlite.ReelSlots, pg.ReelSlots, x => x.Id);
await MigrateTableAsync("FilmSequences", sqlite.FilmSequences, pg.FilmSequences, x => x.Id);
await MigrateTableAsync("FilmSequenceShots", sqlite.FilmSequenceShots, pg.FilmSequenceShots, x => x.Id);

Console.WriteLine();
Console.WriteLine("--- Blob Storage Migration (Local -> SeaweedFS S3) ---");
string[] prefixes = ["assets", "clips", "upscaled", "reels", "sequences"];
var blobReport = new List<(string Prefix, int LocalFiles, long LocalBytes, int Uploaded, int Skipped, int RemoteFiles, long RemoteBytes)>();

foreach (var prefix in prefixes)
{
    var dir = Path.Combine(mediaRoot, prefix);
    var localFiles = Directory.Exists(dir)
        ? Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories).ToList()
        : [];

    long localBytes = 0;
    int uploaded = 0;
    int skipped = 0;

    foreach (var file in localFiles)
    {
        var fi = new FileInfo(file);
        localBytes += fi.Length;
        var key = BlobKeys.Normalize(Path.GetRelativePath(mediaRoot, file));

        if (parsed.DryRun)
        {
            skipped++;
            continue;
        }

        var existing = await s3.GetMetadataAsync(key);
        if (existing is not null && existing.ContentLength == fi.Length)
        {
            skipped++;
            continue;
        }

        await s3.PutFileAsync(key, file, GuessContentType(key));
        uploaded++;
    }

    int remoteFiles = 0;
    long remoteBytes = 0;
    if (!parsed.DryRun)
    {
        var remote = await s3.ListAsync(prefix + "/");
        remoteFiles = remote.Count;
        remoteBytes = remote.Sum(o => o.SizeBytes);
    }

    blobReport.Add((prefix + "/", localFiles.Count, localBytes, uploaded, skipped, remoteFiles, remoteBytes));
    Console.WriteLine($"  {prefix + "/",-12} local={localFiles.Count,4} ({FormatBytes(localBytes),10}) | uploaded={uploaded,4}, skipped={skipped,4} | s3={remoteFiles,4} ({FormatBytes(remoteBytes),10})");
}

Console.WriteLine();
Console.WriteLine("=== Verification Summary ===");
Console.WriteLine($"{"Table",-22} {"SQLite",8} {"Postgres",8} {"Inserted",8} {"Status",8}");
var dbOk = true;
foreach (var r in dbReport)
{
    var status = parsed.DryRun ? "DRYRUN" : (r.Source == r.Target ? "OK" : (r.Target >= r.Source ? "OK+" : "MISMATCH"));
    if (!parsed.DryRun && r.Target < r.Source) dbOk = false;
    Console.WriteLine($"{r.Table,-22} {r.Source,8} {r.Target,8} {r.Inserted,8} {status,8}");
}

Console.WriteLine();
Console.WriteLine($"{"Prefix",-14} {"Local#",7} {"LocalSize",11} {"S3#",7} {"S3Size",11} {"Status",8}");
var blobOk = true;
foreach (var b in blobReport)
{
    var status = parsed.DryRun ? "DRYRUN" : (b.LocalFiles <= b.RemoteFiles && b.LocalBytes <= b.RemoteBytes ? "OK" : "MISMATCH");
    if (!parsed.DryRun && (b.LocalFiles > b.RemoteFiles || b.LocalBytes > b.RemoteBytes)) blobOk = false;
    Console.WriteLine($"{b.Prefix,-14} {b.LocalFiles,7} {FormatBytes(b.LocalBytes),11} {b.RemoteFiles,7} {FormatBytes(b.RemoteBytes),11} {status,8}");
}

return (dbOk && blobOk) ? 0 : 2;

async Task MigrateTableAsync<TEntity, TKey>(
    string name,
    DbSet<TEntity> srcSet,
    DbSet<TEntity> dstSet,
    Func<TEntity, TKey> keySelector,
    Func<List<TEntity>, List<TEntity>>? orderer = null)
    where TEntity : class
    where TKey : notnull
{
    var srcRows = await srcSet.AsNoTracking().ToListAsync();
    if (orderer is not null)
        srcRows = orderer(srcRows);

    if (parsed.DryRun)
    {
        dbReport.Add((name, srcRows.Count, 0, 0));
        Console.WriteLine($"  {name,-22} source={srcRows.Count,5} (dry-run)");
        return;
    }

    var dstRows = await dstSet.AsNoTracking().ToListAsync();
    var existingKeys = dstRows.Select(keySelector).ToHashSet();

    var toInsert = srcRows.Where(r => !existingKeys.Contains(keySelector(r))).ToList();
    if (toInsert.Count > 0)
    {
        // Insert in batches to keep memory and transaction sizes reasonable
        foreach (var batch in toInsert.Chunk(250))
        {
            dstSet.AddRange(batch);
            await pg.SaveChangesAsync();
            pg.ChangeTracker.Clear();
        }
    }

    var finalCount = await dstSet.AsNoTracking().CountAsync();
    dbReport.Add((name, srcRows.Count, finalCount, toInsert.Count));
    Console.WriteLine($"  {name,-22} source={srcRows.Count,5} inserted={toInsert.Count,5} target={finalCount,5}");
}

static string GuessContentType(string key) => Path.GetExtension(key).ToLowerInvariant() switch
{
    ".mp4" or ".m4v" => "video/mp4",
    ".webm" => "video/webm",
    ".mov" => "video/quicktime",
    ".mkv" => "video/x-matroska",
    ".jpg" or ".jpeg" => "image/jpeg",
    ".png" => "image/png",
    ".webp" => "image/webp",
    ".gif" => "image/gif",
    ".json" => "application/json; charset=utf-8",
    ".md" => "text/markdown; charset=utf-8",
    ".txt" => "text/plain; charset=utf-8",
    ".mp3" => "audio/mpeg",
    ".wav" => "audio/wav",
    _ => "application/octet-stream"
};

static string FormatBytes(long bytes)
{
    if (bytes < 1024) return $"{bytes} B";
    if (bytes < 1024 * 1024) return $"{bytes / 1024.0:F1} KB";
    if (bytes < 1024L * 1024 * 1024) return $"{bytes / (1024.0 * 1024.0):F2} MB";
    return $"{bytes / (1024.0 * 1024.0 * 1024.0):F2} GB";
}

static string RedactConnection(string cs)
{
    var parts = cs.Split(';', StringSplitOptions.RemoveEmptyEntries);
    for (var i = 0; i < parts.Length; i++)
    {
        if (parts[i].TrimStart().StartsWith("Password=", StringComparison.OrdinalIgnoreCase) ||
            parts[i].TrimStart().StartsWith("Pwd=", StringComparison.OrdinalIgnoreCase))
        {
            parts[i] = "Password=***";
        }
    }
    return string.Join(';', parts);
}

static MigratorArgs ParseArgs(string[] argv)
{
    var a = new MigratorArgs();
    for (var i = 0; i < argv.Length; i++)
    {
        switch (argv[i])
        {
            case "--help" or "-h": a.ShowHelp = true; break;
            case "--dry-run": a.DryRun = true; break;
            case "--apply-sqlite-migrations": a.ApplySqliteMigrations = true; break;
            case "--sqlite": a.SqlitePath = Next(argv, ref i); break;
            case "--media-root": a.MediaRoot = Next(argv, ref i); break;
            case "--postgres": a.PostgresConnection = Next(argv, ref i); break;
            case "--s3-url": a.S3ServiceUrl = Next(argv, ref i); break;
            case "--s3-bucket": a.S3Bucket = Next(argv, ref i); break;
            case "--s3-access-key": a.S3AccessKey = Next(argv, ref i); break;
            case "--s3-secret-key": a.S3SecretKey = Next(argv, ref i); break;
            case "--s3-region": a.S3Region = Next(argv, ref i); break;
        }
    }
    return a;

    static string Next(string[] argv, ref int i)
    {
        if (i + 1 >= argv.Length)
            throw new ArgumentException($"Missing value for option '{argv[i]}'.");
        return argv[++i];
    }
}

static void PrintHelp()
{
    Console.WriteLine("""
        Usage:
          dotnet run --project tools/ComfyOrchestrator.Migrator -- \
            --media-root <path-to-.data> \
            [--sqlite <path-to-studio.db>] \
            --postgres "Host=192.168.1.21;Port=5432;Database=comfy_orchestrator;Username=comfy;Password=..." \
            --s3-url "http://192.168.1.21:8333" \
            --s3-bucket "comfy-orchestrator" \
            --s3-access-key "..." \
            --s3-secret-key "..." \
            [--s3-region "us-east-1"] \
            [--apply-sqlite-migrations] \
            [--dry-run]
        """);
}

internal sealed class MigratorArgs
{
    public bool ShowHelp { get; set; }
    public bool DryRun { get; set; }
    public bool ApplySqliteMigrations { get; set; }
    public string SqlitePath { get; set; } = "";
    public string MediaRoot { get; set; } = "";
    public string PostgresConnection { get; set; } = "";
    public string S3ServiceUrl { get; set; } = "";
    public string S3Bucket { get; set; } = "comfy-orchestrator";
    public string S3AccessKey { get; set; } = "";
    public string S3SecretKey { get; set; } = "";
    public string S3Region { get; set; } = "us-east-1";
}
