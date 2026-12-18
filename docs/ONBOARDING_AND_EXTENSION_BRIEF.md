# ComfyOrchestrator — Developer Onboarding & Multi-Domain Architecture Brief

> **Audience:** Senior software engineer & filmmaker joining `ComfyOrchestrator`.  
> **Architecture Snapshot:** `ComfyOrchestrator` is a **multi-domain creative studio** hosting two co-equal production workspaces on one shared `.NET 10` + `Angular 21` + `SQLite WAL` + `FFmpeg` orchestration engine:
> 1. **Layer B1 — Interior-Design Instagram Reel Factory** (`/material-kits`, `/reels`, bilingual EN/FA catalog, 12 archetypes, 5 recipes, silent `1080×1920` MP4s + ElevenLabs Farsi cue sheets).
> 2. **Layer B2 — Film Pre-Visualization & NLE Rough-Cut Studio** (`/scene-boards`, `/sequences`, Multi-Lookbooks, Shot-First Beat Sheets, external media take import, sticky bulk triage + Frame.io-style 2-up A/B compare, Resolve-style double-buffered Rough-Cut Program Monitor + CDK Magnetic Timeline + Clip Inspector, FFmpeg multi-aspect animatics, and `.otio` / CMX 3600 `.edl` / Shot-List JSON handoff).

---

## 1. Executive Pitch & Platform Capabilities (2-Minute Read)

Raw ComfyUI is a powerful node-graph execution runtime, but a fragile daily production environment: node graphs break when edited mid-session, browser tabs lose queue state, exploring 40 lighting/seed/prompt variations is manual, and reviewing takes or cutting sequences requires juggling folders of unnamed `.mp4` files.

**`ComfyOrchestrator`** decouples **creative direction, server discovery, batch exploration, asset continuity, dailies triage, and rough-cut sequence assembly** (running locally on a lightweight workstation) from **GPU inference** (running on a remote LAN ComfyUI server or the built-in zero-GPU local emulator, `MockComfy`):

- **Persistent, Self-Healing GPU Queue (`GpuWorker` + SQLite WAL + Global Recovery Banner):** Depth-1 ComfyUI execution, $O(1)$ drag-reordering, automatic `/history` & `/queue` reconciliation, `/free` VRAM recovery on OOM, step-based `etaSec` SignalR telemetry, tolerant `JobState` persistence, and structured auto-pause diagnostics (`QueuePauseDetailsDto`) with 1-click **Retry & Resume** (`POST /api/queue/retry-and-resume`).
- **Declarative Workflow Templating, `/object_info` Discovery & Live Smoke Tests (`/templates`):** Works with any ComfyUI API-format graph (Flux, SDXL, Wan 2.1/2.2, LTX-Video, MiniMax H3, HunyuanVideo, SeedVR) with zero hardcoded node IDs. Includes `GET /api/templates/server-catalog`, deep `CheckServerAsync` (`COMFY_DYNAMICCOMBO_V3` input shape + installed model filename checks), and non-mutating 1-click **4-step Smoke Tests** (`POST /api/templates/{id}/smoke-test`).
- **DB-Backed Dynamic Taxonomies (`/taxonomies`):** `shot-archetype`, `material-category`, `preset-category`, and `lookbook-kind` (plus `ReelRecipes`) live in SQLite and are idempotently seeded on startup by `TaxonomyBaseFeeder` without overwriting user edits.
- **Shot-First Film Pre-Viz & Fast Dailies Triage (`/scene-boards` & `/gallery`):** Aspect-aware framing (`9:16`, `16:9`, `2.39:1`, `1.85:1`, `1:1`) with action/title safe guides, Multi-Lookbook prompt anchors & reference auto-binding, `+10` auto-numbered Beat Sheets, direct external take import (`POST /api/scene-boards/{id}/import-take`), live SignalR rendering placeholder cards in ascending story lanes, `Shift+Click` bulk triage (`PATCH /api/clips/batch`), and a keyboard-driven Screening Room with shuttle speeds, frame-stepping, and 2-up synchronized **A/B Take Comparison**.
- **Resolve-Style NLE Rough-Cut & Export (`/sequences`):** Top Program Monitor with instant browser Rough-Cut playback across mixed Stills (`HoldDurationSec`) and trimmed Video clips (`TrimStartSec`..`TrimEndSec`) before FFmpeg rendering, horizontal CDK drag-and-drop Magnetic Timeline with edge trim handles, Storyboard Grid toggle, right-hand Clip Inspector with sibling take switching (`TrimOut` auto-clamping), silent (`-an`) multi-aspect MP4 assembly with optional burn-in slate, and `.otio` (absolute/relative) + CMX 3600 `.edl` + Shot-List JSON exports.

