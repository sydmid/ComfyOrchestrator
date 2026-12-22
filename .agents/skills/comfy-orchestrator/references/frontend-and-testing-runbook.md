# Frontend & Testing Runbook

## Angular 21 Studio UI (`web/src/app/`)
- **Pattern:** Standalone components, `ChangeDetectionStrategy.OnPush`, Angular Signals, `@angular/cdk/drag-drop`, no external UI widget library, global `:focus-visible` outlines & `[data-aspect]` CSS framing tokens (`web/src/styles.scss`), `dir="auto"` RTL support on bilingual EN/FA inputs and Farsi cue sheets.
- **Core Services (`core/`):**
  - `core/models.ts` — Typed DTOs (`QueuePauseDetails`, `ServerCatalogResponse`, `SmokeTestTemplateResponse`, `CheckServerTemplateResponse`, `SceneBoard`, `LookbookSubject`, `SceneBeatInput`, `FilmSequenceDetail`, `FilmSequenceProfile`, `MaterialKit`, `ReelDraftDetail`, `TaxonomyItemDto`).
  - `core/studio-api.service.ts` — Typed `HttpClient` (`withFetch()`) wrapper for `/api/*` (incl. `retryAndResumeQueue`, `getTemplateServerCatalog`, `smokeTestTemplate`, `enqueueSceneExploration`, `importSceneBoardTake`, `batchPatchClips`, `getFilmSequenceProfiles`, `getOtioExportUrl`).
  - `core/studio-realtime.service.ts` — `@microsoft/signalr` client on `/hubs/studio` tracking `serverStatus` (incl. `queuePauseDetails`), `progressByJob` (incl. `etaSec`, `sceneBoardId`, `shotCode`), and RxJS subjects (`queueDirty$`, `clipReady$`, `clipUpscaled$`, `reelAssembled$`, `reelFailed$`, `sequenceAssembled$`, `sequenceFailed$`).
  - `core/studio-feedback.service.ts` — Global toast stack (with 5s Undo support), promise-based `confirm()` modal, and `extractError()`.
  - `core/compose-draft.service.ts`, `core/dirty-guard.ts` (`unsavedChangesGuard`), `core/taxonomy-store.service.ts`, `core/format-eta.ts`.
- **Shared Components & Utilities (`shared/`):**
  - `shared/queue-health-banner.component.ts` (`QueueHealthBannerComponent`) — Mounted globally in `app.ts`; surfaces root-cause diagnostics (`templateKey`, `shotCode`, `failureKind`, `lastError`) when `serverStatus().queuePaused` is true, with 1-click **Retry Failed & Resume** (`POST /api/queue/retry-and-resume`), **Resume Only**, and **Inspect in Queue**.
  - `shared/aspect-frame.utils.ts` — `normalizeAspectProfile` (`9:16`, `16:9`, `2.39:1`, `1.85:1`, `1:1`), `gridMinColumnPx`, and `shouldContainInFrame` (auto-applies `.contain-media` letterbox/pillarbox when a clip's native aspect differs from the container's `[data-aspect]` token by `> 12%`, plus optional `.safe-guides-overlay` 90% action / 80% title safe guides).
  - `shared/preset-picker.component.ts` (`PresetPickerComponent`) — Categorized cinematography preset chips (`Framing`, `CameraMove`, `LightingStock`, `Custom`) with hover `cameraMetaJson` tooltip and custom preset CRUD + JSON export/import modal.
  - `shared/clip-picker-modal.component.ts` (`ClipPickerModalComponent`) — Aspect-aware cursor-paged picker (`getClipsPaged`, `limit: 48`); accepts optional `sceneBoardId` + `targetAspect` (sorts `This Scene` clips first while defaulting filter to `All Clips` so cross-route `/compose` stills remain immediately selectable, with `This Scene (N)`, `Stills | Video`, and `Approved Only` pills; zero impact on `ReelsPage` when `sceneBoardId` is unset).
  - `shared/clip-theatre.component.ts` (`ClipTheatreComponent`) — Domain-aware (`domainContext="film" | "reels" | "auto"`) full-screen screening room with shuttle speed bar (`0.5×`/`1×`/`2×`, `l` cycle), frame-accurate `Shift+←/→` (`1 / fps`), sibling **Version Stack Strip** (`Shot SCxx Takes`), `Compare A/B (c)` launcher, `Send to Sequence`, and `Use in Compose →` preserving `sceneBoardId`/`shotCode`/`lookbookSubjectId`.
  - `shared/clip-ab-compare.component.ts` (`ClipAbCompareComponent`) — Frame.io-style 2-up side-by-side synchronized lockstep player (`Space` play/pause both, shared scrubber, `1`/`2` or `✓ Pick A`/`✓ Pick B` to approve winner and optionally archive alternate).

