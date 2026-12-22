<!-- refreshed: 2026-12-20 -->
# Database Map

**Analysis Date:** 2026-12-20

## Engine, Connection & Runtime Configuration

- **Provider:** SQLite via EF Core 10 (`Microsoft.EntityFrameworkCore.Sqlite`)
- **DbContext:** `StudioDbContext` (`src/ComfyOrchestrator.Infrastructure/Persistence/StudioDbContext.cs`), implementing `IStudioDbContext` (`src/ComfyOrchestrator.Application/Abstractions/Persistence/IStudioDbContext.cs`)
- **Database File:** `<Storage:MediaRoot>/db/studio.db` (default `./.data/db/studio.db`), registered in `src/ComfyOrchestrator.Infrastructure/DependencyInjection.cs`
- **SQLite Connection Pragmas:** Applied on every connection open (`ConnectionOpened` / `ConnectionOpenedAsync`) by `SqlitePragmaInterceptor` (`src/ComfyOrchestrator.Infrastructure/Persistence/SqlitePragmaInterceptor.cs`):
  - `PRAGMA journal_mode=WAL;`
  - `PRAGMA synchronous=NORMAL;`
  - `PRAGMA busy_timeout=5000;`
  - `PRAGMA foreign_keys=ON;`
- **Global Value Conversions (`StudioDbContext.OnModelCreating`):**
  - All `DateTimeOffset` and `DateTimeOffset?` properties are converted to/from ISO-8601 UTC round-trip strings (`ToUniversalTime().ToString("O")` / `DateTimeOffset.Parse(..., DateTimeStyles.RoundtripKind)`).
  - Enum properties are stored as strings (via `.HasConversion<string>()` or custom `ValueConverter`), except where noted.
- **Test Reset Endpoint:** In `Testing` environment (`src/ComfyOrchestrator.Api/Program.cs`), `POST /api/__test/reset` disables `foreign_keys`, deletes all 26 tables, re-enables `foreign_keys`, and re-runs `StorageInitializer.EnsureDirectories()` + `StorageInitializer.InitializeDatabaseAsync()`.

---

## Entity-Relationship Overview

```text
Projects ──┬──< Collections ──< CollectionClips >── OutputClips
           ├──< Assets ──< AssetRemoteCopies             ▲
           │      └──< AssetTags >── Tags <── ClipTags ──┘
           ├──< Batches ──< Jobs ──< JobRuns ──1:1── OutputClips
           │                  │                        │
           │                  └──< JobAssets >── Assets │
           ├──< PromptPresets                          │
           ├──< SceneBoards ──< LookbookSubjects       │
           │      └──< FilmSequences ──< FilmSequenceShots
           └───────────────────────────────────────────┘

MaterialKits ──┬──< ReelDrafts ──< ReelSlots >── OutputClips
               ├──< Assets (optional)
               ├──< Jobs (optional)
               └──< OutputClips (optional)

WorkflowTemplates ──< Batches / Jobs
TaxonomyItems (standalone registry: shot-archetype, material-category, preset-category, lookbook-kind)
ReelRecipes (standalone DB-backed rotating recipe catalog)
Settings (key/value store)
ConnectionEvents (ComfyUI server heartbeat log)
```

---

## Schema Inventory (26 Tables)

### 1. Core Organization & Settings (`src/ComfyOrchestrator.Domain/Entities/OrganizationEntities.cs`, `src/ComfyOrchestrator.Infrastructure/Persistence/Configurations/OrganizationConfigurations.cs`)

#### `Projects` (`Project`)
| Column | Type | Key / Constraints | Notes |
|---|---|---|---|
| `Id` | `Guid` | PK | Default project ID: `01900000-0000-7000-8000-000000000001` |
| `Name` | `string` | Required | `"Default Studio"` seeded if empty |
| `Description` | `string?` | Nullable | |
| `CreatedAt` | `DateTimeOffset` | Required (ISO-8601 UTC) | |
| `ArchivedAt` | `DateTimeOffset?` | Nullable (ISO-8601 UTC) | |

#### `Collections` (`Collection`)
| Column | Type | Key / Constraints | Notes |
|---|---|---|---|
| `Id` | `Guid` | PK | |
| `ProjectId` | `Guid` | FK → `Projects.Id` (`Cascade`), UQ(`ProjectId`, `Name`) | |
| `Name` | `string` | UQ(`ProjectId`, `Name`) | |
| `Description` | `string?` | Nullable | |
| `SortOrder` | `int` | Required | |
| `CreatedAt` | `DateTimeOffset` | Required | |

