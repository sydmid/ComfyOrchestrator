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

### UX Overhaul (Milestones 1 → 3)
- [x] **UX-M1** Safety & Feedback (`StudioFeedbackService` toasts/confirmations, `ComposeDraftService`, topbar live GPU progress pill, context-aware I2V handoff, live batch metering, preset expansion undo, `:focus-visible` & `dir="auto"`) (`5733fa3`)
- [x] **UX-M2** Navigation & Progressive Disclosure (Workspace Switcher + pinned `Gallery`/`Queue`, slide-over drawers for Material Kits/Scene Boards/Sequences, `CanDeactivate` dirty guards, unified Theatre save, Gallery filter popover + chips, Templates `.json` dropzone) (`99eda68`)
- [x] **UX-M3** Pro Review & Batch Efficiency (`ClipPickerModalComponent`, inline `Preview` + `Set In`/`Set Out` scrubbing, Sequence pacing bar, shared `ClipTheatreComponent` on Gallery & Scene Boards with `Shift+Arrow` stepping & `Send to Sequence`, Queue ETA + batch grouping + `Retry All Failed`) (`19e9720`)
- [x] **v1.2 UX APIs** Backend endpoints (`PATCH /api/templates/{id}/active`, `GET /api/clips/paged` with keyset cursor & `AddOutputClipIngestedAtIdIndex` migration, `POST /api/jobs/retry-failed`) + Angular wiring + `V12UxApiIntegrationTests` + `ux-v1.2-api.spec.ts`

### Dynamic Taxonomy & DB-Backed `ReelRecipes` (T1 → T5)
- [x] **T1** `TaxonomyItem` entity (`(GroupKey, Code)` UQ), `ITaxonomyRegistry` (`TaxonomyRegistryService`), `AddDynamicTaxonomies` migration, and idempotent `TaxonomyBaseFeeder` in `StorageInitializer.cs` (`afef667`)
- [x] **T2** Migrated `ShotArchetype`, `MaterialCategory`, `PresetCategory`, `LookbookKind` to DB-backed string codes + `ITaxonomyRegistry.ResolveCode` + `/api/taxonomies/*` endpoints (`ee3c8f5`)
- [x] **T3** Angular `TaxonomyStoreService`, dynamic dropdowns/pills across Reel Factory & Film Studio, and `/taxonomies` manager UI (`00ffd20`)
- [x] **T4** DB-backed `ReelRecipeEntity` (`AddReelRecipes` migration), idempotent 5-recipe seeding, and `POST/PUT/DELETE /api/reels/recipes` (`00f32d0`)
- [x] **T5** Playwright E2E (`web/e2e/dynamic-taxonomy.spec.ts`), docs/skill sync, and full regression gate (`3e1385e`)

### Film Studio UX Elevation (`E1` → `E5`, [`docs/plans/CHECKPOINT.md`](../plans/CHECKPOINT.md))
- [x] **E1** Queue Resilience (`JobConfiguration.ParseJobState`), `_consecutiveFailures` reset on resume, structured `QueuePauseDetailsDto`, `POST /api/queue/retry-and-resume`, global `<app-queue-health-banner>`, and `[data-aspect]` framing system
- [x] **E2** `/templates` Server Discovery Wizard (`GET /api/templates/server-catalog`), deep `COMFY_DYNAMICCOMBO_V3` & model-filename `CheckServerAsync`, and non-mutating 1-click `POST /api/templates/{id}/smoke-test`
- [x] **E3** Additive `AddMultiLookbookBindings` migration (`LookbookSubjectIdsJson`), Shot-First Beat Sheet (`Beats[]` + `+10` auto-numbering), `POST /api/scene-boards/{id}/import-take` (`__external-import`), ascending story lanes & live SignalR rendering cards
- [x] **E4** `PATCH /api/clips/batch`, sticky `<app-scene-bulk-toolbar>` (`Shift+Click`), Screening Room shuttle/frame-step/version strip + 2-up lockstep `<app-clip-ab-compare>`, and smart `<app-scene-cut-sequence-drawer>`
- [x] **E5** `/sequences` Resolve-style `<app-sequence-program-monitor>` (instant client-side mixed Still+Video Rough Cut + Assembled MP4 toggle), CDK `<app-sequence-magnetic-timeline>`, `<app-sequence-clip-inspector>` (alternate take swap + `TrimOut` clamping), Storyboard Grid toggle & NLE hotkeys

### Infrastructure Storage Upgrade (PostgreSQL + SeaweedFS S3)
- [x] **DB & Blob Providers** Added `PostgresStudioDbContext` (`InitialPostgres` migration), SeaweedFS S3 storage provider, migrator, and homelab deployment guide (`33a7e45`, `e5338f0`)