## Page Workspaces (`pages/`)
- **Studio Workspace:**
  - `/compose` (`pages/compose/compose.page.ts`) — Persistent Batch Matrix & Single Job composer, `<app-preset-picker>`, live batch metering, and `?startAssetId=` / `?sceneBoardId=` / `?shotCode=` / `?lookbookSubjectId=` handoffs.
  - `/queue` (`pages/queue/queue.page.ts`) — Live step progress + `ETA`, collapsible batch groups, CDK drag-reorder, `Failed only` filter, `Retry All Failed`.
  - `/gallery` (`pages/gallery/gallery.page.ts`) — Status tabs, compact filter popover + active chips, aspect-aware card override, bulk triage, shared `ClipTheatreComponent`.
  - `/library` (`pages/library/`) — `library.page.ts` (SHA-256 deduplicated asset library), `library-preview-modal.component.ts` (Universal Source Monitor using `media-chrome` with `CUSTOM_ELEMENTS_SCHEMA`, `0.25×`–`2×` speed, `,`/`.` `-1f`/`+1f` frame stepping, `Capture Frame to Library` via `POST /api/assets/{id}/capture-frame`, inline post-capture `View Image` / `Use in Template →`), `template-picker-modal.component.ts` + `template-binding.utils.ts` (schema-driven active template & slot matching into `/compose?templateId=&bindSlot=&assetId=`).
  - `/templates` (`pages/templates/`) — `templates.page.ts`, `template-discovery-wizard.component.ts` (`/object_info` Server Catalog & installed UNET/CLIP/VAE/LoRA inspector + compatibility checklist), `template-card.component.ts` (`Mock Fixture` vs `Server Verified` trust badges, deep `COMFY_DYNAMICCOMBO_V3` & missing-model diagnostics, 1-click **▶ Smoke Test (4-step)** with inline archived media preview), `template-visual-builder.component.ts`, `template-workbench-helper.component.ts`.
  - `/taxonomies` (`pages/taxonomies/taxonomies.page.ts`) — Dynamic Taxonomy Manager (`shot-archetype`, `material-category`, `preset-category`, `lookbook-kind`).
- **Reel Factory Workspace (Layer B1 — Isolated):**
  - `/material-kits` (`pages/material-kits/material-kits.page.ts`) & `/reels` (`pages/reels/reels.page.ts`).
