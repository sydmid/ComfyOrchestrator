# ComfyOrchestrator — Developer Onboarding & Multi-Domain Extension Brief

> **Audience:** Senior software engineer & filmmaker joining `ComfyOrchestrator` for the first time.  
> **Strategic Goal:** Evolve `ComfyOrchestrator` into a **multi-domain creative studio**—keeping the existing **Interior-Design Instagram Reel Factory** 100% intact as a permanent first-class workspace while adding **Filmmaking Pre-Visualization & Visual Brainstorming** (mood boards, lighting studies, camera-move tests, character/location lookbooks, shot sequences, and NLE-ready animatics) as co-equal features on the same core engine.

---

## 1. Executive Pitch & "What Already Exists" (2-Minute Read)

### What `ComfyOrchestrator` Does Today
Raw ComfyUI is a brilliant node-graph execution engine, but a painful creative production environment: node graphs break when tweaked mid-session, browser tabs lose queue state, exploring 40 lighting/seed/prompt variations is manual, and reviewing takes or cutting sequences requires juggling folders of unnamed `.mp4` files.

**`ComfyOrchestrator`** solves this by decoupling **creative direction, batch exploration, asset management, take triage, and sequence assembly** (running locally on a lightweight Windows workstation via `.NET 10` + `Angular 21` + `SQLite WAL` + `FFmpeg`) from **GPU inference** (running on a remote LAN ComfyUI server or a built-in zero-GPU local emulator, `MockComfy`).

Today, its first domain vertical turns interior-design material catalogs (`MaterialKit`s) into 6-slot, 15-second `9:16` silent Instagram Reels paired with timecoded Persian (Farsi) ElevenLabs voiceover cue sheets.

### Why the Codebase Is Already ~80% Ready for Multi-Domain Filmmaking Pre-Viz
Underneath the Interior-Design Reel pages, the core platform was engineered as a **domain-agnostic ComfyUI studio engine**:

- **Persistent, Crash-Safe GPU Queue (`GpuWorker` + SQLite WAL):** Queue hundreds of exploratory shots locally, drag-reorder priority on the fly, pause/resume safely, and survive network drops or restarts with automatic ComfyUI `/history` & `/queue` reconciliation and `/free` VRAM recovery on OOM.
- **Zero-Hardcode Workflow Templating (`WorkflowTemplate` + `TemplateBinder`):** Works with **any** ComfyUI API-format graph—Flux/SDXL concept stills, Wan 2.1, LTX-Video, MiniMax H3, HunyuanVideo, ControlNet/R2V motion transfer, or SeedVR/Latent upscalers. No C# code knows a single ComfyUI node ID; JSON descriptors map clean UI parameters (`prompt`, `seed`, `aspect_ratio`, `duration`, reference media) onto frozen node graphs.
- **Batch Matrix Exploration (`/compose` + `BatchMatrixExpander`):** Cartesian or zipped sweeps across multiple prompts × random/fixed seeds × reference assets—ideal for testing 5 lighting setups × 4 seeds across 3 storyboard frames in one click.
- **Real-Time Telemetry (`/hubs/studio` SignalR Hub):** Streams live step-by-step ComfyUI WebSocket progress, queue state, and remote GPU VRAM telemetry directly to the Angular Signals UI.
- **Rapid "Dailies" Triage (`/gallery` Theatre Modal):** Hover-preview grid (`IntersectionObserver`-capped to 6 concurrent players) plus a full-screen keyboard-driven screening room (`j`/`k` navigate, `s` star, `a` approve, `x` archive, `z` undo, `r` re-roll seed, `f` extract still frame into an `Asset`) with full provenance inspection (exact seed, prompt, metrics, and frozen ComfyUI JSON).
- **Multi-Stage Reference Binding & Selective AI Upscaling:** `Asset` already models `Image`, `Video`, and `Audio` with `IsReusableMotionRef`, SHA-256 deduplication, per-server upload tracking (`AssetRemoteCopy`), frame extraction from generated clips, and non-destructive selective HD upscaling (`Job.SourceClipIdForUpscale` -> `OutputClip.UpscaledFilePath`).
- **Single-Pass FFmpeg Sequence Assembly (`IMediaTool` / `FfmpegMediaTool`):** Trims, normalizes, concatenates, and `ffprobe`-verifies multi-slot edits.

---

## 2. Platform Architecture: Shared Core vs. Domain Verticals

Use this separation map as your mental model. **Layer A** powers everything; **Layer B1** stays untouched and green; **Layer B2** is where filmmaking pre-viz and shared multi-format capabilities plug in cleanly.

