# CHECKPOINT — Execution Tracker

> Resume protocol for any future agent turn: (1) read this file, (2) read the doc(s) referenced by the first unchecked gate, (3) run `git status`/`git log -5` once D5 is done, (4) continue at the first `- [ ]`, (5) update this file **before ending the turn**.
> Last updated: 2026-12-02 12:09 (+03:30) · Current phase: **STOPPED AT M5 GATE (M0–M4 COMPLETE)**

## Status board

- [x] **P1** Local read-only discovery complete → `docs/plan/01_LOCAL_DISCOVERY_AND_UNKNOWNS.md`
- [x] **P2** Stack selected → `docs/plan/02_ARCHITECTURE_AND_STACK.md`
- [x] **P3** Contracts written → `docs/plan/03_DATA_AND_API_CONTRACT.md`
- [x] **P4** Phased plan with gates → `docs/plan/04_PHASED_IMPLEMENTATION_PLAN.md`
- [x] **P5** Remote read-only checklist → `docs/plan/05_REMOTE_SERVER_CHECKLIST.md`
- [x] **PLAN APPROVAL GATE** — user approved plan + confirmed D1–D7 (with `Storage:MediaRoot`, `Security:ApiKey`, portable `tools/ffmpeg/`)

### Milestones (do not start until the approval gate is checked)
- [x] **M0** Pre-flight: git init, `.gitignore`, portable ffmpeg/ffprobe (`tools/ffmpeg/`), NuGet (`LiaraMirror`), local `dotnet-ef` 10.0.15
- [x] **M1** Skeleton + DB + `IComfyUiClient` + MockComfy
  - [x] G1.1 build clean (`0 warnings, 0 errors`) + no pending model changes (`InitialCreate`)
  - [x] G1.2 schema round-trip / pragmas (`wal`) / GUIDv7 & DateTimeOffset ordering tests (2/2 UnitTests)
  - [x] G1.3 client contract tests vs Mock (incl. OOM, ws_drop, Range `/view`, node_error) (4/4)
  - [x] G1.4 server status + SignalR + offline/recover integration (1/1)
  - [x] G1.5 `scripts/check-clean.ps1` PASSED
- [x] **M2** Queue worker + binder + ingest
  - [x] G2.1 binder golden tests · [x] G2.2 state machine · [x] G2.3 e2e single job
  - [x] G2.4 batch/order/pause · [x] G2.5 fault matrix · [x] G2.6 crash recovery
  - [x] G2.7 soak (30 jobs w/ ws_drop faults) · [x] G2.8 idempotency/cancel/retry (10/10 IntegrationTests, 8/8 UnitTests, check-clean PASSED)
- [x] **M3** Web UI composer + live queue
  - [x] G3.1 lint/build (`328 kB`) · [x] G3.2 Playwright E1–E10 (`3 passed (52.5s)`) · [x] G3.3 a11y smoke (`0 critical`) · [x] G3.4 `check-clean.ps1` PASSED
- [x] **M4** Gallery + triage + re-seed/frame-extract
  - [x] G4.1 integration (11/11 IntegrationTests, 8/8 UnitTests) · [x] G4.2 Playwright E11–E16 (`4 passed (57.4s)`) · [x] G4.4 `check-clean.ps1` PASSED
- [ ] **M5** Live cutover (server online required)
  - [ ] Checklist `05` results pasted · [ ] workflows in `workflows/_incoming/`
  - [ ] L0 read-only contract · [ ] L1 templates · [ ] L2 t2v smoke · [ ] L3 i2v smoke
  - [ ] L4 queue continuity · [ ] L5 resilience drills · [ ] L6 VRAM hygiene · [ ] L7 Phase-2 probe · [ ] L8 cleanup
  - [ ] User sign-off → tag `v1.0.0`

## Verified file paths (exist on disk)

| Path | State |
|---|---|
| `docs/plan/01_LOCAL_DISCOVERY_AND_UNKNOWNS.md` | written |
| `docs/plan/02_ARCHITECTURE_AND_STACK.md` | written |
| `docs/plan/03_DATA_AND_API_CONTRACT.md` | written |
| `docs/plan/04_PHASED_IMPLEMENTATION_PLAN.md` | written |
| `docs/plan/05_REMOTE_SERVER_CHECKLIST.md` | written |
| `docs/plan/CHECKPOINT.md` | this file |
| everything else (`src/`, `tests/`, `web/`, solution, `.git`) | **does NOT exist yet** (by design) |

## Verified local facts (2026-12-02)
.NET SDK 10.0.103 (also 6.0.201, 8.0.417) · Node 22.17.1 · npm 10.9.2 · Git 2.52 · Chrome+Edge installed · **no ffmpeg/ffprobe** · no Docker/Podman · no local Postgres/SQL Server engine (only `sqlcmd`) · `dotnet-ef` global is 8.0.4 (outdated) · Windows PowerShell 5.1 only · C: 27.8 GB free · workspace empty, not a git repo · ports 1433/5432/5000/5001/4200/5173/8188 free.