- **Film Studio Workspace (Layer B2):**
  - `/scene-boards` & `/scene-boards/:id` (`pages/scene-boards/`):
    - `scene-boards.page.ts` — Rich scene header (aspect, FPS, location/palette badges, linked sequence pills, `⬆ Import External Take`, `Cut Sequence from Scene ↗`, `Edit Scene` drawer).
    - `scene-lookbook-strip.component.ts` — Horizontal visual continuity cards with inline edit, `Pick Existing Asset`, and `Reuse from Another Scene`.
    - `scene-beat-composer.component.ts` — Collapsible inline Beat Bar (**auto-expanded when `clips.length === 0`**, **auto-collapsed when dailies exist**; summary keeps `Presets (N)` `sb-toggle-presets-btn` & `Expand Full Beat Sheet` `sb-expand-beats-btn`), Quick mode (`exp-*` inputs + `+10` auto-number toggle + live combined prompt preview), and Full Beat Sheet (script splitter, `+10` shot codes, per-beat multi-Lookbook & preset toggle chips).
    - `scene-import-take-modal.component.ts` — Uploads external image/video directly as an `OutputClip` take (`POST /api/scene-boards/{id}/import-take`).
    - `scene-take-board.component.ts` — Ascending natural `shotCode` story lanes (`Intl.Collator` numeric sort: `SC04_005` -> `SC04_010` -> `SC04_100`, `Unassigned Shot` last), live SignalR dashed rendering placeholder cards (`sb-rendering-card-<jobId>` with step % & ETA), aspect override + safe guides, `Click` + `Shift+Click` range selection, per-lane `Compare A/B` & `Approve Shot (N)` (shown when `>= 2` takes), and `keepalive: true` `PATCH` on `✓ Approve` so immediate navigation never aborts status updates.
    - `scene-bulk-toolbar.component.ts` — Sticky multi-select action bar (`Approve`, `Star`, `Auto-Number Shots (+10)`, `Compare A/B`, `Cut Sequence from Selected ↗`, `Archive`).
    - `scene-cut-sequence-drawer.component.ts` — Previews matched shots in ascending story order, pre-selects best take (`Approved` > `Starred` > latest), flags unapproved shots, and creates `/sequences/:id` in 1 click.
  - `/sequences` & `/sequences/:id` (`pages/sequences/`):
    - `sequence-program-monitor.component.ts` — Top-docked aspect-aware (`[data-aspect]`) monitor toggling between **Instant Rough Cut** (client-side continuous playback across mixed Stills `HoldDurationSec` timer + Video `TrimStartSec`..`TrimEndSec` with pre-warmed standby `<video>` buffer & SMPTE timecode) and **Assembled Animatic MP4** (`data-testid="seq-preview-video"` auto-shown when clean & `Ready`).
    - `sequence-magnetic-timeline.component.ts` — Proportional horizontal CDK drag-and-drop `V1` track (`data-testid="seq-pacing-bar"`), scrubbable timecode ruler & playhead, draggable left/right edge trim handles, and alternate-take count badge.
    - `sequence-clip-inspector.component.ts` — Right-hand contextual inspector (`Shot Code`, sibling **Alternate Takes** switcher with automatic `TrimOut` clamping when swapping in a shorter clip, visual trim range bar + numeric inputs / Still Hold slider, `Director Note`).
    - `sequences.page.ts` — Composes Program Monitor + Clip Inspector + `Magnetic Timeline | Storyboard Grid` toggle + `.OTIO (Absolute)` / `.OTIO (Relative)` / `.EDL (CMX 3600)` / `Shot-List JSON` exports + focus-safe NLE hotkeys (`Space`, `K`, `L`, `I`, `O`, `←/→`, `Ctrl+S`). Note: `seq-shot-video-<idx>` only mounts when `seq-preview-btn-<idx>` is explicitly active so `[data-testid^="seq-shot-"]` queries match only shot cards.

## Focus-Safe Keyboard Shortcut Matrix
All hotkeys ignore events originating inside `INPUT`, `TEXTAREA`, or `SELECT` (except `Ctrl/Cmd+S`).
- **`ClipTheatreComponent`:** `Space` Play/Pause, `j`/`→` Next, `k`/`←` Prev, `l` Cycle shuttle (`1×` -> `1.5×` -> `2×` -> `0.5×`), `Shift+←/→` Step `±1` frame (`1/fps`), `c` Open 2-up A/B Compare, `a` Approve, `s` Star, `p` Publish, `x` Archive, `i` Inbox, `z` Undo status, `r` Re-run seed, `f` Extract frame, `Ctrl/Cmd+S` Save metadata, `Esc` Close.
- **`ClipAbCompareComponent`:** `Space` Play/Pause both takes in lockstep, `1` Pick Take A, `2` Pick Take B, `Esc` Close.
- **`SequencesPage`:** `Space` Play/Pause Rough Cut, `k` Pause, `l` Cycle shuttle speed, `i` / `o` Mark Trim In / Out on selected video shot, `←/→` Select prev/next shot, `Ctrl/Cmd+S` Save timeline.

