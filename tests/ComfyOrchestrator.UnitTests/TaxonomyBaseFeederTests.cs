using ComfyOrchestrator.Domain.Catalogs;
using ComfyOrchestrator.Domain.Entities;
using ComfyOrchestrator.Domain.Enums;
using ComfyOrchestrator.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Shouldly;
using Xunit;

namespace ComfyOrchestrator.UnitTests;

[Trait("Category", "Unit")]
public sealed class TaxonomyBaseFeederTests : IDisposable
{
    private readonly string _tempDir;
    private readonly string _dbPath;

    public TaxonomyBaseFeederTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"comfy_orch_tax_{Guid.NewGuid():N}");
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
    public async Task EnsureSeededAsync_Is_Idempotent_And_Preserves_User_Edits_And_Deactivations()
    {
        var ct = TestContext.Current.CancellationToken;
        await using (var db = CreateDb())
        {
            await db.Database.MigrateAsync(ct);

            var first = await TaxonomyBaseFeeder.EnsureSeededAsync(db, TimeProvider.System, ct);
            first.AddedCount.ShouldBe(TaxonomyBaseDefaults.All.Count);
            first.ExistingCount.ShouldBe(0);

            var second = await TaxonomyBaseFeeder.EnsureSeededAsync(db, TimeProvider.System, ct);
            second.AddedCount.ShouldBe(0);
            second.ExistingCount.ShouldBe(TaxonomyBaseDefaults.All.Count);

            // User customizes HookMacro prompt & label, deactivates TortureTest, and adds a 13th archetype
            var hook = await db.TaxonomyItems.FirstAsync(x => x.GroupKey == TaxonomyGroups.ShotArchetype && x.Code == "HookMacro", ct);
            hook.DisplayNameEn = "Custom Hook Macro";
            hook.MetadataJson = """{"promptTemplate":"Custom {name} {cue}","visualCueTemplate":"Custom cue"}""";

            var torture = await db.TaxonomyItems.FirstAsync(x => x.GroupKey == TaxonomyGroups.ShotArchetype && x.Code == "TortureTest", ct);
            torture.IsActive = false;

            var now = DateTimeOffset.UtcNow;
            db.TaxonomyItems.Add(new TaxonomyItem
            {
                Id = Guid.CreateVersion7(),
                Domain = TaxonomyDomains.ReelFactory,
                GroupKey = TaxonomyGroups.ShotArchetype,
                Code = "NightGlow",
                DisplayNameEn = "13. Night Glow",
                ShortLabel = "Night",
                SortOrder = 130,
                IsSystem = false,
                IsActive = true,
                MetadataJson = """{"promptTemplate":"Night glow {name} {cue}","visualCueTemplate":"Night {name}"}""",
                CreatedAt = now,
                UpdatedAt = now
            });
            await db.SaveChangesAsync(ct);
        }

        // Simulate app restart
        await using (var db2 = CreateDb())
        {
            var third = await TaxonomyBaseFeeder.EnsureSeededAsync(db2, TimeProvider.System, ct);
            third.AddedCount.ShouldBe(0);
            third.ExistingCount.ShouldBe(TaxonomyBaseDefaults.All.Count);

            var hookAfter = await db2.TaxonomyItems.AsNoTracking()
                .FirstAsync(x => x.GroupKey == TaxonomyGroups.ShotArchetype && x.Code == "HookMacro", ct);
            hookAfter.DisplayNameEn.ShouldBe("Custom Hook Macro");
            hookAfter.MetadataJson.ShouldContain("Custom {name} {cue}");

            var tortureAfter = await db2.TaxonomyItems.AsNoTracking()
                .FirstAsync(x => x.GroupKey == TaxonomyGroups.ShotArchetype && x.Code == "TortureTest", ct);
            tortureAfter.IsActive.ShouldBeFalse();

            var customAfter = await db2.TaxonomyItems.AsNoTracking()
                .FirstOrDefaultAsync(x => x.GroupKey == TaxonomyGroups.ShotArchetype && x.Code == "NightGlow", ct);
            customAfter.ShouldNotBeNull();
        }
    }

    [Fact]
    public async Task Legacy_Sqlite_Database_Upgrades_With_Zero_Row_Loss()
    {
        var ct = TestContext.Current.CancellationToken;
        var kitId = Guid.CreateVersion7();
        var clipId = Guid.CreateVersion7();
        var reelId = Guid.CreateVersion7();
        var presetId = Guid.CreateVersion7();
        var lookbookId = Guid.CreateVersion7();
        var now = new DateTimeOffset(2026, 12, 14, 12, 0, 0, TimeSpan.Zero);

        // 1. Migrate only up to the last pre-taxonomy migration
        await using (var db = CreateDb())
        {
            await db.Database.MigrateAsync("20261214191729_AddOutputClipIngestedAtIdIndex", ct);

            var proj = new Project { Id = Guid.CreateVersion7(), Name = "Legacy Studio", CreatedAt = now };
            var tpl = new WorkflowTemplate
            {
                Id = Guid.CreateVersion7(),
                Key = "t2v",
                Version = 1,
                Kind = TemplateKind.T2v,
                DisplayName = "T2V",
                WorkflowJson = "{}",
                WorkflowSha256 = "sha1",
                DescriptorJson = "{}",
                IsActive = true,
                CreatedAt = now
            };
            var kit = new MaterialKit
            {
                Id = kitId,
                NameEn = "Calacatta Gold",
                NameFa = "سنگ کالاکاتا",
                Slug = "calacatta-gold",
                Category = MaterialCategory.StoneAndMarble,
                CreatedAt = now,
                UpdatedAt = now
            };
            var job = new Job
            {
                Id = Guid.CreateVersion7(),
                ProjectId = proj.Id,
                TemplateId = tpl.Id,
                State = JobState.Completed,
                QueueOrder = 1024,
                MaterialKitId = kitId,
                ShotArchetype = ShotArchetype.HookMacro,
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
                PromptId = "pid-legacy",
                State = JobRunState.Succeeded,
                ResolvedWorkflowJson = "{}"
            };
            var clip = new OutputClip
            {
                Id = clipId,
                JobId = job.Id,
                JobRunId = run.Id,
                ProjectId = proj.Id,
                Status = ClipStatus.Approved,
                StatusChangedAt = now,
                StoragePath = "clips/legacy.mp4",
                PosterPath = "clips/legacy.jpg",
                Sha256 = "sha_legacy",
                SizeBytes = 1024,
                DurationMs = 3000,
                Width = 384,
                Height = 672,
                Fps = 24,
                VideoCodec = "h264",
                Prompt = "Legacy prompt",
                TemplateKey = "t2v",
                TemplateVersion = 1,
                SourceFile = "legacy.mp4",
                MaterialKitId = kitId,
                ShotArchetype = ShotArchetype.HookMacro,
                IngestedAt = now
            };
            var reel = new ReelDraft
            {
                Id = reelId,
                MaterialKitId = kitId,
                Title = "Legacy Reel",
                CreatedAt = now,
                UpdatedAt = now,
                Slots =
                [
                    new ReelSlot
                    {
                        Id = Guid.CreateVersion7(),
                        ReelDraftId = reelId,
                        OrderIndex = 0,
                        OutputClipId = clipId,
                        ShotArchetype = ShotArchetype.HookMacro,
                        TrimStartSec = 0,
                        TrimEndSec = 2.5
                    }
                ]
            };
            var preset = new PromptPreset
            {
                Id = presetId,
                PackKey = "film-framing",
                Category = PresetCategory.Framing,
                Key = "legacy-wide",
                Label = "Legacy Wide",
                PromptFragment = "wide shot",
                IsBuiltIn = false,
                SortOrder = 10,
                CreatedAt = now
            };
            var lookbook = new LookbookSubject
            {
                Id = lookbookId,
                ProjectId = proj.Id,
                Kind = LookbookKind.LightingRig,
                Name = "Neon Rig",
                Slug = "neon-rig",
                PromptAnchorText = "neon rim light",
                CreatedAt = now,
                UpdatedAt = now
            };

            db.Projects.Add(proj);
            db.WorkflowTemplates.Add(tpl);
            db.MaterialKits.Add(kit);
            db.Jobs.Add(job);
            db.JobRuns.Add(run);
            db.OutputClips.Add(clip);
            db.ReelDrafts.Add(reel);
            db.PromptPresets.Add(preset);
            db.LookbookSubjects.Add(lookbook);
            await db.SaveChangesAsync(ct);
        }

        // 2. Apply latest migration + Base Feeder
        await using (var dbUpgraded = CreateDb())
        {
            await dbUpgraded.Database.MigrateAsync(ct);
            await TaxonomyBaseFeeder.EnsureSeededAsync(dbUpgraded, TimeProvider.System, ct);

            (await dbUpgraded.MaterialKits.AsNoTracking().SingleAsync(k => k.Id == kitId, ct)).Category.ShouldBe(MaterialCategory.StoneAndMarble);
            (await dbUpgraded.OutputClips.AsNoTracking().SingleAsync(c => c.Id == clipId, ct)).ShotArchetype.ShouldBe(ShotArchetype.HookMacro);
            (await dbUpgraded.ReelSlots.AsNoTracking().SingleAsync(s => s.ReelDraftId == reelId, ct)).ShotArchetype.ShouldBe(ShotArchetype.HookMacro);
            (await dbUpgraded.PromptPresets.AsNoTracking().SingleAsync(p => p.Id == presetId, ct)).Category.ShouldBe(PresetCategory.Framing);
            (await dbUpgraded.LookbookSubjects.AsNoTracking().SingleAsync(l => l.Id == lookbookId, ct)).Kind.ShouldBe(LookbookKind.LightingRig);
            (await dbUpgraded.TaxonomyItems.AsNoTracking().CountAsync(ct)).ShouldBe(TaxonomyBaseDefaults.All.Count);
        }
    }
}