---

## 2. Platform Architecture: Shared Core vs. Domain Verticals

| Layer | Subsystem | Key Files / Classes | Role & Multi-Domain Contract |
|---|---|---|---|
| **Layer A**<br>*(Shared Core Engine)* | **ComfyUI Client & Zero-GPU Emulator** | `src/ComfyOrchestrator.Comfy/{IComfyUiClient,HttpComfyUiClient}.cs`<br>`src/ComfyOrchestrator.MockComfy/Program.cs` | HTTP + WebSocket transport to ComfyUI, plus deterministic local `MockComfy` (`:8189` / `:8191`) with PascalCase `/object_info` (incl. `COMFY_DYNAMICCOMBO_V3`) and fault markers (`[[mock:oom]]`, `[[mock:node_error]]`). |
| **Layer A** | **Declarative Template Engine, Discovery & Smoke Tests** | `Api/Features/Templates/TemplateEndpoints.cs`<br>`Application/Features/Templates/{TemplateService,TemplateBinder,TemplateValidator,TemplateDescriptorModels}.cs`<br>`web/src/app/pages/templates/*` | Imports frozen ComfyUI API JSON + `WorkflowTemplateDescriptor`, introspects `/object_info` (`server-catalog`), validates `COMFY_DYNAMICCOMBO_V3` & model filenames (`check-server`), and queues front-of-pending `smoke-test` jobs (`Archived` + `smoke-test` tag). Filters reserved `__external-import` template from all lists. |
| **Layer A** | **Depth-1 GPU Queue, Auto-Pause Recovery & Ingest** | `Infrastructure/Queue/{GpuWorker,IngestPipeline,QueueWakeupSignal}.cs`<br>`Api/Features/Queue/QueueEndpoints.cs`, `Application/Features/Queue/QueueService.cs`<br>`web/src/app/shared/queue-health-banner.component.ts` | Claims 1 job at a time, syncs `JobAsset`s, reconciles `/history` & `/queue`, computes step-based `etaSec`, persists `queue.pausedMetaJson`, resets `_consecutiveFailures` on resume, probes media via `ffprobe`, extracts `poster.jpg`, and handles in-place upscales (`IngestUpscaleJobRunAsync`). |
| **Layer A** | **Assets, Batch Matrix, Clips, Taxonomies & Screening Room** | `Api/Features/{Assets,Batches,Jobs,Clips,Organization,Taxonomies}/*`<br>`Application/Features/{Assets,Batches,Jobs,Clips,Organization,Taxonomies}/*`<br>`web/src/app/shared/{aspect-frame.utils,clip-picker-modal.component,clip-theatre.component,clip-ab-compare.component,preset-picker.component}.ts` | SHA-256 deduplicated Assets (`512 MB`), Cartesian/Zip Batch Matrix, keyset-paged Clips + `PATCH /api/clips/batch`, Dynamic Taxonomies (`ITaxonomyRegistry`), aspect-aware `[data-aspect]` media containers, and domain-aware Theatre + 2-up A/B Compare. |
| **Layer B1**<br>*(Reel Factory — Isolated)* | **Material Kits, 15s Silent Reels & Farsi Cue Sheets** | `Domain/Entities/{MaterialKitEntities,ReelEntities}.cs`<br>`Api/Features/{MaterialKits,Reels}/*`<br>`Application/Features/MaterialKits/{MaterialKitService,MaterialKitCsvHelper}.cs`<br>`Application/Features/Reels/{ReelService,ReelAssemblerService,ReelCueSheetGenerator}.cs`<br>`web/src/app/pages/{material-kits,reels}/*` | Bilingual EN/FA material catalog, UTF-8 CSV bulk import, 12 shot archetypes, 5 rotating recipes, smart showroom-photo I2V auto-binding, overnight batching, silent `1080×1920` 30fps H.264 assembly, and unescaped UTF-8 Persian ElevenLabs cue sheets. **Keep 100% isolated.** |
| **Layer B2**<br>*(Film Pre-Viz & Rough-Cut Studio)* | **Presets, Scene Boards, Beat Sheets & NLE Sequences** | `Domain/Entities/{PresetEntities,SceneBoardEntities,FilmSequenceEntities}.cs`<br>`Api/Features/{Presets,SceneBoards,FilmSequences}/*`<br>`Application/Features/Presets/PresetService.cs`<br>`Application/Features/SceneBoards/SceneBoardService.cs`<br>`Application/Features/SequenceAssembly/{SequenceAssemblerService,SequenceOutputProfile}.cs`<br>`Application/Features/FilmSequences/{FilmSequenceService,NleTimelineExporter}.cs`<br>`web/src/app/pages/{scene-boards,sequences}/*` | 17 seeded + custom cinematography presets, Scene Boards with Multi-Lookbooks (`LookbookSubjectIdsJson`), Shot-First Beat Sheet (`+10` auto-numbering), external media take import (`__external-import`), sticky bulk triage, smart Cut-Sequence drawer, client-side mixed Still+Video Rough-Cut Program Monitor, CDK Magnetic Timeline, Clip Inspector, FFmpeg multi-aspect (`16:9`, `2.39:1`, `1.85:1`, `9:16`) silent animatics with optional burn-in slate, and `.otio` / `.edl` / Shot-List JSON exports. |

