# Frontend & Testing Runbook

## Angular 21 Studio UI (`web/src/app/`)
- **Pattern:** Standalone components, `ChangeDetectionStrategy.OnPush`, Angular Signals, no external UI component library.
- **Core Services:**
  - `core/models.ts` — Typed DTOs, `SHOT_ARCHETYPES` (12), `MATERIAL_CATEGORIES` (8), `ReelRecipe`, `MaterialKit`, `ReelDraftDetail`.
  - `core/studio-api.service.ts` — Typed `HttpClient` wrapper for `/api/*`.
  - `core/studio-realtime.service.ts` — `@microsoft/signalr` client on `/hubs/studio` with `seq` gap detection and RxJS subjects (`queueDirty$`, `clipReady$`, `clipUpscaled$`, `reelAssembled$`, `reelFailed$`).
- **Routes (`app.routes.ts` & `app.ts`):**
  - `/compose` (`pages/compose/compose.page.ts`) — Batch Matrix (`cartesian`) & Single Job composer.
  - `/queue` (`pages/queue/queue.page.ts`) — Live GPU queue, CDK drag-reorder, pause/resume/clear/retry.
  - `/gallery` (`pages/gallery/gallery.page.ts`) — Clip grid, status tabs, `MaterialKit` & `ShotArchetype` filters, Theatre modal w/ keyboard triage (`s`/`a`/`x`/`z`/`r`/`f`) and Reel Factory quick tagger.
  - `/library` (`pages/library/library.page.ts`) — Reusable asset manager.
  - `/templates` (`pages/templates/templates.page.ts`) — Workflow JSON + descriptor import, validation, dry-run diff, server compatibility check.
  - `/material-kits` (`pages/material-kits/material-kits.page.ts`) — Kit CRUD, semantic Farsi claims, 12-archetype readiness pill bar with `I2V` showroom-photo badges, optional I2V template selector, CSV import modal, recipe selector, multi-select **Queue Overnight Batch** (`~2.4m/clip` estimate).
  - `/reels` & `/reels/:id` (`pages/reels/reels.page.ts`) — 6-slot storyboard editor with `Raw` / `HD Upscaled` badges, selective **Upscale Shortlisted Clips** action, `Prefer Upscaled` toggle, trim controls, recipe re-drafting, silent `1080×1920` MP4 preview/download, ElevenLabs Farsi cue sheet + clipboard copy.
  - `/scene-boards` & `/scene-boards/:id` (`pages/scene-boards/scene-boards.page.ts`) — Film pre-viz Scene Boards, Lookbook Subjects (`Character|Location|Prop|LightingRig`) with reference-image auto-binding, mood-board grid, and shot exploration launcher.
  - `/sequences` & `/sequences/:id` (`pages/sequences/sequences.page.ts`) — Arbitrary-length Film Sequence animatics (`16:9`, `2.39:1`, `1.85:1`, `9:16`), Fit/Fill scaling, Windows-safe burn-in slate, mixed still/video assembly, selective video upscaling, and `.otio` / `.edl` / shot-list JSON NLE exports.

## Testing Suites & Conventions
### 1. .NET Tests (`dotnet test ComfyOrchestrator.slnx --nologo`)
- **UnitTests (11):** `JobStateMachineTests.cs`, `PersistenceSchemaTests.cs`, `TemplateBinderTests.cs`, `NleTimelineExporterTests.cs`.
- **IntegrationTests (21):** `ComfyUiClientContractTests.cs`, `ServerStatusIntegrationTests.cs`, `OrchestratorPipelineTests.cs`, `GalleryAndTriageIntegrationTests.cs`, `MaterialKitIntegrationTests.cs`, `ReelAssemblyIntegrationTests.cs`, `ReelFactoryScaleIntegrationTests.cs`, `SequenceAssemblyAndImageMediaTests.cs`, `PresetsIntegrationTests.cs`, `SceneBoardsIntegrationTests.cs`, `FilmSequenceIntegrationTests.cs`.
- **FFmpeg Subprocess Rule:** When spawning `ffmpeg`/`ffprobe` with `RedirectStandardError = true` or `RedirectStandardOutput = true`, **always** read `StandardError.ReadToEndAsync()` / `StandardOutput.ReadToEndAsync()` concurrently **before** `await proc.WaitForExitAsync()` to prevent pipe-buffer deadlocks.

### 2. Playwright E2E (`web/e2e/`)
- **Config (`web/playwright.config.ts`):** Uses `channel: 'chrome'` (for H.264 playback, no extra browser download), ignores `live-smoke.spec.ts`, starts isolated MockComfy (`:8191`), API (`:5081`, `ASPNETCORE_ENVIRONMENT=Testing`, `Storage__MediaRoot=web/.e2e-tmp/media`), and Angular (`:4201`).
- **Specs (7 tests):**
  - `m3-studio.spec.ts` (3 tests: E1–E10 + axe-core a11y)
  - `m4-gallery.spec.ts` (1 test: E11–E16)
  - `video-creation.spec.ts` (1 test: single video creation & Range MP4 delivery)
  - `reel-factory.spec.ts` (2 tests: Material Kit -> 6 clips -> silent MP4 + cue sheet; UTF-8 Persian CSV import -> `durability` recipe -> semantic claims)
  - `film-studio.spec.ts` (1 test: Cinematography Preset sweep T2I still -> Gallery promote -> SceneBoard lookbook I2V exploration -> 2.39:1 burn-in animatic & OTIO/EDL export)
  - `live-smoke.spec.ts` + `playwright.live.config.ts` — Manual live-server smoke only (never run in CI/automated `npm run e2e`).
- **Cleanup & Disk Hygiene (`C:` space):**
  - Always run `npm --prefix web run e2e:clean` after E2E runs (`global-teardown.ts` + `e2e:clean` remove `.e2e-tmp` and `test-results`).
  - Never leave stray `.cjs`, `.mjs`, `.tmp`, `.orig`, or `.db*` files outside `.data/` — verify with `scripts/check-clean.ps1`.
