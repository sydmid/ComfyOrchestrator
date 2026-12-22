---
name: comfy-orchestrator
description: Principal architecture and operations guide for ComfyOrchestrator (.NET 10 + Angular 21 + SQLite WAL). Use when modifying the GPU queue worker, ComfyUI HTTP/WS client, workflow template binder & /object_info discovery/smoke-test tools, dynamic taxonomies & TaxonomyBaseFeeder, Layer B1 Reel Factory (Material Kits, Shot Archetypes, Reel Recipes, FFmpeg 15s silent Reel assembler, ElevenLabs Farsi cue sheets, CSV importer), Layer B2 Film Studio (Scene Boards, Multi-Lookbooks, Shot-First Beat Sheets, Bulk Dailies Triage, 2-up A/B Compare, Film Sequences NLE Rough-Cut & OTIO/EDL export), or running tests/dev sessions.
---

# ComfyOrchestrator Studio, Reel Factory & Film Studio

## System Purpose & Live Topology
- **Stack:** `.NET 10` Minimal APIs + `EF Core 10` (`SQLite WAL`) + `SignalR` (`/hubs/studio`) + `Angular 21` (Standalone + Signals + CDK DragDrop) + `FFmpeg`/`FFprobe`.
- **Workstation (Dev):** Windows 10/11, `.NET SDK 10.0.103` (`global.json`), `Node 22` / `npm 10.9.2`, PowerShell 5.1 compatible scripts, `ffmpeg`/`ffprobe` on `PATH` (or `tools/ffmpeg/` fallback in `src/ComfyOrchestrator.Infrastructure/Media/FfmpegMediaTool.cs`).
- **Two Co-Equal Domain Workspaces on Shared Core Engine:**
  - **Layer B1 — Interior-Design Reel Factory (`/material-kits`, `/reels`):** Bilingual EN/FA material catalog, UTF-8 CSV bulk import, 12 shot archetypes, 5 rotating recipes, smart showroom-photo I2V auto-binding, `1080×1920` 30fps silent (`-an`) MP4 assembly, and timecoded ElevenLabs Farsi cue sheets.
  - **Layer B2 — Film Pre-Viz & Rough-Cut Studio (`/scene-boards`, `/sequences`):** Aspect-aware (`9:16`, `16:9`, `2.39:1`, `1.85:1`, `1:1`) visual storyboarding, Multi-Lookbook continuity anchors, Shot-First Beat Sheet (`+10` auto-numbering), external media take import (`__external-import`), sticky bulk triage + Frame.io-style 2-up A/B compare, Resolve-style double-buffered client-side Rough-Cut Program Monitor + CDK Magnetic Timeline + Clip Inspector, FFmpeg silent (`-an`) animatics with optional burn-in slate, and `.otio` / CMX 3600 `.edl` / Shot-List JSON NLE handoff.
- **Live Remote GPU Server:** `http://192.168.1.156:8188` (`ComfyUI 0.39.0`, Linux/WSL2, `NVIDIA GeForce RTX 3080 Ti` 12 GB VRAM).
  - **MiniMax H3 Turbo Profile:** `384×672` (`9:16`), `73` frames (`3.042s` @ 24fps), `8` steps (`minimax_h3_fl2v_turbo_8step_v1.0_comfyui_bf16.safetensors` + `MiniMaxLowVRAMAttention` `head_chunks: 4`; `179.4s` cold / `~143.4s` warm / `11.39 GB` peak VRAM).
- **Local Ports:** API `:5080` (`127.0.0.1:5080`), Angular dev `:4200` (`proxy.conf.json` -> `:5080`), MockComfy `:8189`; Playwright isolated stack `:5081` / `:4201` / `:8191`.

## Hard Architectural Invariants (Do-Not-Break)
1. **Depth-1 DB Queue, Idempotent Submit & Failure Recovery:** `GpuWorker` (`src/ComfyOrchestrator.Infrastructure/Queue/GpuWorker.cs`) claims 1 `Pending` job at a time. **Never** blindly retry `POST /prompt`; reconcile via `GET /history/{id}` and `GET /queue`. Resuming the queue (`POST /api/queue/resume` or `POST /api/queue/retry-and-resume`) resets `_consecutiveFailures` via `IQueueWakeupSignal.RequestFailureCounterReset` and clears `queue.pausedMetaJson`.
2. **Zero Hardcoded Node IDs & Non-Mutating Smoke Tests:** All ComfyUI graphs are frozen API-format JSON + declarative `WorkflowTemplateDescriptor` bindings (`src/ComfyOrchestrator.Application/Features/Templates/TemplateBinder.cs`). `POST /api/templates/{id}/smoke-test` clamps steps/frames on an ephemerally bound copy at the front of `Pending` (without preempting an active depth-1 render) and ingests as `ClipStatus.Archived` tagged `smoke-test`.
3. **Additive-Only EF Core Migrations, Tolerant State & Hidden System Provenance:**
   - Use `dotnet tool run dotnet-ef`. Keep the 12 engine/protocol enums in `src/ComfyOrchestrator.Domain/Enums/DomainEnums.cs` strictly typed (`JobConfiguration.ParseJobState` + `StorageInitializer` normalize legacy `'Succeeded'` -> `Completed`).
   - Creative taxonomies (`shot-archetype`, `material-category`, `preset-category`, `lookbook-kind` in `TaxonomyItems`) and `ReelRecipes` are DB-backed and idempotently seeded by `TaxonomyBaseFeeder`.
   - External media imported via `POST /api/scene-boards/{id}/import-take` binds to idempotent inactive system template `key: "__external-import"`, which **must** remain filtered out of `/api/templates`, `/templates` UI lists, and workflow dropdowns.