---

## 3. Codebase Map & Technical Architecture

### Repository Directory Tree (Verified Paths)

```text
ComfyOrchestrator/
├── ComfyOrchestrator.slnx                          # .NET 10 XML solution
├── global.json                                     # Pins .NET SDK 10.0.103 (rollForward: latestFeature)
├── justfile                                        # Task runner shortcuts (dev, mock, build, test, e2e)
├── start-dev-session.ps1 / stop-dev-session.ps1    # Windows Terminal / mprocs / PowerShell multi-service launcher
├── scripts/check-clean.ps1                         # Repo hygiene gate (stray scratch files, DBs, E2E temp dirs)
├── src/
│   ├── ComfyOrchestrator.Domain/                   # Pure .NET 10 BCL domain layer (0 external dependencies)
│   │   ├── Entities/                               # Asset, Clip, FilmSequence, JobQueue, MaterialKit, Organization, Preset, Reel, SceneBoard, Taxonomy, Template
│   │   ├── Enums/DomainEnums.cs                    # 12 engine/protocol C# enums (JobState, JobRunState, MediaType, TemplateKind, ClipStatus, etc.)
│   │   ├── Services/                               # JobStateMachine.cs, BatchMatrixExpander.cs
│   │   └── Catalogs/                               # ArchetypePromptLibrary.cs, BuiltInFilmPresetCatalog.cs, ReelRecipeCatalog.cs, TaxonomyBaseDefaults.cs
│   ├── ComfyOrchestrator.Application/              # Use-case services, DTOs, ports, and options
│   │   ├── Abstractions/                           # IStudioDbContext, IComfyGateway, IMediaTool, IStudioEventBus, IQueueWakeupSignal, IServerStatusMonitor, ...
│   │   ├── Common/                                 # Result.cs, StoredFileResponse.cs, MediaTypeDetector.cs, StudioDefaults.cs
│   │   ├── Options/StudioOptions.cs                # Typed IOptions (Storage, Media, Queue, Security)
│   │   └── Features/                               # Assets, Batches, Clips, FilmSequences, Jobs, MaterialKits, Organization, Presets, Queue, Reels, SceneBoards, SequenceAssembly, Server, Taxonomies, Templates
│   ├── ComfyOrchestrator.Infrastructure/           # EF Core SQLite, FFmpeg, Comfy gateway, workers, storage
│   │   ├── Comfy/ComfyGatewayAdapter.cs            # Adapts ComfyOrchestrator.Comfy.IComfyUiClient to IComfyGateway
│   │   ├── Media/FfmpegMediaTool.cs                # IMediaTool implementation (ffprobe, posters, frames, filter_complex)
│   │   ├── Persistence/
│   │   │   ├── StudioDbContext.cs                  # EF Core 10 DbContext (string enums, ISO-8601 UTC timestamps)
│   │   │   ├── Configurations/                     # Per-aggregate IEntityTypeConfiguration<T> (incl. tolerant JobConfiguration.ParseJobState)
│   │   │   ├── SqlitePragmaInterceptor.cs          # journal_mode=WAL, synchronous=NORMAL, busy_timeout=5000, foreign_keys=ON
│   │   │   ├── BuiltInFilmPresetSeeder.cs          # Idempotently seeds 17 built-in PromptPresets on startup
│   │   │   ├── TaxonomyBaseFeeder.cs               # Idempotent feeder for TaxonomyItems (28) & ReelRecipes (5)
│   │   │   └── Migrations/                         # 12 additive EF migrations (InitialCreate -> AddMultiLookbookBindings)
│   │   ├── Queue/                                  # GpuWorker.cs, IngestPipeline.cs, QueueWakeupSignal.cs
│   │   ├── Server/                                 # HeartbeatService.cs, ServerStatusMonitor.cs
│   │   ├── Storage/                                # StorageInitializer.cs, AssetTransferStrategies.cs
│   │   └── Taxonomies/TaxonomyRegistryService.cs   # Cached case-insensitive ITaxonomyRegistry
│   ├── ComfyOrchestrator.Api/                      # Thin ASP.NET Core .NET 10 Minimal API host (:5080)
│   │   ├── Program.cs                              # DI wiring, Serilog, auto-migrations, OpenAPI, endpoint registration
│   │   ├── Features/                               # Thin endpoint adapters (*Endpoints.cs) + SignalR StudioHub.cs
│   │   └── Infrastructure/Security/ApiKeyMiddleware.cs
│   ├── ComfyOrchestrator.Comfy/                    # ComfyUI HTTP/WS client library
│   └── ComfyOrchestrator.MockComfy/                # Standalone (:8189) & E2E (:8191) ComfyUI HTTP/WS emulator
├── tests/
│   ├── ComfyOrchestrator.UnitTests/                # 34 unit tests across 8 test classes
│   ├── ComfyOrchestrator.IntegrationTests/         # 35 integration tests across 15 test classes (incl. ContractBaselineTests)
│   └── fixtures/                                   # Synthetic media + mock_t2v / mock_i2v / mock_t2i_image JSON fixtures
└── web/                                            # Angular 21 SPA (Standalone Components + Signals + CDK + OnPush, :4200)
    ├── src/app/
    │   ├── app.ts / app.routes.ts                  # Global shell (mounts QueueHealthBannerComponent) + lazy-loaded routes
    │   ├── core/                                   # models.ts, studio-api.service.ts, studio-realtime.service.ts, taxonomy-store.service.ts, ...
    │   ├── shared/                                 # aspect-frame.utils.ts, queue-health-banner, preset-picker, clip-picker-modal, clip-theatre, clip-ab-compare
    │   └── pages/                                  # compose/, queue/, gallery/, library/, templates/, taxonomies/, material-kits/, reels/, scene-boards/, sequences/
    └── e2e/                                        # 18 active Playwright Chromium spec files (29 E2E tests; live-smoke.spec.ts manual-only)
```