#### `CollectionClips` (`CollectionClip`)
| Column | Type | Key / Constraints | Notes |
|---|---|---|---|
| `CollectionId` | `Guid` | Composite PK (`CollectionId`, `ClipId`), FK → `Collections.Id` (`Cascade`) | |
| `ClipId` | `Guid` | Composite PK (`CollectionId`, `ClipId`), FK → `OutputClips.Id` (`Cascade`) | |
| `SortOrder` | `int` | Required | |
| `AddedAt` | `DateTimeOffset` | Required | |

#### `Tags` (`Tag`)
| Column | Type | Key / Constraints | Notes |
|---|---|---|---|
| `Id` | `Guid` | PK | |
| `Name` | `string` | `UseCollation("NOCASE")`, UQ(`Name`) | Case-insensitive unique tag names |
| `Color` | `string?` | Nullable | |

#### `ClipTags` (`ClipTag`)
| Column | Type | Key / Constraints | Notes |
|---|---|---|---|
| `ClipId` | `Guid` | Composite PK (`ClipId`, `TagId`), FK → `OutputClips.Id` (`Cascade`) | |
| `TagId` | `Guid` | Composite PK (`ClipId`, `TagId`), FK → `Tags.Id` (`Cascade`) | |

#### `AssetTags` (`AssetTag`)
| Column | Type | Key / Constraints | Notes |
|---|---|---|---|
| `AssetId` | `Guid` | Composite PK (`AssetId`, `TagId`), FK → `Assets.Id` (`Cascade`) | |
| `TagId` | `Guid` | Composite PK (`AssetId`, `TagId`), FK → `Tags.Id` (`Cascade`) | |

#### `Settings` (`Setting`)
| Column | Type | Key / Constraints | Notes |
|---|---|---|---|
| `Key` | `string` | PK | Stores `comfy.clientId`, `queue.paused`, `queue.pausedReason`, `queue.pausedMetaJson` |
| `Value` | `string` | Required | |

#### `ConnectionEvents` (`ConnectionEvent`)
| Column | Type | Key / Constraints | Notes |
|---|---|---|---|
| `Id` | `Guid` | PK | |
| `At` | `DateTimeOffset` | IX(`At`) | |
| `State` | `ServerConnectionState` (string) | Required | `Unknown \| Connected \| Degraded \| Disconnected` |
| `Detail` | `string` | Required | |
| `LatencyMs` | `int?` | Nullable | |

---

### 2. Assets & Remote Sync (`src/ComfyOrchestrator.Domain/Entities/AssetEntities.cs`, `src/ComfyOrchestrator.Infrastructure/Persistence/Configurations/AssetConfigurations.cs`)

#### `Assets` (`Asset`)
| Column | Type | Key / Constraints | Notes |
|---|---|---|---|
| `Id` | `Guid` | PK | |
| `ProjectId` | `Guid?` | FK → `Projects.Id` (`SetNull`) | |
| `MediaType` | `MediaType` (string) | IX(`MediaType`, `CreatedAt`) | `Image \| Video \| Audio` |
| `OriginalFileName` | `string` | Required | |
| `StoragePath` | `string` | Required | Relative to `MediaRoot` |
| `Sha256` | `string` | UQ(`Sha256`) | Content-addressed deduplication |
| `SizeBytes` | `long` | Required | |
| `MimeType` | `string` | Required | |
| `Width`, `Height`, `DurationMs` | `int?` | Nullable | FFprobe metadata |
| `Fps` | `double?` | Nullable | |
| `HasAudio` | `bool?` | Nullable | |
| `AudioChannels` | `int?` | Nullable | |
| `ProbeJson` | `string?` | Nullable | |
| `ThumbPath` | `string?` | Nullable | |
| `Origin` | `AssetOrigin` (string) | Required | `Upload \| ExtractedFromClip \| ExtractedFromAsset \| Generated` |
| `DerivedFromClipId` | `Guid?` | FK → `OutputClips.Id` (`SetNull`) | Clip frame extraction provenance |
| `DerivedFromAssetId` | `Guid?` | FK → `Assets.Id` (`SetNull`) | Library video frame capture provenance |
| `DerivedAtMs` | `int?` | Nullable | |
| `Label` | `string?` | Nullable | |
| `CreatedAt` | `DateTimeOffset` | IX(`MediaType`, `CreatedAt`) | |
| `DeletedAt` | `DateTimeOffset?` | Nullable | Soft delete |
| `MaterialKitId` | `Guid?` | FK → `MaterialKits.Id` (`SetNull`) | Layer B1 link |
| `SuggestedArchetype` | `string?` | MaxLength(64) | Layer B1 shot archetype hint |
| `IsReusableMotionRef` | `bool` | Default `false` | |
| `SceneBoardId` | `Guid?` | FK → `SceneBoards.Id` (`SetNull`) | Layer B2 link |
| `LookbookSubjectId` | `Guid?` | FK → `LookbookSubjects.Id` (`SetNull`) | Layer B2 link |
| `ShotCode` | `string?` | Nullable | Layer B2 shot code |

