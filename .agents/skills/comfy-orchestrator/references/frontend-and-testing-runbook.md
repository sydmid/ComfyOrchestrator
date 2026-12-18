# Frontend & Testing Runbook

## Angular 21 Studio UI (`web/src/app/`)
- **Pattern:** Standalone components, `ChangeDetectionStrategy.OnPush`, Angular Signals, no external UI component library, global `:focus-visible` outlines (`styles.scss`), `dir="auto"` RTL support on bilingual EN/FA inputs and Farsi cue sheets.
- **Core Services & Utilities (`core/`):**
  - `core/models.ts` — Typed DTOs, `TaxonomyItemDto`, `ReelRecipe`, `MaterialKit`, `ReelDraftDetail`, `SceneBoard`, `FilmSequenceDetail` (live taxonomy options come from `TaxonomyStoreService`).
  - `core/studio-api.service.ts` — Typed `HttpClient` wrapper for `/api/*` (incl. `setTemplateActive`, `getClipsPaged`, `retryFailedJobs`).
  - `core/studio-realtime.service.ts` — `@microsoft/signalr` client on `/hubs/studio` with `seq` gap detection and RxJS subjects (`queueDirty$`, `clipReady$`, `clipUpscaled$`, `reelAssembled$`, `reelFailed$`, `sequenceAssembled$`, `sequenceFailed$`).
  - `core/studio-feedback.service.ts` — Global toast stack (with 5s Undo support), promise-based `confirm()` modal for permanent destructive actions, and `extractError()` helper.
  - `core/compose-draft.service.ts` — Root-scoped `ComposePage` draft persistence across tab switches.
  - `core/dirty-guard.ts` — `unsavedChangesGuard` (`CanDeactivateFn`) protecting `gallery`, `reels`, and `sequences` routes when `isDirty()` is true.
  - `core/taxonomy-store.service.ts` — Root-scoped signal store caching `/api/taxonomies?includeInactive=true` for dynamic dropdowns/pills across both Reel Factory and Film Studio.
  - `core/format-eta.ts` — Shared `formatEta()` helper for topbar live job pill and `QueuePage`.
- **Shared Components (`shared/`):**
  - `shared/clip-picker-modal.component.ts` (`ClipPickerModalComponent`) — Visual thumbnail picker modal using `getClipsPaged` (`limit: 48`, `Load more` cursor pagination, `250ms` debounced search), media/status/duration badges, and `Escape`/backdrop close.
  - `shared/clip-theatre.component.ts` (`ClipTheatreComponent`) — Full-screen Theatre lightbox shared by `GalleryPage` and `SceneBoardsPage`, with keyboard triage (`j`/`k`/`s`/`a`/`p`/`x`/`i`/`z`/`r`/`f`/`?`/`Esc`), `Shift+ArrowLeft/Right` (`±0.1s` step), `Ctrl/Cmd+S` unified metadata save, dirty-state prompt, and `Send to Sequence`.
- **Shell & Routes (`app.routes.ts` & `app.ts`):**
  - **Navigation:** Segmented Workspace Switcher (`Studio` | `Reel Factory` | `Film Studio`) with pinned 1-click `Gallery` and `Queue` links, responsive collapse (`<= 960px`), and live GPU job progress pill (`Running · % · ETA`) in `server-pill`.
  - `/compose` (`pages/compose/compose.page.ts`) — Persistent Batch Matrix (`cartesian`) & Single Job composer, live `Queue Batch (N jobs · ~Xm)` metering (`> 20` warning), `Undo Expansion` for presets, slot-compatible asset buttons, and `?startAssetId=` / `?templateId=` handoffs.
  - `/queue` (`pages/queue/queue.page.ts`) — Live GPU queue with `ETA`, collapsible `Batch · N remaining` grouping inside CDK drag-reorderable pending list, `Failed only` history filter, confirmation-gated `Retry All Failed` (`POST /api/jobs/retry-failed`), and confirmation-gated `Clear Pending` / `Delete`.
  - `/gallery` (`pages/gallery/gallery.page.ts`) — 1-click status tabs, compact Row 1 (`Search`, `Media Type` toggle, `Filters (N)` popover, active filter chips, inline `+ Collection`), bulk triage, and shared `ClipTheatreComponent`.
  - `/library` (`pages/library/library.page.ts`) — Reusable asset manager with `250ms` debounced search and delete confirmation.
  - `/templates` (`pages/templates/templates.page.ts`) — Loads active & inactive templates (`includeInactive=true`), workflow/descriptor `.json` drag-and-drop & file picker, `Activate`/`Deactivate` toggle (`PATCH /api/templates/{id}/active`), validation, dry-run diff, server compatibility check, collapsible `Bindings Summary`, and `Use in Compose →` link.
  - `/taxonomies` (`pages/taxonomies/taxonomies.page.ts`) — Dynamic Taxonomy Manager inside the **Studio** workspace for `ShotArchetype`, `MaterialCategory`, `PresetCategory`, and `LookbookKind` (CRUD, prompt template editing, activate/deactivate, `Sync Defaults`, JSON export/import).
  - `/material-kits` (`pages/material-kits/material-kits.page.ts`) — Slide-over `+ New Material Kit` / `Edit` drawer, client-side `Search (EN/FA)`, `Category`, and `Readiness` filters, kind-filtered `T2V`/`I2V` template pickers, 12-archetype readiness bar + legend, CSV import modal, and multi-select **Queue Overnight Batch** (`~2.4m/clip` estimate).
  - `/reels` & `/reels/:id` (`pages/reels/reels.page.ts`) — 6-slot storyboard editor with `Settings` toggle, `unsavedChangesGuard` + dirty badge, `ClipPickerModalComponent` (`Swap`), inline `Preview` + `Set In`/`Set Out` scrubbing, selective **Upscale Shortlisted Clips**, silent `1080×1920` MP4 preview/download, and `dir="auto"` ElevenLabs Farsi cue sheet.
  - `/scene-boards` & `/scene-boards/:id` (`pages/scene-boards/scene-boards.page.ts`) — Slide-over `+ New Scene` drawer, Lookbook Subjects with reference-image auto-binding, `Show all (N)` preset expansion, shot exploration launcher, and mood-board grid opening `ClipTheatreComponent`.
  - `/sequences` & `/sequences/:id` (`pages/sequences/sequences.page.ts`) — Slide-over `+ New Sequence` drawer, `Settings` toggle, `unsavedChangesGuard` + dirty badge, proportional pacing bar, `ClipPickerModalComponent` (`+ Add Shot`/`Swap`), inline `Preview` + `Set In`/`Set Out`, 5s Undo toast on shot removal, `.otio`/`.edl`/JSON exports.