4. **OpenAPI Contract Lockstep (`ContractBaselineTests.cs`):** Whenever adding, renaming, or removing any Minimal API route, update the alphabetically sorted `expectedRoutes` array in `tests/ComfyOrchestrator.IntegrationTests/ContractBaselineTests.cs`.
5. **Silent Video Only + Farsi Cue Sheets & Layer B1 Isolation:** Both `ReelAssemblerService` (`1080×1920` @ 30fps) and `SequenceAssemblerService` (`16:9`, `2.39:1`, `1.85:1`, `9:16`) strip all audio (`-an`) and verify `HasAudio == false` via `ffprobe`. `ReelCueSheetGenerator` outputs unescaped UTF-8 Persian. Never regress Layer B1 Reel Factory flows when modifying Film Studio or shared modals.
6. **Protect Remote Server & Local Hygiene:** Automated tests never touch `192.168.1.156`; they run against `MockComfy` (`src/ComfyOrchestrator.MockComfy`), Chromium-only Playwright (`channel: 'chrome'`), and must pass `scripts/check-clean.ps1`.

## Verified Test Baseline & Essential Commands
- **Current Baseline:** `.NET` **`34/34` Unit** + **`36/36` Integration** (`70/70`), Angular **`25/25` Vitest** (`8` spec files), Playwright **`30/30` E2E** (`19` active spec files; `live-smoke.spec.ts` excluded).

| Task | Command |
|---|---|
| Start dev (API + Angular -> real ComfyUI) | `just start-dev` (or `.\start-dev-session.ps1`) |
| Start dev w/ MockComfy (`:8189`) | `just start-dev-mock` (or `.\start-dev-session.ps1 -WithMock`) |
| Stop dev processes | `just stop-dev` (or `.\stop-dev-session.ps1`) |
| Production build & run (`:5080`) | `just run` |
| Run all .NET tests (`34` Unit + `35` Integration) | `dotnet test ComfyOrchestrator.slnx --nologo` |
| Add EF Core migration | `dotnet tool run dotnet-ef migrations add <Name> --project src/ComfyOrchestrator.Infrastructure --startup-project src/ComfyOrchestrator.Api --output-dir Persistence/Migrations` |
| Angular lint, prod build & Vitest (`25` tests) | `npm --prefix web run lint && npm --prefix web run build && npm --prefix web run test -- --watch=false` |
| Playwright E2E (`30` tests + cleanup) | `npm --prefix web run e2e && npm --prefix web run e2e:clean` |
| Repo cleanliness check | `powershell -ExecutionPolicy Bypass -File scripts/check-clean.ps1` |
| Configure dual-push / Ubuntu bundle | `powershell -ExecutionPolicy Bypass -File cicd/setup-dual-remote.ps1` / `.\build-and-export-ubuntu.ps1` |

## Reference Routing Table
| Read This File | When Working On |
|---|---|
| [references/backend-architecture-and-data.md](references/backend-architecture-and-data.md) | Solution layout, Vertical Slices, migrations, entities, Film Studio/Queue/Template endpoints, `ContractBaselineTests`, SignalR events |
| [references/comfyui-worker-and-live-server.md](references/comfyui-worker-and-live-server.md) | `GpuWorker` pause/ETA/recovery, `IngestPipeline`, deep `/object_info` & `COMFY_DYNAMICCOMBO_V3` validator, smoke tests, `192.168.1.156:8188` |
| [references/reel-factory-and-farsi-pipeline.md](references/reel-factory-and-farsi-pipeline.md) | `MaterialKitEndpoints`, dynamic archetypes & `ReelRecipes`, FFmpeg 15s silent assembler, Farsi cue sheets, CSV import |
| [references/frontend-and-testing-runbook.md](references/frontend-and-testing-runbook.md) | Angular routes/components, `[data-aspect]` framing, NLE rough-cut monitor/timeline/inspector, hotkeys, E2E selector guards & test counts |
| [../../../docs/CICD_UBUNTU_DEPLOY.md](../../../docs/CICD_UBUNTU_DEPLOY.md) | Dual-origin push, Gitea Actions workflow, `/data/comfy-orchestrator` systemd bootstrap, atomic deploy & rollback |