#### `AssetRemoteCopies` (`AssetRemoteCopy`)
| Column | Type | Key / Constraints | Notes |
|---|---|---|---|
| `AssetId` | `Guid` | Composite PK (`AssetId`, `ServerKey`), FK → `Assets.Id` (`Cascade`) | |
| `ServerKey` | `string` | Composite PK (`AssetId`, `ServerKey`) | |
| `RemoteName` | `string` | Required | |
| `RemoteSubfolder` | `string` | Required | |
| `RemoteType` | `string` | Default `"input"` | |
| `Transfer` | `string` | Default `"Http"` | |
| `UploadedAt` | `DateTimeOffset` | Required | |
| `VerifiedAt` | `DateTimeOffset?` | Nullable | |

---

### 3. Workflow Templates (`src/ComfyOrchestrator.Domain/Entities/TemplateEntities.cs`, `src/ComfyOrchestrator.Infrastructure/Persistence/Configurations/TemplateConfigurations.cs`)

#### `WorkflowTemplates` (`WorkflowTemplate`)
| Column | Type | Key / Constraints | Notes |
|---|---|---|---|
| `Id` | `Guid` | PK | |
| `Key` | `string` | UQ(`Key`, `Version`) | `"__external-import"` is reserved inactive system key |
| `Version` | `int` | UQ(`Key`, `Version`) | |
| `Kind` | `TemplateKind` (string) | Required | `T2v \| I2v \| R2v \| Other` |
| `DisplayName` | `string` | Required | |
| `WorkflowJson` | `string` | Required | Frozen ComfyUI API-format graph |
| `WorkflowSha256` | `string` | Required | |
| `DescriptorJson` | `string` | Required | Declarative `WorkflowTemplateDescriptor` |
| `DescriptorSchemaVersion` | `int` | Default `1` | |
| `IsActive` | `bool` | Required | |
| `Notes` | `string?` | Nullable | |
| `CreatedAt` | `DateTimeOffset` | Required | |

---

### 4. Queue, Batches, Jobs & Runs (`src/ComfyOrchestrator.Domain/Entities/JobQueueEntities.cs`, `src/ComfyOrchestrator.Infrastructure/Persistence/Configurations/JobQueueConfigurations.cs`)

#### `Batches` (`Batch`)
| Column | Type | Key / Constraints | Notes |
|---|---|---|---|
| `Id` | `Guid` | PK | |
| `ProjectId` | `Guid` | FK → `Projects.Id` (`Cascade`) | |
| `Name` | `string` | Required | |
| `TemplateId` | `Guid` | FK → `WorkflowTemplates.Id` (`Restrict`) | |
| `MatrixJson` | `string` | Required | |
| `JobCount` | `int` | Required | |
| `CreatedAt` | `DateTimeOffset` | Required | |