| Layer | Subsystem | Key Files / Classes | Role & Multi-Domain Rule |
|---|---|---|---|
| **Layer A**<br>*(Shared Core Engine — 100% Reusable)* | **ComfyUI Client & Zero-GPU Emulator** | `src/ComfyOrchestrator.Comfy/IComfyUiClient.cs`<br>`HttpComfyUiClient.cs`<br>`src/ComfyOrchestrator.MockComfy/*` | HTTP + WebSocket transport to any ComfyUI server, plus deterministic local `MockComfy` (`:8189`) with fault injection (`[[mock:oom]]`, etc.). Reuse as-is. |
| **Layer A** | **Declarative Template Engine** | `Api/Features/Templates/TemplateEndpoints.cs`<br>`Application/Features/Templates/{TemplateService,TemplateBinder,TemplateValidator,TemplateDescriptorModels}.cs` | Imports frozen ComfyUI API JSON + `WorkflowTemplateDescriptor` (`schemaVersion: 1`), validates against live `/object_info`, runs dry-run diffs, computes `size`/`frames`, and prevents Linux 255-byte filename overflow. Reuse for all film T2I/T2V/I2V/R2V/Upscale graphs. |
| **Layer A** | **Depth-1 GPU Queue & Ingest Pipeline** | `Infrastructure/Queue/{GpuWorker,IngestPipeline,QueueWakeupSignal}.cs`<br>`Domain/Services/JobStateMachine.cs`<br>`Api/Features/Queue/QueueEndpoints.cs`, `Application/Features/Queue/QueueService.cs` | Claims 1 job at a time, syncs input assets, submits idempotently, streams `/view` to `.part` with SHA-256, probes via `ffprobe`, extracts `poster.jpg`, writes `provenance.json` + `workflow.frozen.json`, and handles in-place upscales (`IngestUpscaleJobRunAsync`). |
| **Layer A** | **Asset Library & Frame Extraction** | `Api/Features/Assets/AssetEndpoints.cs`<br>`Application/Features/Assets/AssetService.cs`, `Domain/Entities/AssetEntities.cs` (`AssetRemoteCopy`) | Manages `Image`/`Video`/`Audio` uploads (up to 512 MB), `IsReusableMotionRef` flags, clip frame extraction (`POST /api/assets/from-clip`), and per-server remote copy caching. |
| **Layer A** | **Batch Matrix, Jobs, Organization & Dailies Triage** | `Api/Features/{Batches,Jobs,Clips,Organization}/*`<br>`Application/Features/{Batches,Jobs,Clips,Organization}/*`<br>`web/src/app/pages/{compose,queue,gallery,library,templates}/*` | Projects, Collections, Tags, Cartesian/Zip Batch Matrix composer, drag-reorder Queue UI, Gallery/Theatre keyboard triage, and SignalR `StudioHub` (`/hubs/studio`). |
| **Layer B1**<br>*(Existing Vertical — Interior-Design Reels)* | **Material Kits & Bulk Catalog Workflow** | `Domain/Entities/MaterialKitEntities.cs` (`MaterialKit`), `Domain/Entities/TaxonomyEntities.cs` (`TaxonomyItem`: `shot-archetype`, `material-category`)<br>`Api/Features/MaterialKits/MaterialKitEndpoints.cs`, `Api/Features/Taxonomies/TaxonomyEndpoints.cs`<br>`Domain/Catalogs/ArchetypePromptLibrary.cs`<br>`Application/Features/MaterialKits/{MaterialKitService,MaterialKitCsvHelper}.cs`<br>`web/src/app/pages/material-kits/*` | Architectural material catalog, DB-backed extensible categories & shot archetypes, Persian marketing claims, UTF-8 CSV bulk import, smart showroom-photo I2V auto-binding, and overnight batch queueing. **Preserve intact.** |
| **Layer B1** | **15s Vertical Reel Factory & Farsi Cue Sheets** | `Domain/Entities/ReelEntities.cs` (`ReelDraft`, `ReelSlot`, `ReelRecipeEntity`)<br>`Api/Features/Reels/ReelEndpoints.cs`<br>`Domain/Catalogs/ReelRecipeCatalog.cs` (5 seeded `9:16` recipes, DB-extensible)<br>`Application/Features/Reels/{ReelService,ReelAssemblerService,ReelCueSheetGenerator}.cs` (`1080×1920` default)<br>`web/src/app/pages/reels/*` | 6-slot vertical storyboard editor, selective slot upscaling, silent `1080×1920` 30fps H.264 assembly, and timecoded Persian ElevenLabs narration prompt + RTL caption stubs. **Preserve all existing endpoints, defaults, and E2E flows.** |
| **Layer B2**<br>*(Additive Extension Surface — Film Pre-Viz)* | **Scene Boards, Lookbooks, Shot Language & Animatics** | *New sibling slices:*<br>`Features/FilmStudio/*` (or `SceneBoards`, `PromptPresets`, `Animatics`)<br>`web/src/app/pages/{scene-boards,animatics}/*`<br>*Shared backward-compatible upgrades:*<br>`IMediaTool` / `ReelAssemblerService` output profiles (`16:9`, `2.39:1`, `1.85:1`, burn-in slate) | Film scenes, mood boards, character/location lookbooks, data-driven camera/lens/lighting preset packs, cinema aspect ratios (`24fps`), director timecode/shot burn-in overlays, and EDL / OpenTimelineIO (`.otio`) export for DaVinci Resolve & Premiere Pro. |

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
│   │   ├── Entities/                               # Aggregate-grouped EF Core entities (AssetEntities.cs, MaterialKitEntities.cs, ReelEntities.cs, etc.)
│   │   ├── Enums/DomainEnums.cs                    # 12 engine/protocol C# enums (JobState, JobRunState, MediaType, TemplateKind, ClipStatus, etc.)
│   │   ├── Services/                               # JobStateMachine.cs, BatchMatrixExpander.cs
│   │   └── Catalogs/                               # ArchetypePromptLibrary.cs, BuiltInFilmPresetCatalog.cs, ReelRecipeCatalog.cs, TaxonomyBaseDefaults.cs
│   ├── ComfyOrchestrator.Application/              # Use-case services, DTOs, ports, and options
│   │   ├── Abstractions/                           # IStudioDbContext, IComfyGateway, IMediaTool, IStudioEventBus, IQueueWakeupSignal, IServerStatusMonitor, IAssetRemoteSyncService, IAssetTransferStrategy
│   │   ├── Common/                                 # Result.cs, StoredFileResponse.cs, MediaTypeDetector.cs, StudioDefaults.cs
│   │   ├── Options/StudioOptions.cs                # Typed IOptions (Storage, Media, Queue, Security)
│   │   └── Features/                               # Application services & DTOs (Assets, Batches, Clips, FilmSequences, Jobs, MaterialKits, Organization, Presets, Queue, Reels, SceneBoards, SequenceAssembly, Server, Templates)
│   ├── ComfyOrchestrator.Infrastructure/           # EF Core SQLite, FFmpeg, Comfy gateway, workers, storage
│   │   ├── Comfy/ComfyGatewayAdapter.cs            # Adapts ComfyOrchestrator.Comfy.IComfyUiClient to IComfyGateway
│   │   ├── Media/FfmpegMediaTool.cs                # IMediaTool implementation (ffprobe, posters, frames, filter_complex)
│   │   ├── Persistence/
│   │   │   ├── StudioDbContext.cs                  # EF Core 10 DbContext (string enums, ISO-8601 UTC timestamps)
│   │   │   ├── Configurations/                     # Per-aggregate IEntityTypeConfiguration<T> classes
│   │   │   ├── SqlitePragmaInterceptor.cs          # journal_mode=WAL, synchronous=NORMAL, busy_timeout=5000, foreign_keys=ON
│   │   │   ├── BuiltInFilmPresetSeeder.cs          # Seeds BuiltInFilmPresetCatalog on startup
│   │   │   ├── TaxonomyBaseFeeder.cs               # Idempotent first-start feeder for TaxonomyItems (28) & ReelRecipes (5)
│   │   │   └── Migrations/                         # Additive EF Core migrations (InitialCreate -> AddReelRecipes)
│   │   ├── Queue/                                  # GpuWorker.cs, IngestPipeline.cs, QueueWakeupSignal.cs
│   │   ├── Server/                                 # HeartbeatService.cs, ServerStatusMonitor.cs
│   │   └── Storage/                                # StorageInitializer.cs, AssetTransferStrategies.cs
│   ├── ComfyOrchestrator.Api/                      # Thin ASP.NET Core .NET 10 Minimal API host (:5080)
│   │   ├── Program.cs                              # DI wiring, Serilog, auto-migrations, endpoint registration
│   │   ├── appsettings.json                        # Default config (MockComfy 127.0.0.1:8189, ./.data)
│   │   ├── appsettings.Development.json            # Dev override (LAN ComfyUI 192.168.1.156:8188)
│   │   ├── Common/ResultHttpExtensions.cs          # Maps Application Result<T> to Minimal API IResult
│   │   ├── Features/                               # Thin endpoint adapters (*Endpoints.cs) + SignalR StudioHub.cs
│   │   └── Infrastructure/Security/ApiKeyMiddleware.cs # Optional X-Api-Key / access_token guard
│   ├── ComfyOrchestrator.Comfy/                    # ComfyUI client library (IComfyUiClient, HttpComfyUiClient, InMemoryFakeComfyUiClient)
│   └── ComfyOrchestrator.MockComfy/                # Standalone (:8189) & in-proc ComfyUI HTTP/WS emulator
├── tests/
│   ├── ComfyOrchestrator.UnitTests/                # 27 unit tests (JobStateMachine, PersistenceSchema, TemplateBinder, TaxonomyBaseFeeder)
│   ├── ComfyOrchestrator.IntegrationTests/         # 31 full-pipeline integration tests against in-proc MockComfy
│   └── fixtures/                                   # Synthetic sample.mp4 + mock_t2v / mock_i2v workflow & descriptor JSONs
└── web/                                            # Angular 21 SPA (Standalone Components + Signals + OnPush, :4200)
    ├── src/app/
    │   ├── app.routes.ts                           # Lazy-loaded standalone page routes
    │   ├── core/                                   # models.ts, studio-api.service.ts, studio-realtime.service.ts, taxonomy-store.service.ts
    │   └── pages/                                  # compose/, queue/, gallery/, library/, templates/, taxonomies/, material-kits/, reels/, scene-boards/, sequences/
    └── e2e/                                        # 13 Playwright Chromium specs (24 E2E tests)