### `/library` Source Monitor, Frame Capture & Direct Template Handoff (`L1` → `L4`, `26ea906`)
- [x] **L1** `AssetOrigin.ExtractedFromAsset`, `DerivedFromAssetId` / `DerivedAtMs` (`AddAssetDerivedFromAsset` migration), server-side FFmpeg `POST /api/assets/{id}/capture-frame`
- [x] **L2** `media-chrome` Source Monitor modal (`library-preview-modal.component.ts`) with `,`/`.` frame stepping and 1-click **Capture Frame to Library**
- [x] **L3** Schema-driven `Use in Template` picker (`template-binding.utils.ts`, `template-picker-modal.component.ts`) and `/compose` handoff
- [x] **L4** Unit tests (`template-binding.utils.spec.ts`), integration tests, and `web/e2e/library-preview-capture.spec.ts`

### Universal Node-Based Pipeline Editor (`N1` → `N5`)
- [x] **N1** Canonical `GraphJson` v1 DTOs, `PipelineGraph`/`PipelineRun`/`PipelineNodeRun` entities, dual migrations (`AddPipelineGraphs` SQLite + `AddPipelineGraphsPostgres` Postgres), `PipelineDagValidator`, deterministic `PipelineHashCalculator`, sequential depth-1 `PipelineOrchestrator`/`PipelineWorker`, `FfmpegMediaTool.TrimVideoAsync`, 14 REST routes + SignalR `PipelineRunChanged`/`PipelineNodeChanged`, `ContractBaselineTests` & `ArchitectureBoundaryTests` (`15` endpoint files)
  - *Maintainer note (EF Core 10 dual-context quirk):* `PostgresStudioDbContext` inherits `StudioDbContext` and sorts alphabetically before it, so generating native SQLite (`TEXT`) migrations via `--context StudioDbContext` requires ensuring `PostgresStudioDbContextFactory` does not intercept design-time discovery.
- [x] **N2** Installed `@foblex/flow@19.5.0` + `@foblex/flow-dagre-layout@19.5.0`, lockstep TS models/API/SignalR, lazy-loaded `/node-editor` & `/node-editor/:id`, dynamic `template.run` sockets (excluding `__external-import`), template drift detection, Context Inspector & unit tests
- [x] **N3** Live `Full`/`FromNode`/`ToNode`/`Cancel`/`Resume From Here` execution, SignalR progress & `Cached` badges, static matte `<img>` previews (zero `<video>` tags), full-res `LibraryPreviewModal`/`ClipTheatre` inspection, Library & Gallery `Open in Node Editor` entry points, and `web/e2e/node-editor-library.spec.ts`
- [x] **N4** Film Studio & Reel Factory adapters (`film-pipeline.adapter.ts`, `reel-pipeline.adapter.ts`), backend domain context/sink verification, real Inspector entity pickers, `?scope=film|reels` URL/workspace preservation, scoped entry buttons (`sb-open-pipeline-btn`, `seq-open-pipeline-btn`, `mk-open-pipeline-btn`, `reel-open-pipeline-btn`), and `web/e2e/node-editor-domains.spec.ts`
- [x] **N5** Dagre `LR` Auto-Layout, `<f-minimap>` toggle, 16px grid snap, 50-entry Undo/Redo, multi-select, `Ctrl+D` duplicate, `M` bypass guard, `Del` delete, Quick-Add (`Tab`/`Space`/`Shift+A` + drag-wire-to-empty-canvas), JSON Export/Import modal, `node-card` CSS `< 4.00 kB`, WCAG AA `.btn.primary` (`#6746e8`) & `aria-label` fixes, `@axe-core/playwright` (`0` critical / `0` serious), and `web/e2e/node-editor-ergonomics.spec.ts`

## Verified Baseline
- **`.NET` Tests:** `dotnet test ComfyOrchestrator.slnx --nologo` → **53/53** UnitTests (`11` classes) + **41/41** IntegrationTests (`16` classes) passing (`94/94` total)
- **Angular:** `npm --prefix web run lint && npm --prefix web run build && npm --prefix web run test -- --watch=false` → clean (**42/42** Vitest unit tests across `12` spec files; `0` style warnings on `node-editor` components)
- **Playwright E2E:** `npm --prefix web run e2e && npm --prefix web run e2e:clean` → **34/34** tests passing (across `22` active spec files, incl. `@axe-core/playwright` 0 critical/serious on `/node-editor`)
- **Repo Hygiene:** `powershell -ExecutionPolicy Bypass -File scripts/check-clean.ps1` → PASSED