#### `Jobs` (`Job`)
| Column | Type | Key / Constraints | Notes |
|---|---|---|---|
| `Id` | `Guid` | PK | |
| `ProjectId` | `Guid` | FK → `Projects.Id` (`Cascade`) | |
| `BatchId` | `Guid?` | FK → `Batches.Id` (`SetNull`), IX(`BatchId`) | |
| `TemplateId` | `Guid` | FK → `WorkflowTemplates.Id` (`Restrict`) | |
| `ParamsJson` | `string` | Default `"{}"` | |
| `Label` | `string?` | Nullable | |
| `State` | `JobState` (string) | IX(`State`, `QueueOrder`) | Tolerant `ParseJobState`: `"Succeeded"` → `Completed`, unknown → `Failed` |
| `QueueOrder` | `long` | IX(`State`, `QueueOrder`) | Gap-1024 ordering |
| `AttemptCount` | `int` | Required | |
| `MaxAttempts` | `int` | Default `3` | |
| `CancelRequested` | `bool` | Required | |
| `ParentClipId` | `Guid?` | FK → `OutputClips.Id` (`SetNull`) | |
| `FailureKind` | `FailureKind?` (string) | Nullable | `Validation \| Oom \| Timeout \| Lost \| Transient \| Ingest \| Unknown` |
| `LastError` | `string?` | Nullable | |
| `CreatedAt`, `UpdatedAt` | `DateTimeOffset` | Required | |
| `StartedAt`, `CompletedAt` | `DateTimeOffset?` | Nullable | |
| `MaterialKitId` | `Guid?` | FK → `MaterialKits.Id` (`SetNull`) | |
| `ShotArchetype` | `string?` | MaxLength(64) | |
| `VisualCueSummary` | `string?` | Nullable | |
| `UpscaledFilePath` | `string?` | Nullable | |
| `UpscaledWidth`, `UpscaledHeight` | `int?` | Nullable | |
| `UpscaleStatus` | `ClipUpscaleStatus` (int) | Default `None` | |
| `UpscaleJobId`, `SourceClipIdForUpscale` | `Guid?` | Nullable | |
| `PresetKeysJson`, `CameraMetaJson` | `string?` | Nullable | Layer B2 preset metadata |
| `SceneBoardId` | `Guid?` | FK → `SceneBoards.Id` (`SetNull`) | |
| `LookbookSubjectId` | `Guid?` | FK → `LookbookSubjects.Id` (`SetNull`) | Legacy single-lookbook FK |
| `LookbookSubjectIdsJson` | `string?` | Nullable | Multi-lookbook JSON array |
| `ShotCode` | `string?` | Nullable | |

#### `JobAssets` (`JobAsset`)
| Column | Type | Key / Constraints | Notes |
|---|---|---|---|
| `JobId` | `Guid` | Composite PK (`JobId`, `Role`, `Ordinal`), FK → `Jobs.Id` (`Cascade`) | |
| `Role` | `string` | Composite PK (`JobId`, `Role`, `Ordinal`) | |
| `Ordinal` | `int` | Composite PK (`JobId`, `Role`, `Ordinal`) | |
| `AssetId` | `Guid` | FK → `Assets.Id` (`Restrict`) | |

#### `JobRuns` (`JobRun`)
| Column | Type | Key / Constraints | Notes |
|---|---|---|---|
| `Id` | `Guid` | PK | |
| `JobId` | `Guid` | FK → `Jobs.Id` (`Cascade`), UQ(`JobId`, `AttemptNo`) | |
| `AttemptNo` | `int` | UQ(`JobId`, `AttemptNo`) | |
| `ServerKey`, `ClientId` | `string` | Required | |
| `PromptId` | `string` | UQ(`PromptId`) | ComfyUI prompt ID |
| `State` | `JobRunState` (string) | Required | `Preparing \| Submitted \| Running \| Succeeded \| Failed \| Interrupted \| Lost` |
| `ResolvedWorkflowJson` | `string` | Required | |
| `SubmittedAt`, `StartedAt`, `FinishedAt` | `DateTimeOffset?` | Nullable | |
| `QueueWaitMs`, `ExecMs`, `PeakVramBytes` | `long?` | Nullable | |
| `NodeErrorsJson`, `ErrorType`, `ErrorMessage`, `TracebackTrunc`, `HistoryJson`, `ComfyVersion` | `string?` | Nullable | |
| `FreeCalled` | `bool` | Required | |

---

### 5. Output Clips (`src/ComfyOrchestrator.Domain/Entities/ClipEntities.cs`, `src/ComfyOrchestrator.Infrastructure/Persistence/Configurations/ClipConfigurations.cs`)

