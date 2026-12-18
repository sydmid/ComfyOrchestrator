# Backend Architecture & Data Model

## Solution Layout (`ComfyOrchestrator.slnx`)
- `src/ComfyOrchestrator.Domain/` — Pure .NET 10 BCL domain layer: `Entities/`, `Enums/DomainEnums.cs` (12 engine/protocol C# enums), `Services/` (`JobStateMachine`, `BatchMatrixExpander`), `Catalogs/` (`ArchetypePromptLibrary`, `BuiltInFilmPresetCatalog`, `ReelRecipeCatalog`, `TaxonomyBaseDefaults`).
- `src/ComfyOrchestrator.Application/` — Clean Architecture application layer: `Abstractions/` ports (`IStudioDbContext`, `IComfyGateway`, `IMediaTool`, `IStudioEventBus`, `IQueueWakeupSignal`, `IServerStatusMonitor`, `IAssetRemoteSyncService`, `IAssetTransferStrategy`), `Options/StudioOptions.cs`, `Common/` (`Result`, `StoredFileResponse`, `MediaTypeDetector`, `StudioDefaults`), and feature services/DTOs under `Features/`.
- `src/ComfyOrchestrator.Infrastructure/` — Persistence (`Persistence/StudioDbContext.cs`, `Configurations/`, `Migrations/`, `SqlitePragmaInterceptor.cs`, `BuiltInFilmPresetSeeder.cs`), `Media/FfmpegMediaTool.cs`, `Comfy/ComfyGatewayAdapter.cs`, `Queue/` (`GpuWorker`, `IngestPipeline`, `QueueWakeupSignal`), `Server/` (`HeartbeatService`, `ServerStatusMonitor`), and `Storage/` (`StorageInitializer`, `AssetTransferStrategies`).
- `src/ComfyOrchestrator.Api/` — Thin ASP.NET Core `.NET 10` host (`Program.cs`), Minimal API endpoint adapters + `StudioHub` under `Features/`, `Common/ResultHttpExtensions.cs`, and `Infrastructure/Security/ApiKeyMiddleware.cs`.
- `src/ComfyOrchestrator.Comfy/` — `IComfyUiClient`, `HttpComfyUiClient`, `InMemoryFakeComfyUiClient`, `ComfyUiOptions`, `ComfyModels.cs`.
- `src/ComfyOrchestrator.MockComfy/` — Standalone + in-proc ComfyUI emulator (`:8189` default).
- `tests/ComfyOrchestrator.UnitTests/` — 27 unit tests (architecture boundaries, migration integrity, state machine, schema, template binder, NLE timeline, `TaxonomyBaseFeeder` idempotency & legacy SQLite upgrade, audit regressions).
- `tests/ComfyOrchestrator.IntegrationTests/` — 31 integration tests (OpenAPI/wire contract baseline, pipeline, gallery, Material Kits, I2V auto-binding, Reel assembly, selective upscaling, scale/CSV, v1.2 template toggle/cursor pagination/batch retry, dynamic taxonomies & DB-backed `ReelRecipes`).

## Vertical Slices (`Api/Features/` + `Application/Features/` + `Domain/` + `Infrastructure/`)
| Slice | Key Files (`Api` Endpoint / `Application` Service / `Domain` & `Infrastructure`) | Base Route |
|---|---|---|
| `Assets` | `Api/Features/Assets/AssetEndpoints.cs`, `Application/Features/Assets/AssetService.cs`, `Infrastructure/Storage/AssetTransferStrategies.cs` | `/api/assets` |
| `Batches` | `Api/Features/Batches/BatchEndpoints.cs`, `Application/Features/Batches/BatchService.cs`, `Domain/Services/BatchMatrixExpander.cs` | `/api/batches` |
| `Clips` | `Api/Features/Clips/ClipEndpoints.cs`, `Application/Features/Clips/ClipService.cs` | `/api/clips` (incl. `/paged` keyset cursor) |
| `Hub` | `Api/Features/Hub/StudioHub.cs`, `Application/Abstractions/Events/IStudioEventBus.cs` | `/hubs/studio` |
| `Jobs` | `Api/Features/Jobs/JobEndpoints.cs`, `Application/Features/Jobs/{JobService,UpscaleCancellationHelper}.cs` | `/api/jobs` (incl. `POST /retry-failed`) |
| `MaterialKits` | `Api/Features/MaterialKits/MaterialKitEndpoints.cs`, `Application/Features/MaterialKits/{MaterialKitService,MaterialKitCsvHelper}.cs`, `Domain/Catalogs/ArchetypePromptLibrary.cs` | `/api/material-kits` |
| `Organization` | `Api/Features/Organization/OrganizationEndpoints.cs`, `Application/Features/Organization/OrganizationService.cs` | `/api/projects`, `/api/collections`, `/api/tags` |
| `Presets` | `Api/Features/Presets/PresetEndpoints.cs`, `Application/Features/Presets/PresetService.cs`, `Domain/Catalogs/BuiltInFilmPresetCatalog.cs`, `Infrastructure/Persistence/BuiltInFilmPresetSeeder.cs` | `/api/presets` |
| `Queue` | `Api/Features/Queue/QueueEndpoints.cs`, `Application/Features/Queue/QueueService.cs`, `Domain/Services/JobStateMachine.cs`, `Infrastructure/Queue/{GpuWorker,IngestPipeline,QueueWakeupSignal}.cs` | `/api/queue` |
| `Reels` | `Api/Features/Reels/ReelEndpoints.cs`, `Application/Features/Reels/{ReelService,ReelAssemblerService,ReelCueSheetGenerator}.cs`, `Domain/Catalogs/ReelRecipeCatalog.cs` | `/api/reels` |
| `SceneBoards` | `Api/Features/SceneBoards/SceneBoardEndpoints.cs`, `Application/Features/SceneBoards/SceneBoardService.cs` | `/api/scene-boards` |
| `SequenceAssembly` | `Application/Features/SequenceAssembly/{SequenceAssemblerService,SequenceOutputProfile}.cs` | *(shared service)* |
| `FilmSequences` | `Api/Features/FilmSequences/FilmSequenceEndpoints.cs`, `Application/Features/FilmSequences/{FilmSequenceService,NleTimelineExporter}.cs` | `/api/film-sequences` |
| `Server` | `Api/Features/Server/ServerEndpoints.cs`, `Application/Features/Server/ServerService.cs`, `Infrastructure/Server/{HeartbeatService,ServerStatusMonitor}.cs` | `/api/server`, `/api/healthz`, `/api/readyz` |
| `Templates` | `Api/Features/Templates/TemplateEndpoints.cs`, `Application/Features/Templates/{TemplateService,TemplateBinder,TemplateValidator,TemplateDescriptorModels}.cs` | `/api/templates` (incl. `PATCH /{id}/active`) |
| `Taxonomies` | `Api/Features/Taxonomies/TaxonomyEndpoints.cs`, `Application/Features/Taxonomies/TaxonomyService.cs`, `Infrastructure/Taxonomies/TaxonomyRegistryService.cs`, `Infrastructure/Persistence/TaxonomyBaseFeeder.cs` | `/api/taxonomies` (incl. `seed-defaults`, `export`, `import`) |

## Database (`src/ComfyOrchestrator.Infrastructure/Persistence/StudioDbContext.cs` + SQLite WAL)
- **Pragmas (`src/ComfyOrchestrator.Infrastructure/Persistence/SqlitePragmaInterceptor.cs`):** `journal_mode=WAL`, `synchronous=NORMAL`, `busy_timeout=5000`, `foreign_keys=ON`.
- **Converters & Configurations:** `DateTimeOffset` / `DateTimeOffset?` stored as UTC ISO-8601 `"O"` strings; all enums stored as strings; per-aggregate `IEntityTypeConfiguration<T>` classes in `src/ComfyOrchestrator.Infrastructure/Persistence/Configurations/`.
- **EF Core CLI (`dotnet-ef`):** Always pass `--project src/ComfyOrchestrator.Infrastructure --startup-project src/ComfyOrchestrator.Api` (e.g., `dotnet tool run dotnet-ef migrations list --project src/ComfyOrchestrator.Infrastructure --startup-project src/ComfyOrchestrator.Api --no-build`).
- **Migrations (`src/ComfyOrchestrator.Infrastructure/Persistence/Migrations/`):**
  - `20261202075147_InitialCreate`
  - `20261203153538_AddReelFactory`
  - `20261203165946_AddReelFactoryScale`
  - `20261203190156_AddClipUpscaling`
  - `AddOutputClipMediaType` (`OutputClip.MediaType`, `MimeType`)
  - `AddPromptPresets` (`PromptPresets`, plus nullable `PresetKeysJson`, `CameraMetaJson`)
  - `AddSceneBoardsAndLookbooks` (`SceneBoards`, `LookbookSubjects`, plus nullable `SceneBoardId`, `LookbookSubjectId`, `ShotCode`)
  - `AddFilmSequences` (`FilmSequences`, `FilmSequenceShots`)
  - `AddOutputClipIngestedAtIdIndex` (`OutputClips (IngestedAt DESC, Id DESC)` composite index for keyset cursor pagination)
  - `AddDynamicTaxonomies` (`TaxonomyItems` table with `(GroupKey, Code)` unique index; idempotently seeded by `TaxonomyBaseFeeder`)
  - `AddReelRecipes` (`ReelRecipes` table with `Slug` unique index; idempotently seeded with 5 built-in recipes)

### Core Entities (`src/ComfyOrchestrator.Domain/Entities/`)
| Entity | Key Columns & Relationships |
|---|---|
| `Project` / `Collection` / `Tag` | Default project ID `01900000-0000-7000-8000-000000000001` (`StorageInitializer.DefaultProjectId`) |
| `Asset` | `Id`, `MediaType`, `StoragePath`, `Sha256` (UQ), `MaterialKitId?`, `SuggestedArchetype?`, `IsReusableMotionRef` (default `false`) |
| `AssetRemoteCopy` | `(AssetId, ServerKey)` PK; avoids collisions between Mock and live servers |
| `WorkflowTemplate` | `Id`, `(Key, Version)` UQ, `Kind` (`T2v\|I2v\|R2v\|Other`), `WorkflowJson`, `DescriptorJson`, `IsActive` |
| `Batch` | `Id`, `ProjectId`, `TemplateId`, `MatrixJson`, `JobCount` |
| `Job` | `Id`, `State`, `QueueOrder` (gap 1024), `ParamsJson`, `MaterialKitId?`, `ShotArchetype?`, `VisualCueSummary?`, `SourceClipIdForUpscale?` |
| `JobRun` | `Id`, `JobId`, `PromptId` (UQ), `(JobId, AttemptNo)` UQ, `ResolvedWorkflowJson`, `HistoryJson` |
| `OutputClip` | `Id`, `JobRunId` (UQ), `Status` (`Inbox\|Starred\|Approved\|Published\|Archived`), `StoragePath`, `PosterPath`, `MaterialKitId?`, `ShotArchetype?`, `VisualCueSummary?`, `UpscaledFilePath?`, `UpscaledWidth?`, `UpscaledHeight?`, `UpscaleStatus` (`None`), `UpscaleJobId?` |
| `MaterialKit` | `Id`, `NameEn`, `NameFa`, `Slug` (UQ), `Category`, `PreferredRecipeId?`, `SellingPointsJson`, `HookClaimFa?`, `DurabilityClaimFa?`, `UseCaseClaimFa?`, `LuxuryClaimFa?`, `ComparisonClaimFa?`, `CtaTextFa?`, `DefaultAspectRatio` (`"9:16"`) |
| `ReelDraft` | `Id`, `MaterialKitId` (Cascade), `Title`, `TargetDurationSec` (`15.0`), `FarsiWordsPerSec` (`2.6`), `Status`, `OutputMp4Path?`, `CueSheetJsonPath?`, `ElevenLabsPromptPath?`, `ActualDurationSec?` |
| `ReelSlot` | `Id`, `ReelDraftId` (Cascade), `OrderIndex`, `OutputClipId` (Restrict), `ShotArchetype`, `TrimStartSec`, `TrimEndSec`, `VisualCueOverride?`, `SellingPointIndex?` |
| `PromptPreset` | `Id`, `PackKey`, `Category` (`Framing\|CameraMove\|LightingStock\|Custom`), `Key`, `Label`, `PromptFragment`, `CameraMetaJson?`, `IsBuiltIn` |
| `SceneBoard` | `Id`, `ProjectId`, `Title`, `SceneNumber`, `Slug` (UQ), `Synopsis?`, `TimeOfDay?`, `DefaultOutputProfile` (`"16:9"`), `TargetFps` (`24.0`) |
| `LookbookSubject` | `Id`, `ProjectId`, `SceneBoardId?`, `Kind` (`Character\|Location\|Prop\|LightingRig`), `Name`, `PromptAnchorText`, `PrimaryReferenceAssetId?` |
| `FilmSequence` | `Id`, `ProjectId`, `SceneBoardId?`, `Title`, `OutputProfile`, `ScaleMode`, `TargetFps`, `BurnInSlate`, `PreferUpscaled`, `Status`, `OutputMp4Path?` |
| `FilmSequenceShot` | `Id`, `FilmSequenceId` (Cascade), `OrderIndex`, `OutputClipId` (Restrict), `ShotCode?`, `DirectorNote?`, `TrimStartSec`, `TrimEndSec`, `HoldDurationSec` |
| `TaxonomyItem` | `Id`, `Domain`, `GroupKey`, `Code` (`(GroupKey, Code)` UQ), `LegacyName?`, `LegacyIntId?`, `DisplayNameEn`, `DisplayNameFa?`, `ShortLabel?`, `BadgeColor?`, `SortOrder`, `IsSystem`, `IsActive`, `MetadataJson` |
| `ReelRecipeEntity` | `Id`, `Slug` (UQ), `Name`, `Description`, `StepsJson`, `SortOrder`, `IsSystem`, `IsActive` |

### Enums (`src/ComfyOrchestrator.Domain/Enums/DomainEnums.cs`)
- `ShotArchetype`: `HookMacro = 1`, `HeroLuxury = 2`, `PovDemo = 3`, `EdgeStrength = 4`, `SwatchGrid = 5`, `AmbientCloser = 6`, `DramaticReveal = 7`, `TortureTest = 8`, `MaterialCompare = 9`, `BeforeAfterSpace = 10`, `HandPickSwatch = 11`, `DetailInstall = 12`.
- `MaterialCategory`: `Glass = 1`, `StoneAndMarble = 2`, `WoodAndFluted = 3`, `WallPanel = 4`, `Flooring = 5`, `MetalAndHardware = 6`, `FabricAndAcoustic = 7`, `Other = 99`.
- `ReelDraftStatus`: `Draft`, `Assembling`, `Ready`, `Failed`, `Published`.
- `ClipUpscaleStatus`: `None = 0`, `Queued = 1`, `Running = 2`, `Ready = 3`, `Failed = 4`.

## SignalR Hub (`/hubs/studio`, `StudioHub.cs`)
- All events include monotonic `Seq` (`IStudioEventBus.NextSeq()`).
- Events: `ServerStatus`, `QueueState`, `JobChanged`, `JobProgress`, `QueueReordered`, `ClipReady`, `ClipUpscaled`, `Alert`, `ReelAssembled`, `ReelAssemblyFailed`, `FilmSequenceAssembled`, `FilmSequenceAssemblyFailed`.

## Configuration Keys (`src/ComfyOrchestrator.Application/Options/StudioOptions.cs` & `appsettings*.json`)
- `ComfyUi`: `Provider` (`Http`\|`InMemoryFake`), `BaseUrl` (`192.168.1.156:8188` in `appsettings.Development.json`; `127.0.0.1:8189` in `appsettings.json`), `HeartbeatSeconds`, `RequestTimeoutSeconds`, `AssetTransfer` (`Http`\|`SharedPath`), `Capabilities`, `Free:Policy` (`OnOomAndIdle`).
- `Queue`: `MaxOomRetries`, `MaxAttempts`, `JobTimeoutSeconds`, `AutoPauseAfterConsecutiveFailures`, `MaxBatchSize` (`500`), `PollIntervalMs`, `IdleWakeMs`.
- `Storage:MediaRoot`: `./.data` (dev) — stores `db/`, `backups/`, `assets/`, `clips/`, `upscaled/`, `reels/`, `tmp/`.
- `Media`: `FfmpegPath`, `FfprobePath` (`FfmpegMediaTool.ResolveTool` in `src/ComfyOrchestrator.Infrastructure/Media/FfmpegMediaTool.cs` walks up for configured relative paths and falls back to `Path.GetFileName` on `PATH`).
- `Security:ApiKey`: optional `X-Api-Key` header / `access_token` query (`ApiKeyMiddleware.cs`).