### End-to-End Runtime Data Flow

```text
[Angular 21 UI (:4200)] ──HTTP /api/*──► [Minimal API Slices (:5080)] ──EF Core──► [SQLite WAL (.data/db/studio.db)]
         ▲                                                                                   │
   SignalR /hubs/studio                                                              QueueWakeupSignal
   (JobProgress+ETA, QueueState,                                                             ▼
    ClipReady, ClipUpscaled,                                                    [GpuWorker (BackgroundService)]
    ReelAssembled, FilmSequenceAssembled)                                         │ 1. Claim 1 Pending Job (depth 1)
         │                                                                        │ 2. Sync JobAssets (EnsureRemoteCopyAsync)
         │                                                                        │ 3. TemplateBinder.Bind() -> JobRun
         │                                                                        ▼
[Reels & Film Sequence Assemblers] ◄──FFmpeg/FFprobe── [IngestPipeline] ◄──HTTP /view & WS── [Remote ComfyUI (:8188) or MockComfy (:8189)]
  (.data/reels/*, .data/sequences/*,                   (.data/clips/yyyy/MM/{clipId}/)
   cue sheets, .otio / .edl)
```

### The 6 Non-Negotiable Architectural Invariants

Every PR must uphold these guardrails:

1. **Depth-1 Queue, Idempotent Submit & Failure Counter Reset:** `HttpComfyUiClient` disables automatic HTTP retries on `POST /prompt`. On ambiguous network errors, `GpuWorker` reconciles against `/history` and `/queue` before re-submitting. Resuming the queue (`POST /api/queue/resume` or `POST /api/queue/retry-and-resume`) **must** reset `_consecutiveFailures` via `IQueueWakeupSignal.RequestFailureCounterReset()`.
2. **Zero Hardcoded ComfyUI Node IDs & Non-Mutating Smoke Tests:** All node addressing lives in `WorkflowTemplateDescriptor` bindings (`ref` or `jsonPath`). `POST /api/templates/{id}/smoke-test` clamps steps/frames on an ephemeral bound job without mutating saved template JSON and ingests as `Archived` (`smoke-test` tag).
3. **Additive-Only EF Core Migrations & Hidden `__external-import` Provenance:**
   - Generate migrations via `dotnet tool run dotnet-ef migrations add <Name> --project src/ComfyOrchestrator.Infrastructure --startup-project src/ComfyOrchestrator.Api --output-dir Persistence/Migrations`.
   - New columns on shared tables (`Assets`, `Jobs`, `OutputClips`) must be nullable or carry safe defaults (verified against legacy DBs in `TaxonomyBaseFeederTests.Legacy_Sqlite_Database_Upgrades_With_Zero_Row_Loss`).
   - External takes (`POST /api/scene-boards/{id}/import-take`) bind to inactive system template `key: "__external-import"`, which must remain filtered out of `/api/templates` and UI workflow selectors.
