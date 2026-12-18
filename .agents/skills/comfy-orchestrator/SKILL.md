---
name: comfy-orchestrator
description: Principal architecture and operations guide for ComfyOrchestrator (.NET 10 + Angular 21 + SQLite WAL). Use when modifying the GPU queue worker, ComfyUI HTTP/WS client, workflow template binder, dynamic taxonomies & TaxonomyBaseFeeder, Material Kits, Shot Archetypes, Reel Recipes, FFmpeg 15s silent Reel assembler, ElevenLabs Farsi cue sheets, bulk CSV importer, or running tests/dev sessions.
---

# ComfyOrchestrator Studio & Reel Factory

## System Purpose & Live Topology
- **Stack:** `.NET 10` Minimal APIs + `EF Core 10` (`SQLite WAL`) + `SignalR` (`/hubs/studio`) + `Angular 21` (Standalone + Signals) + `FFmpeg`/`FFprobe`.
- **Workstation (Dev):** Windows 10/11, `.NET SDK 10.0.103` (`global.json`), `Node 22` / `npm 10.9.2`, PowerShell 5.1 compatible scripts, `ffmpeg`/`ffprobe` on `PATH` (with optional portable binary fallback in `src/ComfyOrchestrator.Infrastructure/Media/FfmpegMediaTool.cs`).
- **Live Remote GPU Server:** `http://192.168.1.156:8188` (`ComfyUI 0.39.0`, Linux/WSL2, `NVIDIA GeForce RTX 3080 Ti` 12 GB VRAM).
  - **MiniMax H3 Turbo Profile:** `384×672` (`9:16`), `73` frames (`3.042s` @ 24fps), `8` steps (`minimax_h3_fl2v_turbo_8step_v1.0_comfyui_bf16.safetensors` + `MiniMaxLowVRAMAttention` `head_chunks: 4`).
  - **Measured Telemetry:** `179.4s` cold model load, **~143.4s/clip** warm, `11.39 / 12.0 GB` peak VRAM (`0.61 GB` min free).
- **Local Ports:** API `:5080` (`127.0.0.1:5080`), Angular dev `:4200` (`proxy.conf.json` -> `:5080`), MockComfy `:8189`; Playwright isolated ports `:5081` / `:4201` / `:8191`.

## Hard Architectural Invariants (Do-Not-Break)
1. **Depth-1 DB Queue & Idempotent Submit:** `GpuWorker` (`src/ComfyOrchestrator.Infrastructure/Queue/GpuWorker.cs`) claims 1 `Pending` job at a time. **Never** blindly retry `POST /prompt`; reconcile ambiguous failures via `GET /history/{id}` and `GET /queue`.
2. **Zero Hardcoded Node IDs:** All ComfyUI graphs are frozen API-format JSON + declarative `WorkflowTemplateDescriptor` bindings (`src/ComfyOrchestrator.Application/Features/Templates/TemplateBinder.cs`).
3. **Additive-Only EF Core Migrations & Dynamic Taxonomies:** Use `dotnet tool run dotnet-ef`. Keep the 12 engine/protocol enums in `src/ComfyOrchestrator.Domain/Enums/DomainEnums.cs` (`JobState`, `JobRunState`, `FailureKind`, `MediaType`, `TemplateKind`, `ClipStatus`, etc.) strictly typed in C#; creative taxonomies (`shot-archetype`, `material-category`, `preset-category`, `lookbook-kind` in `TaxonomyItems`) and `ReelRecipes` are DB-backed and idempotently seeded by `TaxonomyBaseFeeder` (`src/ComfyOrchestrator.Infrastructure/Persistence/TaxonomyBaseFeeder.cs`). New columns on shared tables (`src/ComfyOrchestrator.Domain/Entities/`) must be nullable or defaulted.
4. **Silent Video Only + Farsi Cue Sheets:** `ReelAssemblerService` (`src/ComfyOrchestrator.Application/Features/Reels/ReelAssemblerService.cs`) strips all audio (`-an`), normalizes to `1080×1920` @ 30fps `yuv420p`, and verifies `0` audio streams via `ffprobe`. `ReelCueSheetGenerator` (`src/ComfyOrchestrator.Application/Features/Reels/ReelCueSheetGenerator.cs`) uses `JavaScriptEncoder.UnsafeRelaxedJsonEscaping` for clean UTF-8 Persian.
5. **Protect Remote Server & Local Tests:** Never modify `192.168.1.156` or hit it from automated tests. Automated tests use `MockComfy` (`src/ComfyOrchestrator.MockComfy`) + synthetic `lavfi` MP4s (`< 200 KB`), Chromium-only Playwright, and must pass `scripts/check-clean.ps1`.
6. **API Enum & Taxonomy Parsing:** Minimal API request DTOs accept enum/taxonomy fields as `string?`; engine enums parse via `Enum.TryParse`, while dynamic taxonomy codes (`ShotArchetype`, `Category`, `Kind`) resolve case-insensitively via `ITaxonomyRegistry.ResolveCode` (supporting `Code`, `LegacyName`, and `LegacyIntId`).

