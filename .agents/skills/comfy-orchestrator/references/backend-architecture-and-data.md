# Backend Architecture & Data Model

## Solution Layout (`ComfyOrchestrator.slnx`)
- `src/ComfyOrchestrator.Domain/` — Pure .NET 10 BCL domain layer: `Entities/`, `Enums/DomainEnums.cs` (12 engine/protocol C# enums), `Services/` (`JobStateMachine`, `BatchMatrixExpander`), `Catalogs/` (`ArchetypePromptLibrary`, `BuiltInFilmPresetCatalog`, `ReelRecipeCatalog`, `TaxonomyBaseDefaults`).
- `src/ComfyOrchestrator.Application/` — Clean Architecture application layer: `Abstractions/` ports (`IStudioDbContext`, `IComfyGateway`, `IMediaTool`, `IStudioEventBus`, `IQueueWakeupSignal`, `IServerStatusMonitor`, `IAssetRemoteSyncService`, `IAssetTransferStrategy`), `Options/StudioOptions.cs`, `Common/` (`Result`, `StoredFileResponse`, `MediaTypeDetector`, `StudioDefaults`), and feature services/DTOs under `Features/`.
- `src/ComfyOrchestrator.Infrastructure/` — Persistence (`Persistence/StudioDbContext.cs`, `Configurations/`, `Migrations/`, `SqlitePragmaInterceptor.cs`, `BuiltInFilmPresetSeeder.cs`, `TaxonomyBaseFeeder.cs`), `Media/FfmpegMediaTool.cs`, `Comfy/ComfyGatewayAdapter.cs`, `Queue/` (`GpuWorker`, `IngestPipeline`, `QueueWakeupSignal`), `Server/` (`HeartbeatService`, `ServerStatusMonitor`), `Storage/` (`StorageInitializer`, `AssetTransferStrategies`), and `Taxonomies/TaxonomyRegistryService.cs`.
- `src/ComfyOrchestrator.Api/` — Thin ASP.NET Core `.NET 10` host (`Program.cs`), Minimal API endpoint adapters + `StudioHub` under `Features/`, `Common/ResultHttpExtensions.cs`, and `Infrastructure/Security/ApiKeyMiddleware.cs`.
- `src/ComfyOrchestrator.Comfy/` — `IComfyUiClient`, `HttpComfyUiClient`, `InMemoryFakeComfyUiClient`, `ComfyUiOptions`, `ComfyModels.cs`.
- `src/ComfyOrchestrator.MockComfy/` — Standalone + in-proc ComfyUI emulator (`:8189` default; `:8191` in Playwright E2E) with PascalCase `/object_info` dictionary (including `COMFY_DYNAMICCOMBO_V3` mock node schemas).
- `tests/ComfyOrchestrator.UnitTests/` — **34 unit tests** across 8 test classes (`ArchitectureBoundaryTests`, `AuditRegressionUnitTests`, `JobStateMachineTests`, `MigrationIntegrityTests`, `NleTimelineExporterTests`, `PersistenceSchemaTests`, `TaxonomyBaseFeederTests`, `TemplateBinderTests`).
- `tests/ComfyOrchestrator.IntegrationTests/` — **36 integration tests** across 15 test classes (`AuditRegressionIntegrationTests`, `ComfyUiClientContractTests`, `ContractBaselineTests`, `FilmSequenceIntegrationTests`, `GalleryAndTriageIntegrationTests`, `MaterialKitIntegrationTests`, `OrchestratorPipelineTests`, `PresetsIntegrationTests`, `ReelAssemblyIntegrationTests`, `ReelFactoryScaleIntegrationTests`, `SceneBoardsIntegrationTests`, `SequenceAssemblyAndImageMediaTests`, `ServerStatusIntegrationTests`, `TaxonomyIntegrationTests`, `V12UxApiIntegrationTests`).

## Vertical Slices & Key Routes (`Api/Features/` + `Application/Features/`)
> **OpenAPI Baseline Lockstep (`tests/ComfyOrchestrator.IntegrationTests/ContractBaselineTests.cs`):** Asserts the exact `StringComparer.Ordinal`-sorted `"METHOD /api/..."` route list from `/openapi/v1.json`. Update `expectedRoutes` whenever adding or modifying any endpoint (note ASCII sort order: `PATCH /api/clips/batch` sorts before `PATCH /api/clips/{id}`).

| Slice | Key Files (`Api` / `Application` / `Infrastructure`) | Notable Routes & Contracts |
|---|---|---|
| `Assets` | `Api/Features/Assets/AssetEndpoints.cs`, `Application/Features/Assets/AssetService.cs`, `Infrastructure/Storage/AssetTransferStrategies.cs` | `GET/POST /api/assets`, `POST /api/assets/from-clip`, **`POST /api/assets/{id}/capture-frame`** (FFmpeg lossless PNG frame capture with EOF clamping + SHA-256 dedup), `GET /api/assets/{id}/{content,thumb}`, `PATCH/DELETE /api/assets/{id}` |
| `Batches` | `Api/Features/Batches/BatchEndpoints.cs`, `Application/Features/Batches/BatchService.cs`, `Domain/Services/BatchMatrixExpander.cs` | `POST /api/batches`, `POST /api/batches/preview`, `GET /api/batches/{id}`, `POST /api/batches/{id}/cancel` |
| `Clips` | `Api/Features/Clips/ClipEndpoints.cs`, `Application/Features/Clips/{ClipService,ClipDtos}.cs` | `GET /api/clips`, `GET /api/clips/paged` (keyset cursor), `GET/PATCH/DELETE /api/clips/{id}`, **`PATCH /api/clips/batch`** (bulk status, `sceneBoardId`/`clearSceneBoard`, `shotCode`, or caller-ordered `autoNumberPrefix` + `autoNumberStart`/`autoNumberStep`, `addTag`, `collectionId`; `POST /api/clips/bulk` delegates to `BatchPatchAsync`), `POST /api/clips/{id}/{rerun,extract-frame,promote-asset}` |
| `Hub` | `Api/Features/Hub/StudioHub.cs`, `Application/Abstractions/Events/IStudioEventBus.cs` | `/hubs/studio` SignalR real-time bus |
| `Jobs` | `Api/Features/Jobs/JobEndpoints.cs`, `Application/Features/Jobs/{JobService,UpscaleCancellationHelper}.cs` | `POST /api/jobs`, `GET/DELETE /api/jobs/{id}`, `POST /api/jobs/{id}/{cancel,retry}`, `POST /api/jobs/retry-failed` |
| `MaterialKits` | `Api/Features/MaterialKits/MaterialKitEndpoints.cs`, `Application/Features/MaterialKits/{MaterialKitService,MaterialKitCsvHelper}.cs` | `/api/material-kits` (`enqueue-kit`, `enqueue-bulk`, `import-csv`, `import-template.csv`) |
| `Organization` | `Api/Features/Organization/OrganizationEndpoints.cs`, `Application/Features/Organization/OrganizationService.cs` | `/api/projects`, `/api/collections`, `/api/tags` |
| `Presets` | `Api/Features/Presets/PresetEndpoints.cs`, `Application/Features/Presets/PresetService.cs`, `Infrastructure/Persistence/BuiltInFilmPresetSeeder.cs` | `GET/POST /api/presets`, `PUT/DELETE /api/presets/{id}`, `GET /api/presets/export`, `POST /api/presets/import` |
| `Queue` | `Api/Features/Queue/QueueEndpoints.cs`, `Application/Features/Queue/{QueueService,QueueDtos}.cs`, `Infrastructure/Queue/{GpuWorker,IngestPipeline,QueueWakeupSignal}.cs` | `GET /api/queue` (returns `paused`, `pausedReason`, `pauseDetails`, and `JobSummaryDto` incl. `SceneBoardId`, `LookbookSubjectId`, `ShotCode`, `PresetKeys`), `POST /api/queue/{pause,resume,clear-pending,reorder}`, **`POST /api/queue/retry-and-resume`** (retries failed job + resets failure counter + clears pause metadata + wakes worker) |
| `Reels` | `Api/Features/Reels/ReelEndpoints.cs`, `Application/Features/Reels/{ReelService,ReelAssemblerService,ReelCueSheetGenerator}.cs` | `/api/reels` (`auto-draft`, `upscale-clips`, `assemble`, `cue-sheet`, `recipes`) |
| `SceneBoards` | `Api/Features/SceneBoards/SceneBoardEndpoints.cs`, `Application/Features/SceneBoards/{SceneBoardService,SceneBoardDtos}.cs` | `GET/POST /api/scene-boards`, `GET/PUT/DELETE /api/scene-boards/{id}`, `GET /api/scene-boards/lookbooks`, `POST /api/scene-boards/{id}/lookbooks`, `PUT/DELETE /api/scene-boards/lookbooks/{subjectId}`, **`POST /api/scene-boards/{id}/enqueue-exploration`** (supports structured `Beats[]` with per-beat `LookbookSubjectIds[]` & `PresetKeys[]`, plus `AutoIncrementShotCodes` `+10` numbering), **`POST /api/scene-boards/{id}/import-take`** (512 MB multipart image/video upload -> FFprobe + poster -> `OutputClip` take) |
| `SequenceAssembly` | `Application/Features/SequenceAssembly/{SequenceAssemblerService,SequenceOutputProfile}.cs` | Shared FFmpeg multi-aspect (`16:9`, `2.39:1`, `1.85:1`, `9:16`) silent (`-an`) mixed Still+Video assembler with `FitLetterbox`/`FillCrop` & `BurnInSlate` |
| `FilmSequences` | `Api/Features/FilmSequences/FilmSequenceEndpoints.cs`, `Application/Features/FilmSequences/{FilmSequenceService,NleTimelineExporter}.cs` | `GET/POST /api/film-sequences`, `GET /api/film-sequences/profiles`, `GET/PUT/DELETE /api/film-sequences/{id}`, `POST /api/film-sequences/{id}/{upscale-shots,assemble}`, `GET /api/film-sequences/{id}/export.otio` (`?uriMode=absolute\|relative`), `export.edl`, `export-shotlist.json`, `video` |
| `Server` | `Api/Features/Server/ServerEndpoints.cs`, `Application/Features/Server/{ServerService,ServerDtos}.cs` | `GET /api/server/status` (includes `queuePaused`, `queuePausedReason`, `queuePauseDetails`), `POST /api/server/free`, `/api/healthz`, `/api/readyz` |
| `Templates` | `Api/Features/Templates/TemplateEndpoints.cs`, `Application/Features/Templates/{TemplateService,TemplateBinder,TemplateValidator,TemplateDescriptorModels}.cs` | `GET /api/templates` (filters out `__external-import`), **`GET /api/templates/server-catalog`**, `GET /api/templates/{id,schema}`, `POST /api/templates/{validate,import}`, `PATCH /api/templates/{id}/active`, `POST /api/templates/{id}/{dry-run,check-server}`, **`POST /api/templates/{id}/smoke-test`** |
| `Taxonomies` | `Api/Features/Taxonomies/TaxonomyEndpoints.cs`, `Application/Features/Taxonomies/TaxonomyService.cs`, `Infrastructure/Taxonomies/TaxonomyRegistryService.cs` | `/api/taxonomies` (`seed-defaults`, `export`, `import`, `/{groupKey}`, `PATCH /{groupKey}/{id}/active`) |

## Database (`StudioDbContext.cs` + SQLite WAL)
- **Pragmas (`SqlitePragmaInterceptor.cs`):** `journal_mode=WAL`, `synchronous=NORMAL`, `busy_timeout=5000`, `foreign_keys=ON`.
- **Tolerant `JobState` Converter & Startup Normalization:**
  - `JobConfiguration.ParseJobState` (`Infrastructure/Persistence/Configurations/JobQueueConfigurations.cs`) maps legacy `'Succeeded'` (case-insensitive) to `JobState.Completed` and unknown strings to `JobState.Failed` so `GET /api/queue` can never throw a 500 enum parse exception on older DB rows.
  - `StorageInitializer.InitializeDatabaseAsync` (`Infrastructure/Storage/StorageInitializer.cs`) runs `UPDATE Jobs SET State = 'Completed' WHERE State = 'Succeeded'` at startup.
- **Hidden System Provenance (`__external-import`):**
  - `SceneBoardService.ImportExternalTakeAsync` ensures an idempotent inactive `WorkflowTemplate` with `Key = TemplateService.ExternalImportTemplateKey` (`"__external-import"`) and creates a completed synthetic `Job`/`JobRun` row so imported external takes satisfy `OutputClips` foreign keys without a destructive SQLite table rebuild.
  - `TemplateService.ListAsync` excludes `"__external-import"` from all template listings, and `ClipService.RerunAsync` rejects re-running `__external-import` clips with a clean validation error.
- **EF Core Migrations (`src/ComfyOrchestrator.Infrastructure/Persistence/Migrations/`):**
  1. `20261202075147_InitialCreate`
  2. `20261203153538_AddReelFactory`
  3. `20261203165946_AddReelFactoryScale`
  4. `20261203190156_AddClipUpscaling`
  5. `20261213121344_AddOutputClipMediaType` (`OutputClip.MediaType`, `MimeType`)
  6. `20261213122141_AddPromptPresets` (`PromptPresets`, `PresetKeysJson`, `CameraMetaJson`)
  7. `20261213122429_AddSceneBoardsAndLookbooks` (`SceneBoards`, `LookbookSubjects`, `SceneBoardId`, `LookbookSubjectId`, `ShotCode`)
  8. `20261213122756_AddFilmSequences` (`FilmSequences`, `FilmSequenceShots`)
  9. `20261214191729_AddOutputClipIngestedAtIdIndex` (`OutputClips (IngestedAt DESC, Id DESC)`)
  10. `20261218102127_AddDynamicTaxonomies` (`TaxonomyItems` `(GroupKey, Code)` UQ)
  11. `20261218103301_AddReelRecipes` (`ReelRecipes` `Slug` UQ)
  12. `20261218184514_AddMultiLookbookBindings` (nullable `LookbookSubjectIdsJson` on `Jobs` and `OutputClips`; verified zero-row-loss upgrade in `TaxonomyBaseFeederTests.Legacy_Sqlite_Database_Upgrades_With_Zero_Row_Loss`)
  13. `20261222131610_AddAssetDerivedFromAsset` (nullable self-referencing `DerivedFromAssetId` on `Assets` + `AssetOrigin.ExtractedFromAsset` for Library video frame capture)

### Core Entities (`src/ComfyOrchestrator.Domain/Entities/`)
| Entity | Key Columns & Relationships |
|---|---|
| `Project` / `Collection` / `Tag` / `Setting` | Default project ID `01900000-0000-7000-8000-000000000001`; `Settings` stores `queue.paused`, `queue.pausedReason`, `queue.pausedMetaJson` |
| `Asset` / `AssetRemoteCopy` | `MediaType` (`Image\|Video\|Audio`), `Sha256` (UQ), `MaterialKitId?`, `SuggestedArchetype?`, `SceneBoardId?`, `LookbookSubjectId?`, `ShotCode?`, `DerivedFromClipId?`, `DerivedFromAssetId?`, `DerivedAtMs?`; `AssetRemoteCopy` `(AssetId, ServerKey)` PK |
| `WorkflowTemplate` | `(Key, Version)` UQ, `Kind` (`T2v\|I2v\|R2v\|Other`), `WorkflowJson`, `DescriptorJson`, `IsActive` (`"__external-import"` reserved inactive system key) |
| `Job` / `JobRun` | `State` (tolerant `JobConfiguration.ParseJobState`), `QueueOrder` (gap 1024), `ParamsJson`, `MaterialKitId?`, `ShotArchetype?`, `SceneBoardId?`, `LookbookSubjectId?`, `LookbookSubjectIdsJson?`, `ShotCode?`, `PresetKeysJson?`, `SourceClipIdForUpscale?` |
| `OutputClip` | `JobRunId` (UQ), `Status` (`Inbox\|Starred\|Approved\|Published\|Archived`), `MediaType`, `MimeType`, `MaterialKitId?`, `ShotArchetype?`, `SceneBoardId?`, `LookbookSubjectId?`, `LookbookSubjectIdsJson?`, `ShotCode?`, `PresetKeysJson?`, `UpscaleStatus`, `UpscaledFilePath?` |
| `MaterialKit` / `ReelDraft` / `ReelSlot` / `ReelRecipeEntity` | Layer B1 Reel Factory catalog, 6-slot vertical storyboard drafts, and DB-backed rotating recipes |
| `PromptPreset` | `PackKey`, `Category` (`Framing\|CameraMove\|LightingStock\|Custom`), `Key`, `Label`, `PromptFragment`, `CameraMetaJson?`, `IsBuiltIn` (17 seeded presets) |
| `SceneBoard` / `LookbookSubject` | `SceneNumber`, `Slug` (UQ), `Synopsis?`, `LocationNotes?`, `TimeOfDay?`, `MoodPaletteNotes?`, `DefaultOutputProfile` (`"16:9"`), `TargetFps` (`24.0`); `LookbookSubject` (`Kind`: `Character\|Location\|Prop\|LightingRig`, `PromptAnchorText`, `PrimaryReferenceAssetId?`) |
| `FilmSequence` / `FilmSequenceShot` | `SceneBoardId?`, `OutputProfile` (`16:9\|2.39:1\|1.85:1\|9:16`), `ScaleMode` (`FitLetterbox\|FillCrop`), `TargetFps`, `BurnInSlate`, `PreferUpscaled`, `Status`; shots store `ShotCode?`, `DirectorNote?`, `TrimStartSec`, `TrimEndSec`, `HoldDurationSec` |
| `TaxonomyItem` | `(GroupKey, Code)` UQ across `shot-archetype`, `material-category`, `preset-category`, `lookbook-kind` |

## SignalR Hub (`/hubs/studio`, `StudioHub.cs`)
- All events carry monotonic `seq` (`IStudioEventBus.NextSeq()`).
- Events: `ServerStatus`, `QueueState` (includes `paused`, `reason`, `pauseDetails`), `JobChanged`, `JobProgress` (includes `step`, `maxStep`, `overallPct`, step-based `etaSec`, `sceneBoardId`, `shotCode`), `QueueReordered`, `ClipReady` (includes `clipId`, `jobId`, `sceneBoardId`, `shotCode`, `mediaType`), `ClipUpscaled`, `Alert`, `ReelAssembled`, `ReelAssemblyFailed`, `FilmSequenceAssembled`, `FilmSequenceAssemblyFailed`.

## Configuration Keys (`StudioOptions.cs` & `appsettings*.json`)
- `ComfyUi`: `Provider` (`Http`\|`InMemoryFake`), `BaseUrl` (`192.168.1.156:8188` in `appsettings.Development.json`; `127.0.0.1:8189` in `appsettings.json`), `HeartbeatSeconds`, `RequestTimeoutSeconds`, `AssetTransfer`, `Free:Policy` (`OnOomAndIdle`).
- `Queue`: `MaxOomRetries`, `MaxAttempts`, `JobTimeoutSeconds`, `AutoPauseAfterConsecutiveFailures`, `MaxBatchSize` (`500`), `PollIntervalMs`, `IdleWakeMs`.
- `Storage:MediaRoot`: `./.data` (dev) — stores `db/`, `backups/`, `assets/`, `clips/`, `upscaled/`, `reels/`, `sequences/`, `tmp/`.
- `Media`: `FfmpegPath`, `FfprobePath` (`FfmpegMediaTool.ResolveTool` checks `tools/ffmpeg/` and falls back to `PATH`).
- `Security:ApiKey`: optional `X-Api-Key` header / `access_token` query (`ApiKeyMiddleware.cs`).