4. **OpenAPI Route Baseline Lockstep (`ContractBaselineTests.cs`):** Whenever adding, renaming, or removing an API endpoint, update the `StringComparer.Ordinal`-sorted `expectedRoutes` list in `tests/ComfyOrchestrator.IntegrationTests/ContractBaselineTests.cs`.
5. **Silent Video (`-an`), Farsi UTF-8 & FFmpeg Pipe Safety:** Both `ReelAssemblerService` and `SequenceAssemblerService` strip audio (`-an`) and assert `HasAudio == false` via `ffprobe`. `ReelCueSheetGenerator` uses `JavaScriptEncoder.UnsafeRelaxedJsonEscaping`. Every `ffmpeg`/`ffprobe` subprocess must read `StandardOutput` and `StandardError` concurrently *before* `WaitForExitAsync()`.
6. **Deterministic Zero-GPU Automated Tests & Clean Repo Gate:** Automated tests never touch `192.168.1.156:8188`. Always run `npm --prefix web run e2e:clean` after Playwright and verify `scripts/check-clean.ps1` passes.

---

## 4. Zero-GPU Local Quickstart (For a New Developer)

You can run, test, and extend the entire studio on any Windows 10/11 machine **without an NVIDIA GPU or local ComfyUI installation**.

### Prerequisites
- **Windows 10/11** with PowerShell 5.1+
- **.NET 10 SDK** (`10.0.103+`, pinned in `global.json`)
- **Node.js 22+** and **npm 10.9+** (`web/package.json`)
- **FFmpeg & FFprobe** on `PATH` (or placed at `tools/ffmpeg/ffmpeg.exe` and `tools/ffmpeg/ffprobe.exe`)
- **Google Chrome** installed (used by Playwright `channel: 'chrome'` for H.264 playback)