## Testing Suites & Conventions
### 1. .NET Tests (`dotnet test ComfyOrchestrator.slnx --nologo`)
- **UnitTests (27):** `JobStateMachineTests.cs`, `PersistenceSchemaTests.cs`, `TemplateBinderTests.cs`, `NleTimelineExporterTests.cs`, `ArchitectureBoundaryTests.cs`, `TaxonomyBaseFeederTests.cs`, `AuditRegressionUnitTests.cs`.
- **IntegrationTests (31):** `ComfyUiClientContractTests.cs`, `ContractBaselineTests.cs`, `ServerStatusIntegrationTests.cs`, `OrchestratorPipelineTests.cs`, `GalleryAndTriageIntegrationTests.cs`, `MaterialKitIntegrationTests.cs`, `ReelAssemblyIntegrationTests.cs`, `ReelFactoryScaleIntegrationTests.cs`, `SequenceAssemblyAndImageMediaTests.cs`, `PresetsIntegrationTests.cs`, `SceneBoardsIntegrationTests.cs`, `FilmSequenceIntegrationTests.cs`, `AuditRegressionIntegrationTests.cs`, `V12UxApiIntegrationTests.cs`, `TaxonomyIntegrationTests.cs`.
- **FFmpeg Subprocess Rule:** When spawning `ffmpeg`/`ffprobe` with `RedirectStandardError = true` or `RedirectStandardOutput = true`, **always** read `StandardError.ReadToEndAsync()` / `StandardOutput.ReadToEndAsync()` concurrently **before** `await proc.WaitForExitAsync()` to prevent pipe-buffer deadlocks.

### 2. Angular Unit Tests (`npm --prefix web run test`)
- **Vitest (`ng test --watch=false`):** `web/src/app/app.spec.ts` (2 tests verifying `App` shell brand & primary navigation with mocked `StudioRealtimeService` and router/HTTP test providers).

### 3. Playwright E2E (`web/e2e/`)
- **Config (`web/playwright.config.ts`):** Uses `channel: 'chrome'` (for H.264 playback, no extra browser download), ignores `live-smoke.spec.ts`, starts isolated MockComfy (`:8191`), API (`:5081`, `ASPNETCORE_ENVIRONMENT=Testing`, `Storage__MediaRoot=web/.e2e-tmp/media`), and Angular (`:4201`).
- **Specs (24 tests across 13 active spec files):**
  - `m3-studio.spec.ts` (3 tests: E1–E10 + axe-core a11y)
  - `m4-gallery.spec.ts` (1 test: E11–E16)
  - `video-creation.spec.ts` (1 test: single video creation & Range MP4 delivery)
  - `reel-factory.spec.ts` (2 tests: Material Kit -> 6 clips -> silent MP4 + cue sheet; UTF-8 Persian CSV import -> `durability` recipe -> semantic claims)
  - `film-studio.spec.ts` (1 test: Cinematography Preset sweep T2I still -> Gallery promote -> SceneBoard lookbook I2V exploration -> 2.39:1 burn-in animatic & OTIO/EDL export)
  - `audit-reel-scope.spec.ts` (4 tests: A1–A4 Reel Factory audit suite)
  - `audit-film-scope.spec.ts` (4 tests: B1–B4 Film Pre-Viz audit suite)
  - `audit-cross-domain-and-resilience.spec.ts` (3 tests: C1–C3 isolation, OOM fault injection, deep-link reload)
  - `ux-milestone1.spec.ts` (1 test: Milestone 1+ verification at `1440×900` & `1024×768`)
  - `ux-milestone2.spec.ts` (1 test: Milestone 2 verification at `1440×900` & `1024×768`)
  - `ux-milestone3.spec.ts` (1 test: Milestone 3 verification at `1440×900` & `1024×768`)
  - `ux-v1.2-api.spec.ts` (1 test: v1.2 template toggle, paged ClipPicker `Load more`, and `POST /api/jobs/retry-failed`)
  - `dynamic-taxonomy.spec.ts` (1 test: create custom `ShotArchetype` in `/taxonomies` -> use in Material Kit & MockComfy job -> deactivate while preserving historical clip)
  - `live-smoke.spec.ts` + `playwright.live.config.ts` — Manual live-server smoke only (never run in CI/automated `npm run e2e`).
- **Cleanup & Disk Hygiene (`C:` space):**
  - Always run `npm --prefix web run e2e:clean` after E2E runs (`global-teardown.ts` + `e2e:clean` remove `.e2e-tmp` and `test-results`).
  - Never leave stray `.cjs`, `.mjs`, `.tmp`, `.orig`, or `.db*` files outside `.data/` — verify with `scripts/check-clean.ps1`.