#### `OutputClips` (`OutputClip`)
| Column | Type | Key / Constraints | Notes |
|---|---|---|---|
| `Id` | `Guid` | PK, IX(`IngestedAt` DESC, `Id` DESC) | Keyset cursor pagination index |
| `JobRunId` | `Guid` | FK → `JobRuns.Id` (`Restrict`), UQ(`JobRunId`) | 1:1 with `JobRun` |
| `JobId` | `Guid` | FK → `Jobs.Id` (`Restrict`) | |
| `ProjectId` | `Guid` | FK → `Projects.Id` (`Cascade`), IX(`ProjectId`, `IngestedAt`) | |
| `Status` | `ClipStatus` (string) | IX(`Status`, `IngestedAt`) | `Inbox \| Starred \| Approved \| Published \| Archived` |
| `StatusChangedAt` | `DateTimeOffset` | Required | |
| `Note`, `PublishedUrl` | `string?` | Nullable | |
| `PublishedAt`, `DeletedAt` | `DateTimeOffset?` | Nullable | |
| `StoragePath`, `PosterPath` | `string` | Required | |
| `MediaType` | `MediaType` (string) | Default `Video`, Sentinel `-1` | `Image \| Video \| Audio` |
| `MimeType` | `string` | Default `"video/mp4"` | |
| `Sha256` | `string` | Required | |
| `SizeBytes` | `long` | Required | |
| `DurationMs`, `Width`, `Height` | `int` | Required | |
| `Fps` | `double` | Required | |
| `VideoCodec`, `Prompt`, `TemplateKey`, `SourceFile` | `string` | Required | |
| `HasAudio` | `bool` | Required | |
| `AudioCodec` | `string?` | Nullable | |
| `AudioChannels` | `int?` | Nullable | |
| `ProbeJson` | `string` | Default `"{}"` | |
| `Seed` | `long?` | Nullable | |
| `TemplateVersion` | `int` | Required | |
| `ParentClipId` | `Guid?` | FK → `OutputClips.Id` (`SetNull`) | |
| `IngestedAt` | `DateTimeOffset` | IX(`Status`, `IngestedAt`), IX(`ProjectId`, `IngestedAt`), IX(`IngestedAt` DESC, `Id` DESC) | |
| `MaterialKitId` | `Guid?` | FK → `MaterialKits.Id` (`SetNull`), IX(`MaterialKitId`, `ShotArchetype`) | |
| `ShotArchetype` | `string?` | MaxLength(64), IX(`MaterialKitId`, `ShotArchetype`) | |
| `VisualCueSummary` | `string?` | Nullable | |
| `UpscaledFilePath` | `string?` | Nullable | |
| `UpscaledWidth`, `UpscaledHeight` | `int?` | Nullable | |
| `UpscaleStatus` | `ClipUpscaleStatus` (string) | Default `None` | `None \| Queued \| Running \| Ready \| Failed` |
| `UpscaleJobId`, `SourceClipIdForUpscale` | `Guid?` | Nullable | |
| `PresetKeysJson`, `CameraMetaJson` | `string?` | Nullable | |
| `SceneBoardId` | `Guid?` | FK → `SceneBoards.Id` (`SetNull`) | |
| `LookbookSubjectId` | `Guid?` | FK → `LookbookSubjects.Id` (`SetNull`) | |
| `LookbookSubjectIdsJson` | `string?` | Nullable | Multi-lookbook JSON array |
| `ShotCode` | `string?` | Nullable | |

---

### 6. Layer B1 — Reel Factory (`MaterialKitEntities.cs`, `ReelEntities.cs`, `MaterialKitConfigurations.cs`, `ReelConfigurations.cs`)

#### `MaterialKits` (`MaterialKit`)
| Column | Type | Key / Constraints | Notes |
|---|---|---|---|
| `Id` | `Guid` | PK | |
| `NameEn`, `NameFa` | `string` | Required | Bilingual EN/FA |
| `Slug` | `string` | UQ(`Slug`) | |
| `Category` | `string` | MaxLength(64), Default `"Other"` | Taxonomy `material-category` |
| `PreferredRecipeId` | `string?` | Nullable | |
| `SellingPointsJson` | `string` | Default `"[]"` | |
| `HookClaimFa`, `DurabilityClaimFa`, `UseCaseClaimFa`, `LuxuryClaimFa`, `ComparisonClaimFa`, `CtaTextFa` | `string?` | Nullable | Farsi cue-sheet claims |
| `DefaultAspectRatio` | `string` | Default `"9:16"` | |
| `CreatedAt`, `UpdatedAt` | `DateTimeOffset` | Required | |

#### `ReelDrafts` (`ReelDraft`)
| Column | Type | Key / Constraints | Notes |
|---|---|---|---|
| `Id` | `Guid` | PK | |
| `MaterialKitId` | `Guid` | FK → `MaterialKits.Id` (`Cascade`), IX(`MaterialKitId`, `CreatedAt`) | |
| `Title` | `string` | Required | |
| `TargetDurationSec` | `double` | Default `15.0` | |
| `FarsiWordsPerSec` | `double` | Default `2.6` | |
| `Status` | `ReelDraftStatus` (string) | Required | `Draft \| Assembling \| Ready \| Failed \| Published` |
| `OutputMp4Path`, `CueSheetJsonPath`, `ElevenLabsPromptPath`, `ErrorMessage` | `string?` | Nullable | |
| `ActualDurationSec` | `double?` | Nullable | |
| `CreatedAt`, `UpdatedAt` | `DateTimeOffset` | IX(`MaterialKitId`, `CreatedAt`) | |

