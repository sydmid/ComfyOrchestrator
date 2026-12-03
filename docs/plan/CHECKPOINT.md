# CHECKPOINT — Project Status & Execution Tracker

> **Canonical Architecture & Operations Reference:** [`SKILL.md`](../../.agents/skills/comfy-orchestrator/SKILL.md) (and [`references/`](../../.agents/skills/comfy-orchestrator/references/)).
> Pre-implementation planning drafts (`01`–`05`) were pruned after full implementation and live validation; `SKILL.md` is the single source of truth.

## Milestone Status

### Core Studio (M0 → M5)
- [x] **M0** Pre-flight: git init, `.gitignore`, local `dotnet-ef` 10.0.15
- [x] **M1** Skeleton + SQLite WAL + `IComfyUiClient` + `MockComfy`
- [x] **M2** `GpuWorker` + `TemplateBinder` + `IngestPipeline` + fault recovery
- [x] **M3** Angular 21 Studio UI (Compose, Queue, Library, Templates) + Playwright E2E
- [x] **M4** Gallery + theatre keyboard triage + provenance + rerun/frame-extract loops
- [x] **M5 (Live Cutover)** Validated against `http://192.168.1.156:8188` (`ComfyUI 0.39.0`, `RTX 3080 Ti` 12 GB, MiniMax H3 8-step Turbo `9:16` 3.04s clips)

### Reel Factory Extension (R1 → R4)
- [x] **R1** Additive Data Model, Migration (`AddReelFactory`) & Material Kits Vertical Slice
- [x] **R2** FFmpeg 15s Silent Reel Assembler (`1080×1920`, `-an`) & ElevenLabs Farsi Cue Sheet Generator
- [x] **R3** Angular Studio UI (`/material-kits`, `/reels`, Gallery MaterialKit/Archetype filters & tagging)
- [x] **R4** Permanent Playwright E2E (`web/e2e/reel-factory.spec.ts`) & Live Battle-Test (`Wire-Mesh Laminated Glass` 15s silent Reel)

### Reel Factory Stage 1 Scale Upgrade (S1 → S4)
- [x] **S1** 12 Shot Archetypes, `MaterialCategory`, `ArchetypePromptLibrary`, EF migration (`AddReelFactoryScale`)
- [x] **S2** 5 Rotating Reel Recipes (`ReelRecipeCatalog`, `GET /api/reels/recipes`) & Semantic Claim-to-Slot Mapping
- [x] **S3** Bulk 300-Product UTF-8 CSV Importer (`import-csv`, `import-template.csv`) & `enqueue-bulk` Night-Run Scheduler
- [x] **S4** Angular UI Updates, `ReelFactoryScaleIntegrationTests`, `reel-factory.spec.ts` (`a006efe`)

### Reel Factory Stage 2 Showroom-Grade Realism (U1 → U4)
- [x] **U1** Slot-0 `HookClaimFa` fix & beat claim deduplication in `ReelRecipeCatalog` + `ReelCueSheetGenerator` (`44024b9`)
- [x] **U2** Smart I2V showroom-photo auto-binding per `ShotArchetype` (`enqueue-kit`, `enqueue-bulk`, `i2vReadyArchetypes`) (`cbfcbf4`)
- [x] **U3** Selective ComfyUI AI Upscale pass (`AddClipUpscaling` migration, `POST /api/reels/{id}/upscale-clips`, `IngestUpscaleJobRunAsync`, `PreferUpscaled`) (`e4d2d87`)
- [x] **U4** Angular Studio UI (`/material-kits` I2V selector & badges, `/reels/:id` upscale controls & `HD Upscaled` badges), `reel-factory.spec.ts`, & skill/checkpoint sync

## Verified Baseline
- **`.NET` Tests:** `dotnet test ComfyOrchestrator.slnx --nologo` → 8/8 UnitTests + 16/16 IntegrationTests passing
- **Angular:** `npm --prefix web run lint && npm --prefix web run build` → clean
- **Playwright E2E:** `npm --prefix web run e2e` → 7/7 specs passing
- **Repo Hygiene:** `powershell -ExecutionPolicy Bypass -File scripts/check-clean.ps1` → PASSED