## Open decisions (recommended default in **bold**)

| ID | Decision | Status |
|---|---|---|
| D1 | Frontend: **Angular** / Blazor | ⏳ awaiting |
| D2 | DB: **SQLite WAL** / PostgreSQL / SQL Server | ⏳ awaiting |
| D3 | Media storage root: dev **`./.data`**; prod path? | ⏳ awaiting |
| D4 | First deployment: **Remote-LAN (dev PC)** / Co-Located | ⏳ awaiting |
| D5 | `git init` in workspace | ⏳ awaiting (**yes**) |
| D6 | Install ffmpeg: **winget Gyan.FFmpeg** / portable in `tools/` | ⏳ awaiting |
| D7 | `Auth:ApiKey` for LAN access (**off in dev, on in co-located**) | ⏳ awaiting |

## Deferred remote unknowns (R01–R19)
All **open** — see register in `01 §3`. Resolved only via `05_REMOTE_SERVER_CHECKLIST.md` results (live server, later today).

## Session log
- 2026-12-02 11:00–11:10 — Read-only local discovery + 6 planning docs written. No application code, no packages, no system changes, remote server never contacted.

## Reel Factory Extension

### Phase 0: Pre-Flight Codebase Audit
- **Entities & DbContext:** `src/ComfyOrchestrator.Api/Infrastructure/Persistence/Entities.cs` (`Project`, `Collection`, `CollectionClip`, `Asset`, `AssetRemoteCopy`, `WorkflowTemplate`, `Batch`, `Job`, `JobAsset`, `JobRun`, `OutputClip`, `Tag`, `ClipTag`, `AssetTag`, `Setting`, `ConnectionEvent`) and `StudioDbContext.cs` (SQLite WAL + `DateTimeOffset` UTC ISO-8601 converters + string enum conversions; migration `20261202075147_InitialCreate`).
- **FFmpeg & Storage:** `IMediaTool` / `FfmpegMediaTool` (`Infrastructure/Media/MediaTool.cs`) configured via `Media:FfmpegPath` / `Media:FfprobePath` (with PATH fallback added in `ResolveTool`); `StorageInitializer` (`Infrastructure/Storage/StorageInitializer.cs`) manages `{MediaRoot}/{db,backups,assets,clips,tmp}`.
- **SignalR Hub & Client:** `StudioHub` at `/hubs/studio` via `IStudioEventBus` / `StudioHubNotifier` (`Features/Hub/StudioHub.cs`); Angular subscribes in `web/src/app/core/studio-realtime.service.ts` with `seq` tracking.
- **Angular:** Standalone + Signals (`web/src/app/app.routes.ts`, `app.ts`, `core/models.ts`, `core/studio-api.service.ts`, pages under `pages/{compose,queue,gallery,library,templates}/`).
- **Baseline Verification:** `dotnet test ComfyOrchestrator.slnx --nologo` (8/8 UnitTests, 11/11 IntegrationTests) and `npm --prefix web run build` (327.64 kB) all green.

### Reel Factory Milestones
- [x] **R1** Additive Data Model, Migration & Material Kits Vertical Slice (8/8 UnitTests, 12/12 IntegrationTests)
- [x] **R2** FFmpeg 15s Silent Reel Assembler & ElevenLabs Farsi Cue Sheet Generator (8/8 UnitTests, 13/13 IntegrationTests)
- [x] **R3** Angular Studio UI (Material Kits & Reel Assembler) (`tsc --noEmit` + `ng build` clean)
- [x] **R4** Permanent Playwright E2E Verification & Final Cleanup (`reel-factory.spec.ts` + full suite 6/6 E2E, 8/8 Unit, 13/13 Integration, `check-clean.ps1` PASSED)

### Reel Factory Stage 1 Scale Upgrade (S1 → S4)
- [x] **S1** 12 Shot Archetypes, `MaterialCategory`, `ArchetypePromptLibrary`, EF migration `AddReelFactoryScale`
- [x] **S2** 5 Rotating Reel Recipes (`ReelRecipeCatalog`, `GET /api/reels/recipes`) & Semantic Claim-to-Slot Mapping
- [x] **S3** Bulk 300-Product CSV Importer (`import-csv`, `import-template.csv`) & `enqueue-bulk` Night-Run Scheduler
- [x] **S4** Angular Studio UI Updates, `ReelFactoryScaleIntegrationTests`, `reel-factory.spec.ts` (7/7 E2E, 8/8 Unit, 14/14 Integration, `check-clean.ps1` PASSED)