#### `ReelSlots` (`ReelSlot`)
| Column | Type | Key / Constraints | Notes |
|---|---|---|---|
| `Id` | `Guid` | PK | |
| `ReelDraftId` | `Guid` | FK → `ReelDrafts.Id` (`Cascade`), IX(`ReelDraftId`, `OrderIndex`) | |
| `OrderIndex` | `int` | IX(`ReelDraftId`, `OrderIndex`) | |
| `OutputClipId` | `Guid` | FK → `OutputClips.Id` (`Restrict`) | |
| `ShotArchetype` | `string` | MaxLength(64) | |
| `TrimStartSec`, `TrimEndSec` | `double` | Required | |
| `VisualCueOverride` | `string?` | Nullable | |
| `SellingPointIndex` | `int?` | Nullable | |

#### `ReelRecipes` (`ReelRecipeEntity`)
| Column | Type | Key / Constraints | Notes |
|---|---|---|---|
| `Id` | `Guid` | PK | |
| `Slug` | `string` | Required, MaxLength(64), UQ(`Slug`) | 5 system recipes seeded by `TaxonomyBaseFeeder` |
| `Name` | `string` | Required, MaxLength(160) | |
| `Description` | `string` | Required, MaxLength(500) | |
| `StepsJson` | `string` | Required, Default `"[]"` | |
| `SortOrder` | `int` | Required | |
| `IsSystem`, `IsActive` | `bool` | Required (`IsActive` default `true`) | |
| `CreatedAt`, `UpdatedAt` | `DateTimeOffset` | Required | |

---

### 7. Layer B2 — Film Studio (`PresetEntities.cs`, `SceneBoardEntities.cs`, `FilmSequenceEntities.cs`, `PresetConfigurations.cs`, `SceneBoardConfigurations.cs`, `FilmSequenceConfigurations.cs`)

#### `PromptPresets` (`PromptPreset`)
| Column | Type | Key / Constraints | Notes |
|---|---|---|---|
| `Id` | `Guid` | PK | |
| `ProjectId` | `Guid?` | FK → `Projects.Id` (`SetNull`) | |
| `PackKey` | `string` | Default `"custom"` | |
| `Category` | `string` | MaxLength(64), UQ(`Category`, `Key`) | `Framing \| CameraMove \| LightingStock \| Custom` |
| `Key` | `string` | UQ(`Category`, `Key`) | |
| `Label`, `PromptFragment` | `string` | Required | |
| `CameraMetaJson` | `string?` | Nullable | |
| `IsBuiltIn` | `bool` | Required | 17 built-in presets seeded by `BuiltInFilmPresetSeeder` |
| `SortOrder` | `int` | Required | |
| `CreatedAt` | `DateTimeOffset` | Required | |

#### `SceneBoards` (`SceneBoard`)
| Column | Type | Key / Constraints | Notes |
|---|---|---|---|
| `Id` | `Guid` | PK | |
| `ProjectId` | `Guid` | FK → `Projects.Id` (`Cascade`) | |
| `Title`, `SceneNumber` | `string` | Required | |
| `Slug` | `string` | UQ(`Slug`) | |
| `Synopsis`, `LocationNotes`, `TimeOfDay`, `MoodPaletteNotes` | `string?` | Nullable | |
| `DefaultOutputProfile` | `string` | Default `"16:9"` | |
| `TargetFps` | `double` | Default `24.0` | |
| `CreatedAt`, `UpdatedAt` | `DateTimeOffset` | Required | |

#### `LookbookSubjects` (`LookbookSubject`)
| Column | Type | Key / Constraints | Notes |
|---|---|---|---|
| `Id` | `Guid` | PK | |
| `ProjectId` | `Guid` | FK → `Projects.Id` (`Cascade`), IX(`ProjectId`, `Slug`) | |
| `SceneBoardId` | `Guid?` | FK → `SceneBoards.Id` (`SetNull`) | |
| `Kind` | `string` | MaxLength(64) | `Character \| Location \| Prop \| LightingRig` |
| `Name` | `string` | Required | |
| `Slug` | `string` | IX(`ProjectId`, `Slug`) | |
| `PromptAnchorText` | `string` | Required | |
| `Notes` | `string?` | Nullable | |
| `PrimaryReferenceAssetId` | `Guid?` | FK → `Assets.Id` (`SetNull`) | |
| `CreatedAt`, `UpdatedAt` | `DateTimeOffset` | Required | |