## Testing Suites & Verification Gates
### 1. .NET Tests (`dotnet test ComfyOrchestrator.slnx --nologo`)
- **UnitTests (`34/34` across 8 classes):** `ArchitectureBoundaryTests`, `AuditRegressionUnitTests`, `JobStateMachineTests`, `MigrationIntegrityTests`, `NleTimelineExporterTests`, `PersistenceSchemaTests`, `TaxonomyBaseFeederTests` (incl. `Legacy_Sqlite_Database_Upgrades_With_Zero_Row_Loss`), `TemplateBinderTests`.
- **IntegrationTests (`36/36` across 15 classes):** `ContractBaselineTests` (OpenAPI route baseline), `ComfyUiClientContractTests`, `ServerStatusIntegrationTests`, `OrchestratorPipelineTests`, `GalleryAndTriageIntegrationTests` (incl. `PATCH /api/clips/batch` & `POST /api/assets/{id}/capture-frame`), `MaterialKitIntegrationTests`, `ReelAssemblyIntegrationTests`, `ReelFactoryScaleIntegrationTests`, `SequenceAssemblyAndImageMediaTests`, `PresetsIntegrationTests`, `SceneBoardsIntegrationTests` (incl. multi-beat, multi-lookbook & `import-take`), `FilmSequenceIntegrationTests`, `AuditRegressionIntegrationTests`, `V12UxApiIntegrationTests` (incl. `server-catalog`, deep `COMFY_DYNAMICCOMBO_V3` check & `smoke-test`), `TaxonomyIntegrationTests`.
- **FFmpeg Subprocess Rule:** Always consume `StandardError.ReadToEndAsync()` / `StandardOutput.ReadToEndAsync()` concurrently **before** `await proc.WaitForExitAsync()`.

### 2. Angular Unit Tests (`npm --prefix web run test -- --watch=false`)
- **Vitest (`25/25` tests across 8 spec files):**
  - `app.spec.ts` (`2`), `shared/aspect-frame.utils.spec.ts` (`4`), `pages/library/template-binding.utils.spec.ts` (`4`), `pages/templates/template-discovery.utils.spec.ts` (`3`), `pages/templates/template-smart-paste.utils.spec.ts` (`5`), `pages/templates/template-ai-prompt.utils.spec.ts` (`3`), `pages/scene-boards/scene-take-board.component.spec.ts` (`2`), `pages/sequences/sequence-program-monitor.component.spec.ts` (`2`).

### 3. Playwright E2E (`npm --prefix web run e2e && npm --prefix web run e2e:clean`)
- **Config (`web/playwright.config.ts`):** `channel: 'chrome'`, `workers: 1`, ignores `live-smoke.spec.ts`, spawns isolated MockComfy (`:8191`), API (`:5081`, `Testing`), and Angular (`:4201`).
- **Active Suite (`30/30` tests across 19 spec files):**
  - Core, Library & Gallery: `m3-studio.spec.ts` (`3`), `m4-gallery.spec.ts` (`1`), `library-preview-capture.spec.ts` (`1`), `video-creation.spec.ts` (`1`), `dynamic-taxonomy.spec.ts` (`1`)
  - Reel Factory (Layer B1): `reel-factory.spec.ts` (`2`), `audit-reel-scope.spec.ts` (`4`)
  - Film Studio (Layer B2): `film-studio.spec.ts` (`1`), `audit-film-scope.spec.ts` (`4`), `film-queue-recovery-and-aspect.spec.ts` (`1`), `template-discovery-smoke.spec.ts` (`1`), `scene-beat-sheet-and-import.spec.ts` (`1`), `film-dailies-triage-ab.spec.ts` (`1`), `sequence-nle-workstation.spec.ts` (`1`)
  - Cross-Domain & UX Milestones: `audit-cross-domain-and-resilience.spec.ts` (`3`), `ux-milestone1.spec.ts` (`1`), `ux-milestone2.spec.ts` (`1`), `ux-milestone3.spec.ts` (`1`), `ux-v1.2-api.spec.ts` (`1`)
- **Disk Hygiene:** Always run `npm --prefix web run e2e:clean` after Playwright runs and verify `powershell -ExecutionPolicy Bypass -File scripts/check-clean.ps1` passes (`0` stray `.cjs`/`.mjs`/`.tmp`/`.orig`/`.db*` files or `.e2e-tmp`/`test-results` dirs).
