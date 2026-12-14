# Backend Architecture & Data Model

## Solution Layout (`ComfyOrchestrator.slnx`)
- `src/ComfyOrchestrator.Api/` — ASP.NET Core `.NET 10` host (`Program.cs`), Vertical Slices under `Features/`, infra under `Infrastructure/`.
- `src/ComfyOrchestrator.Comfy/` — `IComfyUiClient`, `HttpComfyUiClient`, `InMemoryFakeComfyUiClient`, `ComfyUiOptions`, `ComfyModels.cs`.
- `src/ComfyOrchestrator.MockComfy/` — Standalone + in-proc ComfyUI emulator (`:8189` default).
- `tests/ComfyOrchestrator.UnitTests/` — 18 unit tests (state machine, schema, template binder, NLE timeline, audit regressions).
- `tests/ComfyOrchestrator.IntegrationTests/` — 28 integration tests (contract, pipeline, gallery, Material Kits, I2V auto-binding, Reel assembly, selective upscaling, scale/CSV, v1.2 template toggle/cursor pagination/batch retry).

## Vertical Slices (`src/ComfyOrchestrator.Api/Features/`)
| Slice | Key Files | Base Route |
|---|---|---|
| `Assets` | `AssetEndpoints.cs`, `AssetService.cs` | `/api/assets` |
| `Batches` | `BatchEndpoints.cs`, `BatchMatrixExpander.cs` | `/api/batches` |
| `Clips` | `ClipEndpoints.cs` | `/api/clips` (incl. `/paged` keyset cursor) |
| `Hub` | `StudioHub.cs` | `/hubs/studio` |
| `Jobs` | `JobEndpoints.cs` | `/api/jobs` (incl. `POST /retry-failed`) |
| `MaterialKits` | `MaterialKitEndpoints.cs`, `ArchetypePromptLibrary.cs`, `MaterialKitCsvHelper.cs` | `/api/material-kits` |
| `Organization` | `OrganizationEndpoints.cs` | `/api/projects`, `/api/collections`, `/api/tags` |
| `Presets` | `PresetEndpoints.cs`, `BuiltInFilmPresets.cs` | `/api/presets` |
| `Queue` | `QueueEndpoints.cs`, `GpuWorker.cs`, `IngestPipeline.cs`, `JobStateMachine.cs`, `QueueWakeupSignal.cs` | `/api/queue` |
| `Reels` | `ReelEndpoints.cs`, `ReelAssemblerService.cs`, `ReelCueSheetGenerator.cs`, `ReelRecipeCatalog.cs` | `/api/reels` |
| `SceneBoards` | `SceneBoardEndpoints.cs` | `/api/scene-boards` |
| `SequenceAssembly` | `SequenceAssemblerService.cs` | *(shared service)* |
| `FilmSequences` | `FilmSequenceEndpoints.cs`, `NleTimelineExporter.cs` | `/api/film-sequences` |
| `Server` | `ServerEndpoints.cs`, `HeartbeatService.cs` | `/api/server`, `/api/healthz`, `/api/readyz` |
| `Templates` | `TemplateEndpoints.cs`, `TemplateBinder.cs`, `TemplateValidator.cs`, `TemplateDescriptorModels.cs` | `/api/templates` (incl. `PATCH /{id}/active`) |

## Database (`StudioDbContext.cs` + SQLite WAL)
- **Pragmas (`SqlitePragmaInterceptor.cs`):** `journal_mode=WAL`, `synchronous=NORMAL`, `busy_timeout=5000`, `foreign_keys=ON`.
- **Converters:** `DateTimeOffset` / `DateTimeOffset?` stored as UTC ISO-8601 `"O"` strings; all enums stored as strings.
- **Migrations (`Infrastructure/Persistence/Migrations/`):**
  - `20261202075147_InitialCreate`
  - `20261203153538_AddReelFactory`
  - `20261203165946_AddReelFactoryScale`
  - `20261203190156_AddClipUpscaling`
  - `AddOutputClipMediaType` (`OutputClip.MediaType`, `MimeType`)
  - `AddPromptPresets` (`PromptPresets`, plus nullable `PresetKeysJson`, `CameraMetaJson`)
  - `AddSceneBoardsAndLookbooks` (`SceneBoards`, `LookbookSubjects`, plus nullable `SceneBoardId`, `LookbookSubjectId`, `ShotCode`)
  - `AddFilmSequences` (`FilmSequences`, `FilmSequenceShots`)
  - `AddOutputClipIngestedAtIdIndex` (`OutputClips (IngestedAt DESC, Id DESC)` composite index for keyset cursor pagination)

### Core Entities (`Infrastructure/Persistence/Entities.cs`)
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

### Enums (`Entities.cs`)
- `ShotArchetype`: `HookMacro = 1`, `HeroLuxury = 2`, `PovDemo = 3`, `EdgeStrength = 4`, `SwatchGrid = 5`, `AmbientCloser = 6`, `DramaticReveal = 7`, `TortureTest = 8`, `MaterialCompare = 9`, `BeforeAfterSpace = 10`, `HandPickSwatch = 11`, `DetailInstall = 12`.
- `MaterialCategory`: `Glass = 1`, `StoneAndMarble = 2`, `WoodAndFluted = 3`, `WallPanel = 4`, `Flooring = 5`, `MetalAndHardware = 6`, `FabricAndAcoustic = 7`, `Other = 99`.
- `ReelDraftStatus`: `Draft`, `Assembling`, `Ready`, `Failed`, `Published`.
- `ClipUpscaleStatus`: `None = 0`, `Queued = 1`, `Running = 2`, `Ready = 3`, `Failed = 4`.

## SignalR Hub (`/hubs/studio`, `StudioHub.cs`)
- All events include monotonic `Seq` (`IStudioEventBus.NextSeq()`).
- Events: `ServerStatus`, `QueueState`, `JobChanged`, `JobProgress`, `QueueReordered`, `ClipReady`, `ClipUpscaled`, `Alert`, `ReelAssembled`, `ReelAssemblyFailed`, `FilmSequenceAssembled`, `FilmSequenceAssemblyFailed`.

## Configuration Keys (`StudioOptions.cs` & `appsettings*.json`)
- `ComfyUi`: `Provider` (`Http`\|`InMemoryFake`), `BaseUrl` (`192.168.1.156:8188` in `appsettings.Development.json`; `127.0.0.1:8189` in `appsettings.json`), `HeartbeatSeconds`, `RequestTimeoutSeconds`, `AssetTransfer` (`Http`\|`SharedPath`), `Capabilities`, `Free:Policy` (`OnOomAndIdle`).
- `Queue`: `MaxOomRetries`, `MaxAttempts`, `JobTimeoutSeconds`, `AutoPauseAfterConsecutiveFailures`, `MaxBatchSize` (`500`), `PollIntervalMs`, `IdleWakeMs`.
- `Storage:MediaRoot`: `./.data` (dev) — stores `db/`, `backups/`, `assets/`, `clips/`, `upscaled/`, `reels/`, `tmp/`.
- `Media`: `FfmpegPath`, `FfprobePath` (`MediaTool.ResolveTool` walks up for configured relative paths and falls back to `Path.GetFileName` on `PATH`).
- `Security:ApiKey`: optional `X-Api-Key` header / `access_token` query (`ApiKeyMiddleware.cs`).
