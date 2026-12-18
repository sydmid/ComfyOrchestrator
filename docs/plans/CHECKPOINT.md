# CHECKPOINT — Film Studio UX Elevation (`E1` → `E5`)

> **Master Plan:** [`docs/plans/FILM_STUDIO_UX_ELEVATION_PLAN.md`](./FILM_STUDIO_UX_ELEVATION_PLAN.md)
> **Project Baseline Tracker:** [`docs/plan/CHECKPOINT.md`](../plan/CHECKPOINT.md)

## Execution Phases

### Phase E1 — P0 Queue Resilience, Auto-Pause Recovery Banner & Aspect-Ratio Foundation (COMPLETED)
- [x] **E1.1** Tolerant `JobState` `ValueConverter` (`'Succeeded'` → `Completed`) + `StorageInitializer` startup normalization (verified 0 C# paths write `'Succeeded'` to `Jobs.State`)
- [x] **E1.2** Reset `GpuWorker._consecutiveFailures` on queue resume + structured `QueuePauseDetailsDto` + `POST /api/queue/retry-and-resume`
- [x] **E1.3** Add `SceneBoardId`, `LookbookSubjectId`, `ShotCode`, `PresetKeys` to `JobSummaryDto` & additive SignalR event fields + real step-based ETA calculation
- [x] **E1.4** Global `<app-queue-health-banner>` in `app.ts` + aspect-aware `[data-aspect]` tokens & safe guides across Scene Boards, Clip Picker & Gallery
- [x] **E1.5** Verification Gate PASSED: `.NET` (`34/34` Unit + `32/32` Integration), Angular (`lint`, `build`, `14/14` Vitest), Playwright (`film-queue-recovery-and-aspect.spec.ts` + `film-studio.spec.ts` `2/2` passed), `check-clean.ps1` PASSED
  - *Commit Summary:* `feat(queue,ux): resilient JobState converter, auto-pause recovery banner & aspect-aware framing (Phase E1)`

### Phase E2 — `/templates` Server Discovery Wizard, Deep `/object_info` Validator & Live Smoke Test (COMPLETED)
- [x] **E2.1** `GET /api/templates/server-catalog` (`/object_info` model & node family introspection + `__external-import` template filtering)
- [x] **E2.2** Deep `CheckServerAsync` (`IsMockTemplate`, required inputs, `COMFY_DYNAMICCOMBO_V3` shape check, `COMBO` model existence)
- [x] **E2.3** `POST /api/templates/{id}/smoke-test` (front-of-queue clamped low-step validation job without mutating saved template; ingests as `Archived` + `smoke-test` tag)
- [x] **E2.4** Angular `<app-template-discovery-wizard>`, Mock vs. Live trust badges & inline smoke-test preview on `TemplateCardComponent`
- [x] **E2.5** Verification Gate PASSED: `.NET` (`34/34` Unit + `33/33` Integration incl. `ContractBaselineTests`), Angular (`lint`, `build`, `17/17` Vitest), Playwright (`template-discovery-smoke.spec.ts` + `ux-v1.2-api.spec.ts` `2/2` passed), `check-clean.ps1` PASSED
  - *Commit Summary:* `feat(templates): ComfyUI /object_info discovery wizard, deep V3 combo validator & 1-click smoke test (Phase E2)`

### Phase E3 — `/scene-boards` Shot-First Storyboard, Beat-Sheet Composer, Live Placeholders & External Take Import (COMPLETED)
- [x] **E3.1** Additive migration `AddMultiLookbookBindings` (`LookbookSubjectIdsJson` on `Job` & `OutputClip`, verified zero-row-loss legacy SQLite upgrade)
- [x] **E3.2** Extend `POST /api/scene-boards/{id}/enqueue-exploration` for `Beats[]` + `AutoIncrementShotCodes` (`+10` step) & multi-lookbook anchors
- [x] **E3.3** `POST /api/scene-boards/{id}/import-take` (FFprobe + poster extraction + hidden `__external-import` provenance)
- [x] **E3.4** Angular `<app-scene-beat-composer>` (auto-expanded when empty, auto-collapsed with dailies), `<app-scene-import-take-modal>`, ascending natural `shotCode` lanes & live SignalR rendering placeholder cards
- [x] **E3.5** Verification Gate PASSED: `.NET` (`34/34` Unit + `34/34` Integration incl. `SceneBoardsIntegrationTests` & `ContractBaselineTests`), Angular (`lint`, `build`, `18/18` Vitest), Playwright (`scene-beat-sheet-and-import.spec.ts`, `film-studio.spec.ts`, `audit-film-scope.spec.ts` `6/6` passed), `check-clean.ps1` PASSED
  - *Commit Summary:* `feat(scene-boards): shot-first beat sheet, multi-lookbook anchors, story-order lanes & external take import (Phase E3)`

### Phase E4 — Fast Dailies Triage, Bulk Actions & Frame.io Lightbox with 2-Up A/B Compare (COMPLETED)
- [x] **E4.1** `PATCH /api/clips/batch` (+ delegated `POST /api/clips/bulk`) supporting bulk status, scene binding & caller-order-preserving sequential `ShotCode` auto-numbering
- [x] **E4.2** Angular `<app-scene-bulk-toolbar>` + multi-select (`Click`, `Shift+Click` range select, `Select All`) + per-lane `Approve All in Shot` & `Compare A/B`
- [x] **E4.3** Upgraded `ClipTheatreComponent` with shuttle speed bar (`l` cycle, `0.5×`/`1×`/`2×`), frame-accurate step (`Shift+←/→`), sibling version strip & `<app-clip-ab-compare>` 2-up lockstep compare
- [x] **E4.4** Smart `<app-scene-cut-sequence-drawer>` previewing ascending shots, pre-selecting best take (`Approved` > `Starred` > latest) & flagging unapproved shots before 1-click Rough Cut creation
- [x] **E4.5** Verification Gate PASSED: `.NET` (`34/34` Unit + `35/35` Integration incl. `GalleryAndTriageIntegrationTests` & `ContractBaselineTests`), Angular (`lint`, `build`, `18/18` Vitest), Playwright (`film-dailies-triage-ab.spec.ts` + `audit-film-scope.spec.ts` `5/5` passed), `check-clean.ps1` PASSED
  - *Commit Summary:* `feat(triage): batch clip patch API, sticky bulk dailies toolbar, 2-up A/B compare & smart cut-sequence drawer (Phase E4)`

### Phase E5 — `/sequences` Resolve-Style Rough-Cut Workstation (COMPLETED)
- [x] **E5.1** `<app-sequence-program-monitor>` (double-buffered instant client-side Rough-Cut playback across mixed Stills `HoldDurationSec` + Video `TrimIn`..`TrimOut`, SMPTE timecode, Assembled MP4 toggle + safe guides)
- [x] **E5.2** `<app-sequence-magnetic-timeline>` (proportional CDK horizontal drag-and-drop `V1` track, visual left/right trim handles, scrubbable playhead ruler, alternate-take version badge)
- [x] **E5.3** `<app-sequence-clip-inspector>` (contextual right-hand inspector for `ShotCode`, visual trim range + inputs, `I`/`O` markers, `DirectorNote`, sibling take switcher with `TrimOut` auto-clamping)
- [x] **E5.4** Aspect-aware Storyboard Grid View toggle + global focus-safe NLE hotkey dispatcher (`Space`, `K`, `L`, `I`, `O`, `←/→`, `Ctrl+S`)
- [x] **E5.5** Final Full-Suite Regression Gate PASSED:
  - `.NET` Solution (`dotnet test ComfyOrchestrator.slnx`): **`34/34` Unit** + **`35/35` Integration** (`69/69` total, incl. `ContractBaselineTests` & legacy SQLite zero-row-loss upgrade)
  - Angular (`npm --prefix web run lint && build && test`): `0` lint/build errors, **`20/20` Vitest** unit tests (`7` spec files)
  - Playwright Full E2E (`npm --prefix web run e2e && e2e:clean`): **`29/29` E2E tests PASSED** across all `18` deterministic suites (`9:16` vertical + `2.39:1` scope Film Studio, Core Studio, Gallery, Dynamic Taxonomies, UX Milestones 1–3, and Layer B1 Reel Factory)
  - Workspace Hygiene (`scripts/check-clean.ps1`): **PASSED**
  - *Commit Summary:* `feat(sequences): Resolve-style NLE program monitor, CDK magnetic timeline, clip inspector & storyboard view (Phase E5)`