#### `FilmSequences` (`FilmSequence`)
| Column | Type | Key / Constraints | Notes |
|---|---|---|---|
| `Id` | `Guid` | PK | |
| `ProjectId` | `Guid` | FK → `Projects.Id` (`Cascade`), IX(`ProjectId`, `CreatedAt`) | |
| `SceneBoardId` | `Guid?` | FK → `SceneBoards.Id` (`SetNull`) | |
| `Title` | `string` | Required | |
| `OutputProfile` | `string` | Default `"16:9"` | `16:9 \| 2.39:1 \| 1.85:1 \| 9:16` |
| `ScaleMode` | `SequenceScaleMode` (string) | Default `FitLetterbox` | `FillCrop \| FitLetterbox` |
| `TargetFps` | `double` | Default `24.0` | |
| `BurnInSlate` | `bool` | Default `true` | |
| `PreferUpscaled` | `bool` | Default `true` | |
| `Status` | `FilmSequenceStatus` (string) | Default `Draft` | `Draft \| Assembling \| Ready \| Failed` |
| `OutputMp4Path`, `ErrorMessage` | `string?` | Nullable | |
| `ActualDurationSec` | `double?` | Nullable | |
| `CreatedAt`, `UpdatedAt` | `DateTimeOffset` | IX(`ProjectId`, `CreatedAt`) | |

#### `FilmSequenceShots` (`FilmSequenceShot`)
| Column | Type | Key / Constraints | Notes |
|---|---|---|---|
| `Id` | `Guid` | PK | |
| `FilmSequenceId` | `Guid` | FK → `FilmSequences.Id` (`Cascade`), IX(`FilmSequenceId`, `OrderIndex`) | |
| `OrderIndex` | `int` | IX(`FilmSequenceId`, `OrderIndex`) | |
| `OutputClipId` | `Guid` | FK → `OutputClips.Id` (`Restrict`) | |
| `ShotCode`, `DirectorNote` | `string?` | Nullable | |
| `TrimStartSec`, `TrimEndSec` | `double` | Required | |
| `HoldDurationSec` | `double` | Default `2.0` | Still image hold duration |
| `CreatedAt` | `DateTimeOffset` | Required | |

---

### 8. Dynamic Taxonomies (`TaxonomyEntities.cs`, `TaxonomyConfigurations.cs`)

#### `TaxonomyItems` (`TaxonomyItem`)
| Column | Type | Key / Constraints | Notes |
|---|---|---|---|
| `Id` | `Guid` | PK | |
| `Domain` | `string` | Required, MaxLength(64), IX(`Domain`, `GroupKey`, `SortOrder`) | `reel-factory \| film-studio` |
| `GroupKey` | `string` | Required, MaxLength(64), UQ(`GroupKey`, `Code`), IX(`Domain`, `GroupKey`, `SortOrder`) | `shot-archetype \| material-category \| preset-category \| lookbook-kind` |
| `Code` | `string` | Required, MaxLength(64), UQ(`GroupKey`, `Code`) | |
| `LegacyName` | `string?` | MaxLength(64) | |
| `LegacyIntId` | `int?` | Nullable | |
| `DisplayNameEn` | `string` | Required, MaxLength(160) | |
| `DisplayNameFa`, `ShortLabel`, `BadgeColor` | `string?` | MaxLength(160 / 48 / 32) | |
| `SortOrder` | `int` | IX(`Domain`, `GroupKey`, `SortOrder`) | |
| `IsSystem`, `IsActive` | `bool` | Required (`IsActive` default `true`) | |
| `MetadataJson` | `string` | Required, Default `"{}"` | |
| `CreatedAt`, `UpdatedAt` | `DateTimeOffset` | Required | |

---

## EF Core Migrations (12 Additive Migrations)

Location: `src/ComfyOrchestrator.Infrastructure/Persistence/Migrations/`