```

### End-to-End Runtime Data Flow

```text
[Angular 21 UI (:4200)] ──HTTP /api/*──► [Minimal API Slices (:5080)] ──EF Core──► [SQLite WAL (.data/db/studio.db)]
         ▲                                                                                   │
   SignalR /hubs/studio                                                              QueueWakeupSignal
   (JobProgress, ClipReady,                                                                  ▼
    ClipUpscaled, ReelAssembled)                                                [GpuWorker (BackgroundService)]
         │                                                                       │ 1. Claim 1 Pending Job (depth 1)
         │                                                                       │ 2. Sync JobAssets (EnsureRemoteCopyAsync)
         │                                                                       │ 3. TemplateBinder.Bind() -> JobRun
         │                                                                       ▼
[Gallery / Sequence Assembler] ◄──FFmpeg/FFprobe── [IngestPipeline] ◄──HTTP /view & WS── [Remote ComfyUI (:8188) or MockComfy (:8189)]
  (.data/reels/*, cue sheets)       (poster.jpg,    (.data/clips/yyyy/MM/{clipId}/)
                                   provenance.json)
```

1. **Compose / Enqueue:** A user (or domain slice like `/api/material-kits/{id}/enqueue-kit`, `/api/batches`, or `/api/jobs`) creates `Pending` rows in `Jobs` (`QueueOrder` spaced by `1024` for $O(1)$ drag-reordering) and signals `QueueWakeupSignal`.
2. **Claim & Prepare (`GpuWorker.cs`):** Claims **at most one** active job (`PreparingAssets | Submitted | Running`), keeping ComfyUI's internal queue depth at `1` so local priority edits take effect right up until execution starts. Uploads any missing `JobAsset` files to ComfyUI via `AssetService.EnsureRemoteCopyAsync` (keyed by `(AssetId, ServerKey)` so switching between `MockComfy` and live GPU servers never collides).
3. **Bind & Submit:** `TemplateBinder.Bind` injects parameters, media filenames, and computed dimensions/frame counts into a deep clone of `WorkflowTemplate.WorkflowJson`, saves `JobRun.ResolvedWorkflowJson`, and calls `POST /prompt` with `extra_data.orchestrator = { jobId, jobRunId }`.
4. **Track & Reconcile:** Persistent `/ws?clientId=` listener throttles and forwards `JobProgress` over SignalR while a fallback `/history/{prompt_id}` poller guarantees completion even if the WebSocket drops.
5. **Ingest (`IngestPipeline.cs`):** Streams `GET /view` to `.data/tmp/*.part` while computing SHA-256, probes media streams via `ffprobe`, extracts `poster.jpg`, writes `probe.json`, `workflow.frozen.json`, and `provenance.json` sidecars into `.data/clips/{yyyy}/{MM}/{clipId}/`, commits `OutputClip` (or updates `OutputClip.UpscaledFilePath` if `Job.SourceClipIdForUpscale` is set), and broadcasts `ClipReady` / `ClipUpscaled`.
6. **Review & Assemble:** Clips appear live in `/gallery` (`Inbox` -> `Starred` -> `Approved`) and feed into sequence editors (`/reels` today, and film animatic sequences next) via `FfmpegMediaTool.AssembleFilterComplexAsync`.

### The 5 Non-Negotiable Architectural Invariants

Every PR—whether core or filmmaking—must respect these guardrails:

1. **Depth-1 Queue & Never Blindly Retry `POST /prompt`:** `HttpComfyUiClient` intentionally disables automatic HTTP retries on `POST /prompt`. On an ambiguous network failure, `GpuWorker.TryFindSubmittedPromptAsync` **must** reconcile against `GET /history/{id}` and `GET /queue` (matching `extra_data.orchestrator.jobRunId`) before re-queuing.
2. **Zero Hardcoded ComfyUI Node IDs in C# or TypeScript:** Application code never assumes node `"3"` is a `KSampler` or node `"5"` is `VHS_VideoCombine`. All node addressing lives inside data-driven `WorkflowTemplateDescriptor` bindings (`ref: "{nodeId}.{inputKey}"` or `jsonPath`) and `outputs[]` selectors.
3. **Additive-Only EF Core Migrations:** Always generate migrations via the repo-local tool (`dotnet tool run dotnet-ef migrations add <Name> --project src/ComfyOrchestrator.Infrastructure --startup-project src/ComfyOrchestrator.Api --output-dir Persistence/Migrations`). Keep the 12 engine/protocol C# enums stable; creative taxonomies (`shot-archetype`, `material-category`, `preset-category`, `lookbook-kind`) and `ReelRecipes` are DB-backed (`TaxonomyItems`, `ReelRecipes`) and idempotently seeded by `TaxonomyBaseFeeder`; any new columns on shared tables (`Assets`, `Jobs`, `OutputClips`) **must be nullable or carry safe defaults**.
4. **Preserve Existing Reel Silent-Video & Farsi Contracts:** `ReelAssemblerService` outputs audio-stripped (`-an`) H.264 `yuv420p` MP4s verified by `ffprobe` (`HasAudio == false`), defaulting to `1080×1920` @ 30fps for Instagram Reels, while `ReelCueSheetGenerator` serializes unescaped UTF-8 Persian via `JavaScriptEncoder.UnsafeRelaxedJsonEscaping`. Also note two implementation rules across the repo:
   - Minimal API request DTOs accept enum/taxonomy inputs as `string?`: engine enums parse via `Enum.TryParse` while dynamic taxonomies resolve via `ITaxonomyRegistry.ResolveCode` so invalid strings return clean `400 BadRequest` payloads instead of framework binding failures.
   - Any `ffmpeg`/`ffprobe` subprocess (`FfmpegMediaTool.cs`) **must** consume `StandardOutput.ReadToEndAsync()` and `StandardError.ReadToEndAsync()` concurrently *before* `WaitForExitAsync()` to prevent OS pipe-buffer deadlocks.
5. **Deterministic Zero-GPU Automated Tests & Clean Repo Gate:** Automated tests **never** touch a real ComfyUI GPU server (`192.168.1.156:8188`). They run against `MockComfy` using tiny synthetic `lavfi` MP4 fixtures, use system Chrome (`channel: 'chrome'`) in Playwright, clean up `.e2e-tmp` / `test-results`, and must leave `scripts/check-clean.ps1` green.

### Why Vertical Slices Make Coexistence Safe
Look at `src/ComfyOrchestrator.Api/Program.cs` (lines 108–117) and `web/src/app/app.routes.ts`: every domain capability is registered as an independent endpoint group (`app.MapMaterialKitEndpoints()`, `app.MapReelEndpoints()`) and lazy-loaded Angular route. Adding `Features/SceneBoards/` or `Features/Animatics/` plus `/scene-boards` and `/animatics` routes requires **zero edits** to `MaterialKitEndpoints` or existing `/reels` workflows.

---

## 4. Zero-GPU Local Quickstart (For a New Developer)

You can run, test, and build filmmaking features on any Windows laptop **without an NVIDIA GPU or ComfyUI installation**.

### Prerequisites
- **Windows 10/11** with PowerShell 5.1+
- **.NET 10 SDK** (`10.0.103` or newer feature band, configured in `global.json`)
- **Node.js 22+** and **npm 10.9+** (`web/package.json`)
- **FFmpeg & FFprobe** either on your system `PATH` (`ffmpeg`, `ffprobe`) or placed at `tools/ffmpeg/ffmpeg.exe` and `tools/ffmpeg/ffprobe.exe` (`MediaTool.ResolveTool` checks `tools/ffmpeg/` first and automatically falls back to `PATH`)
- **Google Chrome** installed (used by Playwright `channel: 'chrome'` for native H.264 `<video>` playback without downloading extra browser binaries)
- *(Optional)* [`just`](https://github.com/casey/just) command runner — every `just` recipe below also has a direct PowerShell / CLI equivalent.

### 1. Run the Full Studio Locally Against `MockComfy` (No GPU Required)

From the repository root in PowerShell:

```powershell
# Option A: PowerShell session launcher (opens MockComfy, API, and Angular in Windows Terminal tabs)
.\start-dev-session.ps1 -WithMock

# Option B: Equivalent via 'just'
just start-dev-mock
```

This builds the solution once, installs `web/node_modules` if missing, and launches three local processes:

| Service | Local URL | Purpose |
|---|---|---|
| `MockComfy` | `http://127.0.0.1:8189` | Full ComfyUI HTTP + WebSocket emulator serving synthetic MP4 clips and progress ticks |
| `ComfyOrchestrator.Api` | `http://127.0.0.1:5080` | `.NET 10` API, `GpuWorker`, SignalR hub (`/hubs/studio`), OpenAPI (`/openapi/v1.json`), SQLite DB in `./.data/db/studio.db` |
| `Angular 21 Studio UI` | `http://localhost:4200` | Live web UI (`proxy.conf.json` proxies `/api` and `/hubs` to `:5080`) |

> **Try it immediately:** Open `http://localhost:4200/templates`, import `tests/fixtures/workflows/mock_t2v.api.json` with `tests/fixtures/workflows/mock_t2v.descriptor.json`, then go to `/compose`, queue a 4-seed batch, watch live progress in `/queue`, and triage takes with keyboard shortcuts in `/gallery`!

To stop all background dev tabs/processes cleanly:

```powershell
.\stop-dev-session.ps1
# (or: just stop-dev)
```

### 2. Run the Full Verification Suite

Run these commands before opening any PR:

```powershell
# 1. Backend Unit (27) + Integration (31) tests (uses in-proc MockComfy)
dotnet test ComfyOrchestrator.slnx --nologo

# 2. Frontend TypeScript strict check & production bundle build
npm --prefix web run lint
npm --prefix web run build

# 3. End-to-End Playwright suite (spawns isolated stack on :8191 / :5081 / :4201) + temp cleanup
npm --prefix web run e2e
npm --prefix web run e2e:clean

# 4. Repository hygiene gate (verifies no stray .tmp/.cjs/.mjs/.db files or leftover test dirs)
powershell -ExecutionPolicy Bypass -File scripts/check-clean.ps1
```

### 3. Point to a Real ComfyUI GPU Server & Import Any Custom Workflow

When you are ready to connect to a local or LAN ComfyUI machine (e.g., running Flux, Wan 2.1, LTX-Video, MiniMax H3, HunyuanVideo, ControlNet, or SeedVR):

1. **Start ComfyUI** on your GPU host with `--listen 0.0.0.0` (if remote on LAN) or default `127.0.0.1:8188` (if local).
2. **Point `ComfyUi:BaseUrl` to your server:**
   - Via environment variable (recommended so you don't dirty tracked `appsettings*.json` files):
     ```powershell
     $env:ComfyUi__BaseUrl = "http://192.168.1.50:8188"
     dotnet watch run --project src/ComfyOrchestrator.Api
     ```
   - Notice `appsettings.Development.json` defaults `ComfyUi:BaseUrl` to `http://192.168.1.156:8188` (the owner's RTX 3080 Ti LAN server), whereas `appsettings.json` defaults to `http://127.0.0.1:8189` (`MockComfy`). Override via `$env:ComfyUi__BaseUrl` or `appsettings.Development.local.json` / user-secrets for your own GPU box.
3. **Export & Import Any ComfyUI Graph via `/templates`:**
   - In ComfyUI Settings, enable **Dev Mode** and click **Save (API Format)** (must be the flat node-ID JSON dictionary, *not* the UI `nodes`/`links` graph).
   - Pair it with a `WorkflowTemplateDescriptor` JSON (`GET /api/templates/schema` or see `tests/fixtures/workflows/mock_i2v.descriptor.json` for a complete example with `prompt`, `start_image`, `end_image`, `seed`, `aspect_ratio`, and computed `size`/`frames`).
   - In `http://localhost:4200/templates`:
     1. **Validate** syntax and target node inputs (`POST /api/templates/validate`).
     2. **Check Server Compatibility** to verify every `class_type` exists in your ComfyUI server's `/object_info` (`POST /api/templates/{id}/check-server`).
     3. **Dry-Run** sample parameters to inspect exact JSON writes (`POST /api/templates/{id}/dry-run`).
     4. **Import & Activate** — `/compose` immediately renders typed form controls from your descriptor!

---

## 5. Concrete Multi-Domain Extension Blueprint: Adding Film Visual Brainstorming

Every recommendation below is **strictly additive**: existing `MaterialKit`s, `ShotArchetype` (`1..12`), `/api/material-kits/*`, and `/api/reels/*` continue working with zero breaking changes.

### 5.1 Sibling Domain Workspaces & Project Containers (`SceneBoard`, Lookbooks & Mood Boards)

- **What exists today:** `Project`, `Collection`, and `Tag` (`src/ComfyOrchestrator.Domain/Entities/OrganizationEntities.cs`) already provide generic studio organization, while `MaterialKit` (`src/ComfyOrchestrator.Domain/Entities/MaterialKitEntities.cs`) is a domain-specific container tailored to architectural materials (`Category`, `HookClaimFa`, `SellingPointsJson`). `Asset`, `Job`, and `OutputClip` attach to `MaterialKit` via **nullable** `MaterialKitId?`.
- **How to extend cleanly without breaking `MaterialKit`:**
  1. Create a sibling vertical slice (`src/ComfyOrchestrator.Api/Features/SceneBoards/` + `src/ComfyOrchestrator.Application/Features/SceneBoards/`, `/api/scene-boards`) and Angular workspace `web/src/app/pages/scene-boards/` (`/scene-boards`).
  2. Add sibling entities in `src/ComfyOrchestrator.Domain/Entities/SceneBoardEntities.cs` (and `IEntityTypeConfiguration<T>` in `src/ComfyOrchestrator.Infrastructure/Persistence/Configurations/SceneBoardConfigurations.cs`) via an additive migration:
     - `SceneBoard` (`Id`, `ProjectId`, `Title`, `SceneNumber`, `Slug`, `Synopsis`, `LocationNotes`, `TimeOfDay`, `MoodPaletteNotes`, `DefaultAspectRatio = "2.39:1"`, `TargetFps = 24.0`, `CreatedAt`, `UpdatedAt`).
     - `LookbookSubject` (`Id`, `ProjectId`, `Kind` = `Character | Location | Prop | LightingRig`, `Name`, `PromptAnchorText`, `PrimaryReferenceAssetId?`) so reference stills/turnarounds in `Assets` can be auto-bound into I2V / IPAdapter / ControlNet media slots—mirroring how `MaterialKitEndpoints` auto-binds showroom photos!
  3. Add nullable `SceneBoardId?` (and `ShotCode?`, e.g., `"SC04_010A"`) onto `Asset`, `Job`, and `OutputClip`, propagated in `IngestPipeline.cs` (lines 176–178) right alongside `MaterialKitId?`. Existing Reel queries filter on `MaterialKitId`, while Film queries filter on `SceneBoardId`—zero interference.

### 5.2 Extensible Shot Language, Lighting & Camera Presets

- **What exists today:** `ShotArchetype`, `MaterialCategory`, `PresetCategory`, and `LookbookKind` are DB-backed in `TaxonomyItems` (seeded with the 28 built-in defaults by `TaxonomyBaseFeeder` and managed via `/taxonomies` or `/api/taxonomies/*`), while `ArchetypePromptLibrary` renders `9:16` material showcase prompts from `ShotArchetypeMeta` + `MaterialCategoryMeta`.
- **How to extend cleanly:**
  - **Do not** mutate or renumber `ShotArchetype` `1..12`. Keep `ArchetypePromptLibrary` dedicated to Layer B1 (`MaterialKit` Reels).
  - Introduce a data-driven **`Features/Presets/` (`/api/presets`)** slice backed by a `PromptPreset` table (seeded with built-in film language packs + user-editable via UI/JSON import):
    - **Framing / Shot Type Presets:** *Establishing Wide*, *Anamorphic Close-Up*, *Over-the-Shoulder*, *Dutch Angle*, *Insert / Prop Macro*, *VFX Clean Plate*.
    - **Camera Movement Modifiers:** *Locked-Off Tripod*, *Slow Dolly Push-In*, *Steadicam Lateral Track*, *Handheld Cinema Verite*, *Crane / Jib Rise*, *Rack Focus*.
    - **Lighting & Stock Modifiers:** *Chiaroscuro Low-Key*, *Golden Hour Backlit Haze*, *Practical Tungsten + Cyan Window Fill*, *Sodium-Vapor Night Exterior*, *35mm Kodak Vision3 500T Halation*.
  - Store the chosen preset slug or composed camera/lighting metadata on `Job` and `OutputClip` via nullable `PresetKey?` / `CameraMetaJson?` columns, and expose a **Cinematography Preset Bar** directly inside `/compose` and `/scene-boards` so a director can sweep `3 Lighting Presets × 2 Camera Moves × 4 Seeds` through `BatchMatrixExpander` (`src/ComfyOrchestrator.Domain/Services/BatchMatrixExpander.cs`).

### 5.3 Multi-Format Sequence & Animatic Assembly (`ReelAssemblerService.cs`)

- **What exists today:** `ReelAssemblerService.AssembleSilentReelAsync` (`src/ComfyOrchestrator.Application/Features/Reels/ReelAssemblerService.cs`) builds an FFmpeg `filter_complex` with hardcoded `scale=1080:1920:force_original_aspect_ratio=increase,crop=1080:1920,fps=30,setsar=1` and asserts `probe.Width == 1080 && probe.Height == 1920`.
- **How to generalize cleanly while keeping `9:16` default for Reels:**
  1. Introduce an `AssemblyOutputProfile` value object (with `AssemblyOutputProfile.InstagramVerticalReel` = `1080×1920`, `30fps`, `ScaleMode.FillCrop`, `BurnInSlate = false` as the default parameter so existing `AssembleSilentReelAsync(reel, slots, preferUpscaled)` callers behave identically):
     - `Vertical_9x16` (`1080×1920`, `30fps`) — *Default for `ReelDraft`*
     - `CinemaFlat_16x9` (`1920×1080`, `24fps`) — *HD Storyboard / Pre-Viz*
     - `Anamorphic_239` (`1920×804`, `24fps`) — *2.39:1 CinemaScope*
     - `AcademyFlat_185` (`1920×1038`, `24fps`) — *1.85:1 Theatrical Flat*
     - Support both **Fill/Crop** (`force_original_aspect_ratio=increase,crop=W:H`) and **Fit/Letterbox** (`force_original_aspect_ratio=decrease,pad=W:H:(ow-iw)/2:(oh-ih)/2:black`) so mixed-aspect concept tests never lose framing edges in an animatic.
  2. **Optional Director Review Burn-In Overlay:** When `BurnInSlate = true`, append an FFmpeg `drawtext` filter per slot (`Slot # / ShotCode`, `TemplateKey + Seed`, and running timecode `%{pts\:hms}`) so exported MP4 dailies can be reviewed with producers/DPs with unambiguous frame/take references.
  3. **NLE Handoff Exports (CMX 3600 EDL / OpenTimelineIO `.otio` / Shot-List JSON):** Add a sibling `AnimaticExportService` (used by `/api/animatics/{id}/export` or optional `/api/reels/{id}/export-otio`) that emits an `.otio` JSON file and CMX 3600 `.edl` referencing each slot's local `StoragePath` (or `UpscaledFilePath`), `TrimStartSec`, `TrimEndSec`, `Seed`, and `Prompt` metadata—opening directly as an editable timeline in **DaVinci Resolve** or **Premiere Pro**, while leaving `ReelCueSheetGenerator.cs` completely untouched for Farsi Reels.

### 5.4 Multi-Stage Creative & Film Pipelines (Concept T2I → Shot I2V → Motion R2V → HD Upscale)

The hardest infrastructure for multi-stage film pipelines is **already built** in Layer A:

1. **Stage 1 — Concept Art / Lighting Stills (T2I) & Extracted Keyframes:**
   - `TemplateDescriptorModels.cs` (`DescriptorOutput.MediaType`) already allows `"Image"`, `"Video"`, or `"Audio"`, and `IngestPipeline.SelectOutputFile` already scans `["videos", "images", "gifs", "audio"]`.
   - Furthermore, any video take in `/gallery` can already export an exact PNG keyframe into the `Assets` library via `POST /api/clips/{id}/extract-frame` (`ClipEndpoints.cs` line 387, shortcut `f` in Theatre).
   - *Small high-value upgrade for native T2I concept art:* `IngestPipeline` already ingests single-image outputs (`ffprobe` reads PNG/JPEG dimensions with `DurationMs = 0`), **but** `ClipEndpoints.cs` (`GET /api/clips/{id}/video`, line 263) currently hardcodes MIME `"video/mp4"`, and `GalleryPage` (`gallery.page.ts` line 255) renders `<video>` cards in a fixed `9:16` CSS container. Adding `MediaType` / dynamic MIME detection on `ClipEndpoints` + an `<img>` fallback and dynamic aspect-ratio card mode in `GalleryPage` unlocks first-class T2I mood boards and widescreen thumbnails in ~40 lines of code.
2. **Stage 2 — Animate Approved Frame (I2V / First-Last Frame):**
   - Import any Wan / LTX / MiniMax I2V template with `start_image` (and optional `end_image` for keyframe-to-keyframe bridging, already modeled in `tests/fixtures/workflows/mock_i2v.descriptor.json` lines 20–37!). Bind your approved Stage 1 still `Asset` and sweep camera-move prompts.
3. **Stage 3 — Motion / Blocking Reference Transfer (R2V / ControlNet / Depth / Pose):**
   - Upload a rough phone blocking video or Blender viewport playblast via `POST /api/assets` with `isReusableMotionRef=true` (supports up to 512 MB in `AssetEndpoints.cs` line 34). Bind it to a `TemplateKind.R2v` workflow's video `media` input to drive camera trajectory or actor blocking while testing different lighting/set prompts.
4. **Stage 4 — Selective AI HD Upscaling (`SourceClipIdForUpscale`):**
   - Never waste GPU hours upscaling 50 rejected takes. Follow the exact pattern in `ReelEndpoints.cs` (`POST /api/reels/{id}/upscale-clips`, lines 291–434) and `IngestPipeline.IngestUpscaleJobRunAsync` (lines 223–308): queue upscale jobs only for shortlisted animatic cuts; `IngestPipeline` attaches `UpscaledFilePath` directly onto the existing `OutputClip` without cluttering the gallery, and sequence assembly automatically swaps in the HD file when `preferUpscaled = true`.

### 5.5 Recommended First 3 "Starter Tickets" for a Filmmaking Developer

Build these three small, strictly additive PRs first to learn the entire stack (`MediaTool`, Minimal APIs, EF Core migrations, Angular Signals, and xUnit/Playwright tests) with **zero risk** to existing features:

| Ticket | Scope & Exact Files to Touch | Why It's a Great First PR |
|---|---|---|
| **PR #1: Configurable Aspect-Ratio & Framerate Profiles in Sequence Assembly** | • `Features/Reels/ReelAssemblerService.cs`: Add `AssemblyOutputProfile` (`Width`, `Height`, `Fps`, `FitMode`) defaulting to `1080×1920 @ 30fps FillCrop`.<br>• `Features/Reels/ReelEndpoints.cs`: Accept optional `outputProfile` on `AssembleReelRequest` (`"9:16"` default, `"16:9"`, `"2.39:1"`, `"1.85:1"`).<br>• `tests/ComfyOrchestrator.IntegrationTests/ReelAssemblyIntegrationTests.cs`: Add test verifying `16:9` (`1920×1080 @ 24fps`) & `2.39:1` (`1920×804 @ 24fps`) output dimensions via `ffprobe`. | Pure C# + FFmpeg `filter_complex` change (no DB migration required if passed at assembly time, or 1 nullable column `OutputProfile?` on `ReelDraft`). All 16 existing integration tests continue testing the `9:16` default automatically. |
| **PR #2: Optional Director Burn-In Slate & OpenTimelineIO (`.otio`) Export** | • `Features/Reels/ReelAssemblerService.cs`: Add optional `BurnInSlate` boolean adding FFmpeg `drawtext` (Slot #, Shot/Cue label, Seed, timecode).<br>• `Features/Reels/OtioTimelineExporter.cs` *(new)* + `GET /api/reels/{id}/export.otio`: Emit valid OpenTimelineIO JSON pointing to local clip paths and trim ranges.<br>• `web/src/app/pages/reels/reels.page.ts`: Add "Burn-in Slate" checkbox & "Export .OTIO (Resolve/Premiere)" button. | Teaches end-to-end backend -> Angular Signals wiring and gives immediate NLE round-tripping into DaVinci Resolve / Premiere Pro. |
| **PR #3: Cinematography Preset Packs & Widescreen / Still-Image Gallery Cards** | • `Api/Features/Presets/PresetEndpoints.cs` + `Application/Features/Presets/PresetService.cs` *(new)* + `StudioDbContext.cs` + additive EF migration `AddPromptPresets`: Seed camera, lens, and lighting modifier presets; map `app.MapPresetEndpoints()` in `Program.cs`.<br>• `web/src/app/pages/compose/compose.page.ts`: Add optional "Camera & Lighting Preset" quick-insert chips.<br>• `Api/Features/Clips/ClipEndpoints.cs` & `web/src/app/pages/gallery/gallery.page.ts`: Serve image clips with proper `image/png`/`image/jpeg` MIME and add a `9:16` / `Auto Aspect` / `16:9` toggle on the Gallery grid. | Walks through an additive EF Core migration (`dotnet tool run dotnet-ef --project src/ComfyOrchestrator.Infrastructure --startup-project src/ComfyOrchestrator.Api`), Minimal API slice registration, and makes `/compose` + `/gallery` feel native for widescreen film pre-viz and T2I mood boards. |