### 1. Start the Full Local Stack Against `MockComfy`

```powershell
# PowerShell launcher (starts MockComfy :8189, API :5080, and Angular :4200)
.\start-dev-session.ps1 -WithMock
# (or: just start-dev-mock)

# Stop all dev tabs/processes cleanly when finished (important before running dotnet test!)
.\stop-dev-session.ps1
# (or: just stop-dev)
```

### 2. Run the Full Verification Gate

Run all four gates before opening any PR:

```powershell
# 1. Backend Unit (34/34) + Integration (35/35) tests (69 total)
dotnet test ComfyOrchestrator.slnx --nologo

# 2. Frontend TypeScript check, production bundle build & Vitest unit tests (20/20 across 7 specs)
npm --prefix web run lint
npm --prefix web run build
npm --prefix web run test -- --watch=false

# 3. Full Playwright E2E suite (29/29 across 18 active spec files on :8191 / :5081 / :4201) + cleanup
npm --prefix web run e2e
npm --prefix web run e2e:clean

# 4. Repository hygiene check
powershell -ExecutionPolicy Bypass -File scripts/check-clean.ps1
```

### 3. Connect to a Real ComfyUI GPU Server

1. Start ComfyUI on your GPU machine (`--listen 0.0.0.0` if on LAN).
2. Point `ComfyUi:BaseUrl` via environment variable so tracked `appsettings*.json` files stay clean:
   ```powershell
   $env:ComfyUi__BaseUrl = "http://192.168.1.50:8188"
   dotnet watch run --project src/ComfyOrchestrator.Api
   ```
3. Open `http://localhost:4200/templates`:
   - Click **Discover Connected Server** (`GET /api/templates/server-catalog`) to inspect installed UNETs, CLIPs, VAEs, LoRAs, and detected model families.
   - Import your ComfyUI **Save (API Format)** workflow JSON + `WorkflowTemplateDescriptor` JSON.
   - Click **Check Server** (`POST /api/templates/{id}/check-server`) to validate node classes, `COMFY_DYNAMICCOMBO_V3` shapes, and model filenames.
   - Click **▶ Smoke Test (4-step)** (`POST /api/templates/{id}/smoke-test`) to verify end-to-end GPU rendering before running full batches.

---

## 5. Guide for Extending Film Studio & Adding Future Slices

When extending **Film Studio** (`/scene-boards`, `/sequences`) or adding a new domain slice:

1. **Keep Components Modular & Signal-Driven:** Follow the focused component decomposition in `web/src/app/pages/scene-boards/` (`scene-lookbook-strip`, `scene-beat-composer`, `scene-import-take-modal`, `scene-take-board`, `scene-bulk-toolbar`, `scene-cut-sequence-drawer`) and `web/src/app/pages/sequences/` (`sequence-program-monitor`, `sequence-magnetic-timeline`, `sequence-clip-inspector`). Avoid monolithic page files.
2. **Use the Shared `[data-aspect]` Framing System:** Wrap media grids, modals, and monitors with `[attr.data-aspect]="normalizeAspectProfile(...)"` (`web/src/app/shared/aspect-frame.utils.ts` + `web/src/styles.scss`) so `9:16` vertical shorts, `16:9` HD, and `2.39:1` scope projects render cleanly without cropped framing.
3. **Guard Shared Modals & Hotkeys:**
   - `ClipPickerModalComponent` and `ClipTheatreComponent` serve both **Reel Factory** and **Film Studio**—any new inputs must be optional and no-op when unset.
   - Window keyboard listeners (`@HostListener('window:keydown')`) must ignore events when focus is inside `INPUT`, `TEXTAREA`, or `SELECT` (except `Ctrl/Cmd+S`).
4. **Preserve E2E `data-testid` Contracts:** Existing Playwright suites (`film-studio.spec.ts`, `audit-film-scope.spec.ts`, `audit-reel-scope.spec.ts`, `ux-milestone1..3.spec.ts`, plus the E1–E5 specs) assert specific `data-testid` attributes and prefix queries (such as `[data-testid^="seq-shot-"]`). Check `web/e2e/` before renaming test IDs or adding colliding prefixes.