## Essential Commands
| Task | Command |
|---|---|
| Start dev (API + Angular -> real ComfyUI) | `just start-dev` (or `.\start-dev-session.ps1`) |
| Start dev w/ MockComfy (`:8189`) | `just start-dev-mock` (or `.\start-dev-session.ps1 -WithMock`) |
| Stop dev processes | `just stop-dev` (or `.\stop-dev-session.ps1`) |
| Production build & run (`:5080`) | `just run` |
| Run all .NET tests (Unit + Integration) | `dotnet test ComfyOrchestrator.slnx --nologo` |
| Add EF Core migration | `dotnet tool run dotnet-ef migrations add <Name> --project src/ComfyOrchestrator.Infrastructure --startup-project src/ComfyOrchestrator.Api --output-dir Persistence/Migrations` |
| Angular lint & prod build | `npm --prefix web run lint && npm --prefix web run build` |
| Playwright E2E (MockComfy + cleanup) | `npm --prefix web run e2e && npm --prefix web run e2e:clean` |
| Repo cleanliness check | `powershell -ExecutionPolicy Bypass -File scripts/check-clean.ps1` |
| Configure dual-push (GitHub + Gitea) | `powershell -ExecutionPolicy Bypass -File cicd/setup-dual-remote.ps1` |
| Build & export Ubuntu release bundle | `.\build-and-export-ubuntu.ps1` (or `./build-and-export-ubuntu.sh`) |

## Reference Routing Table
| Read This File | When Working On |
|---|---|
| [references/backend-architecture-and-data.md](references/backend-architecture-and-data.md) | Solution layout, Vertical Slices, EF Core entities/enums, SignalR hub events, `appsettings` keys |
| [references/comfyui-worker-and-live-server.md](references/comfyui-worker-and-live-server.md) | `GpuWorker`, `IngestPipeline`, `IComfyUiClient`, `MockComfy`, template binder, `192.168.1.156:8188` constraints |
| [references/reel-factory-and-farsi-pipeline.md](references/reel-factory-and-farsi-pipeline.md) | `MaterialKitEndpoints`, dynamic archetypes & `ReelRecipes`, FFmpeg assembler, Farsi cue sheets, CSV import |
| [references/frontend-and-testing-runbook.md](references/frontend-and-testing-runbook.md) | Angular routes/services/pages, xUnit + Playwright specs, FFmpeg stderr deadlock rule, `C:` disk hygiene |
| [../../../docs/CICD_UBUNTU_DEPLOY.md](../../../docs/CICD_UBUNTU_DEPLOY.md) | Dual-origin push, Gitea Actions workflow, `/data/comfy-orchestrator` systemd bootstrap, atomic deploy & rollback |
