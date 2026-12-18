using ComfyOrchestrator.Api.Infrastructure.Persistence;
using ComfyOrchestrator.Domain.Entities;
using ComfyOrchestrator.Domain.Enums;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Shouldly;
using Xunit;

namespace ComfyOrchestrator.UnitTests;

[Trait("Category", "Unit")]
public sealed class PersistenceSchemaTests : IDisposable
{
    private readonly string _tempDir;
    private readonly string _dbPath;

    public PersistenceSchemaTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"comfy_orch_unit_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
        _dbPath = Path.Combine(_tempDir, "studio.db");
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_tempDir))
            Directory.Delete(_tempDir, recursive: true);
    }

    private StudioDbContext CreateDb()
    {
        var opts = new DbContextOptionsBuilder<StudioDbContext>()
            .UseSqlite($"Data Source={_dbPath}")
            .AddInterceptors(new SqlitePragmaInterceptor())
            .Options;
        return new StudioDbContext(opts);
    }

    [Fact]
    public async Task Migration_Applies_WalPragmas_And_RoundTrips_All_Entities()
    {
        await using (var db = CreateDb())
        {
            await db.Database.MigrateAsync(TestContext.Current.CancellationToken);

            // Verify WAL mode pragma
            var conn = db.Database.GetDbConnection();
            await conn.OpenAsync(TestContext.Current.CancellationToken);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "PRAGMA journal_mode;";
            var mode = (await cmd.ExecuteScalarAsync(TestContext.Current.CancellationToken))?.ToString();
            mode.ShouldBe("wal");
        }

        await using (var db = CreateDb())
        {
            var now = new DateTimeOffset(2026, 12, 2, 10, 0, 0, TimeSpan.Zero);
            var proj = new Project { Id = Guid.CreateVersion7(), Name = "Test Project", CreatedAt = now };
            var col = new Collection { Id = Guid.CreateVersion7(), ProjectId = proj.Id, Name = "Best", SortOrder = 1, CreatedAt = now };
            var tpl = new WorkflowTemplate
            {
                Id = Guid.CreateVersion7(),
                Key = "t2v",
                Version = 1,
                Kind = TemplateKind.T2v,
                DisplayName = "T2V",
                WorkflowJson = "{}",
                WorkflowSha256 = "abc",
                DescriptorJson = "{}",
                IsActive = true,
                CreatedAt = now
            };
            var asset = new Asset
            {
                Id = Guid.CreateVersion7(),
                ProjectId = proj.Id,
                MediaType = MediaType.Image,
                OriginalFileName = "frame.png",
                StoragePath = "assets/ab/abc.png",
                Sha256 = "sha_asset_1",
                SizeBytes = 123,
                MimeType = "image/png",
                Origin = AssetOrigin.Upload,
                CreatedAt = now
            };
            var batch = new Batch
            {
                Id = Guid.CreateVersion7(),
                ProjectId = proj.Id,
                Name = "Batch 1",
                TemplateId = tpl.Id,
                MatrixJson = "{}",
                JobCount = 1,
                CreatedAt = now
            };
            var job = new Job
            {
                Id = Guid.CreateVersion7(),
                ProjectId = proj.Id,
                BatchId = batch.Id,
                TemplateId = tpl.Id,
                ParamsJson = "{}",
                State = JobState.Completed,
                QueueOrder = 1024,
                CreatedAt = now,
                UpdatedAt = now
            };
            var run = new JobRun
            {
                Id = Guid.CreateVersion7(),
                JobId = job.Id,
                AttemptNo = 1,
                ServerKey = "mock",
                ClientId = "cid",
                PromptId = "pid-1",
                State = JobRunState.Succeeded,
                ResolvedWorkflowJson = "{}"
            };
            var clip = new OutputClip
            {
                Id = Guid.CreateVersion7(),
                JobRunId = run.Id,
                JobId = job.Id,
                ProjectId = proj.Id,
                Status = ClipStatus.Inbox,
                StatusChangedAt = now,
                StoragePath = "clips/2026/12/clip.mp4",
                PosterPath = "clips/2026/12/poster.jpg",
                Sha256 = "sha_clip_1",
                SizeBytes = 42000,
                DurationMs = 2000,
                Width = 272,
                Height = 480,
                Fps = 24,
                VideoCodec = "h264",
                HasAudio = true,
                Prompt = "test prompt",
                TemplateKey = "t2v",
                TemplateVersion = 1,
                SourceFile = "out.mp4",
                IngestedAt = now
            };
            var tag = new Tag { Id = Guid.CreateVersion7(), Name = "neon" };

            db.Projects.Add(proj);
            db.Collections.Add(col);
            db.WorkflowTemplates.Add(tpl);
            db.Assets.Add(asset);
            db.Batches.Add(batch);
            db.Jobs.Add(job);
            db.JobAssets.Add(new JobAsset { JobId = job.Id, Role = "start_image", Ordinal = 0, AssetId = asset.Id });
            db.JobRuns.Add(run);
            db.OutputClips.Add(clip);
            db.CollectionClips.Add(new CollectionClip { CollectionId = col.Id, ClipId = clip.Id, SortOrder = 0, AddedAt = now });
            db.Tags.Add(tag);
            db.ClipTags.Add(new ClipTag { ClipId = clip.Id, TagId = tag.Id });
            db.AssetTags.Add(new AssetTag { AssetId = asset.Id, TagId = tag.Id });
            db.AssetRemoteCopies.Add(new AssetRemoteCopy { AssetId = asset.Id, ServerKey = "mock", RemoteName = "frame.png", UploadedAt = now });
            db.Settings.Add(new Setting { Key = "test.key", Value = "val" });
            db.ConnectionEvents.Add(new ConnectionEvent { Id = Guid.CreateVersion7(), At = now, State = ServerConnectionState.Connected, Detail = "ok", LatencyMs = 5 });

            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await using (var db = CreateDb())
        {
            (await db.OutputClips.CountAsync(TestContext.Current.CancellationToken)).ShouldBe(1);
            (await db.JobAssets.CountAsync(TestContext.Current.CancellationToken)).ShouldBe(1);
            (await db.CollectionClips.CountAsync(TestContext.Current.CancellationToken)).ShouldBe(1);
            (await db.ClipTags.CountAsync(TestContext.Current.CancellationToken)).ShouldBe(1);
            (await db.AssetTags.CountAsync(TestContext.Current.CancellationToken)).ShouldBe(1);
        }
    }

    [Fact]
    public async Task DateTimeOffset_And_GuidV7_Ordering_Works_In_Sqlite()
    {
        await using var db = CreateDb();
        await db.Database.MigrateAsync(TestContext.Current.CancellationToken);

        var t1 = new DateTimeOffset(2026, 12, 2, 10, 0, 0, TimeSpan.FromHours(3.5)); // 06:30 UTC
        var t2 = new DateTimeOffset(2026, 12, 2, 8, 0, 0, TimeSpan.Zero);          // 08:00 UTC

        var g1 = Guid.CreateVersion7(t1);
        var g2 = Guid.CreateVersion7(t2);

        db.ConnectionEvents.Add(new ConnectionEvent { Id = g2, At = t2, State = ServerConnectionState.Connected, Detail = "second" });
        db.ConnectionEvents.Add(new ConnectionEvent { Id = g1, At = t1, State = ServerConnectionState.Connected, Detail = "first" });
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var orderedByAt = await db.ConnectionEvents.OrderBy(e => e.At).Select(e => e.Detail).ToListAsync(TestContext.Current.CancellationToken);
        orderedByAt.ShouldBe(["first", "second"]);

        var orderedById = await db.ConnectionEvents.OrderBy(e => e.Id).Select(e => e.Detail).ToListAsync(TestContext.Current.CancellationToken);
        orderedById.ShouldBe(["first", "second"]);
    }
}