1. `20261202075147_InitialCreate` — Base schema (`Projects`, `Collections`, `CollectionClips`, `Assets`, `AssetRemoteCopies`, `WorkflowTemplates`, `Batches`, `Jobs`, `JobAssets`, `JobRuns`, `OutputClips`, `Tags`, `ClipTags`, `AssetTags`, `Settings`, `ConnectionEvents`)
2. `20261203153538_AddReelFactory` — `MaterialKits`, `ReelDrafts`, `ReelSlots`, plus Reel Factory columns on `Assets`, `Jobs`, `OutputClips`
3. `20261203165946_AddReelFactoryScale` — Scale extensions for Material Kits / Reels
4. `20261203190156_AddClipUpscaling` — Upscale tracking columns (`UpscaledFilePath`, `UpscaledWidth`, `UpscaledHeight`, `UpscaleStatus`, `UpscaleJobId`, `SourceClipIdForUpscale`) on `Jobs` and `OutputClips`
5. `20261213121344_AddOutputClipMediaType` — `OutputClips.MediaType` and `OutputClips.MimeType`
6. `20261213122141_AddPromptPresets` — `PromptPresets` table and `PresetKeysJson`/`CameraMetaJson` on `Jobs` and `OutputClips`
7. `20261213122429_AddSceneBoardsAndLookbooks` — `SceneBoards`, `LookbookSubjects`, plus `SceneBoardId`, `LookbookSubjectId`, `ShotCode` on `Assets`, `Jobs`, `OutputClips`
8. `20261213122756_AddFilmSequences` — `FilmSequences`, `FilmSequenceShots`
9. `20261214191729_AddOutputClipIngestedAtIdIndex` — Descending keyset cursor index `OutputClips (IngestedAt DESC, Id DESC)`
10. `20261218102127_AddDynamicTaxonomies` — `TaxonomyItems` with UQ(`GroupKey`, `Code`) and IX(`Domain`, `GroupKey`, `SortOrder`)
11. `20261218103301_AddReelRecipes` — `ReelRecipes` with UQ(`Slug`)
12. `20261218184514_AddMultiLookbookBindings` — Nullable `LookbookSubjectIdsJson` on `Jobs` and `OutputClips`
13. `20261222131610_AddAssetDerivedFromAsset` — Nullable self-referencing `DerivedFromAssetId` on `Assets` + `AssetOrigin.ExtractedFromAsset`

Add new migrations via:
```powershell
dotnet tool run dotnet-ef migrations add <Name> --project src/ComfyOrchestrator.Infrastructure --startup-project src/ComfyOrchestrator.Api --output-dir Persistence/Migrations
```

---

## Startup Initialization & Idempotent Seeding

Executed at startup in `StorageInitializer.InitializeDatabaseAsync` (`src/ComfyOrchestrator.Infrastructure/Storage/StorageInitializer.cs`):

1. `await db.Database.MigrateAsync(ct)` — Applies pending additive EF Core migrations.
2. `UPDATE Jobs SET State = 'Completed' WHERE State = 'Succeeded'` — Normalizes legacy rows.
3. Seeds default `Project` (`Id = 01900000-0000-7000-8000-000000000001`, `"Default Studio"`) if `Projects` is empty.
4. Seeds `Settings["comfy.clientId"]` if absent.
5. `BuiltInFilmPresetSeeder.EnsureSeededAsync` (`src/ComfyOrchestrator.Infrastructure/Persistence/BuiltInFilmPresetSeeder.cs`) — Idempotently seeds 17 built-in `PromptPresets` from `BuiltInFilmPresetCatalog.All` without overwriting user edits.
6. `TaxonomyBaseFeeder.EnsureSeededAsync` (`src/ComfyOrchestrator.Infrastructure/Persistence/TaxonomyBaseFeeder.cs`) — Idempotently seeds 28 `TaxonomyItems` (`TaxonomyBaseDefaults.All`) and 5 `ReelRecipes` (`ReelRecipeCatalog.All`) without overwriting user edits.
7. Invalidates and warms `ITaxonomyRegistry` (`TaxonomyRegistryService`).

---

## Database Invariants

- **Additive-Only Schema Changes:** New columns on shared tables (`Assets`, `Jobs`, `OutputClips`) must be nullable or define safe defaults; verified by `TaxonomyBaseFeederTests.Legacy_Sqlite_Database_Upgrades_With_Zero_Row_Loss`.
- **Tolerant `JobState` Parsing:** `JobConfiguration.ParseJobState` maps `'Succeeded'` (case-insensitive) to `JobState.Completed` and unknown strings to `JobState.Failed`.
- **Hidden System Provenance (`__external-import`):** External takes imported via `POST /api/scene-boards/{id}/import-take` attach to an idempotent inactive `WorkflowTemplate` (`Key = "__external-import"`) and synthetic completed `Job`/`JobRun` to satisfy `OutputClips` FKs without relaxing foreign key constraints.

---

*Database map: 2026-12-20*
