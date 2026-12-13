# CHECKPOINT — Multi-Domain Film Pre-Viz Studio

> **Plan Document:** [`PLAN.md`](./PLAN.md)  
> **Execution Rule:** Update this file after every milestone passes the full verification gate (`dotnet test`, `npm --prefix web run lint/build/e2e`, `e2e:clean`, `check-clean.ps1`).

---

## Stage & Milestone Tracker

- [x] **Stage 1 — Read-Only Audit & Architecture Plan** (`2026-12-13`)
  - Created [`PLAN.md`](./PLAN.md) and [`CHECKPOINT.md`](./CHECKPOINT.md).
  - Baseline check: `UnitTests` **9/9 Passed**; `IntegrationTests` **6/16 Passed, 10/16 Failed** (workstation missing `ffmpeg`/`ffprobe` on `PATH` / `tools/ffmpeg/`); `npm`/`Node.js` also not currently installed on Windows `PATH` (`web/node_modules` absent).
  - **Status:** Paused at Stage 1 Decision Gate (`D1–D5`), awaiting `APPROVE`.
- [x] **M1 — Shared Media Foundation & Sequence Assembly Extraction** (`2026-12-13`)
  - Migration: `AddOutputClipMediaType` (`OutputClips.MediaType`, `OutputClips.MimeType`).
  - Backend: Extracted `Features/SequenceAssembly/SequenceAssemblerService.cs` (`9:16`, `16:9`, `2.39:1`, `1.85:1`, `FillCrop`/`FitLetterbox`, mixed still-image holds, Windows-safe `drawtext` burn-in slate), refactored `ReelAssemblerService.cs`, added T2I image ingestion in `IngestPipeline.cs`, `GET /api/clips/{id}/media`, `POST /api/clips/{id}/promote-asset`, and `MockSaveImage` support in `MockComfy`.
  - Frontend: Added `MediaType` filter, `9:16`/`Auto`/`16:9` aspect toggle, native `<img>` rendering + "Promote to I2V Asset" in `GalleryPage`; fixed pre-existing `compose.page.ts` single-job feedback navigation race, `m3-studio.spec.ts` zoneless click assertion, and `reels.page.ts` `clipUpscaled$` edit-overwrite race.
  - Gate: UnitTests **9/9**, IntegrationTests **18/18**, Angular `lint` & `build` **PASSED**, Playwright E2E **7/7**, `e2e:clean` + `check-clean.ps1` **PASSED**.
- [x] **M2 — Data-Driven Cinematography `PresetPacks` Slice** (`2026-12-13`)
  - Migration: `AddPromptPresets` (`PromptPresets` table + nullable `PresetKeysJson`/`CameraMetaJson` on `Jobs` and `OutputClips`).
  - Backend: `Features/Presets/BuiltInFilmPresets.cs` (17 built-in framing/camera/lighting presets seeded idempotently in `StorageInitializer`) + `PresetEndpoints.cs` (`/api/presets`, CRUD, `/export`, `/import`), plus metadata propagation through `Batches`/`Jobs`/`IngestPipeline`/`Clips`.
  - Frontend: Collapsible Cinematography Preset Bar in `ComposePage` with multi-category Cartesian prompt expansion and inline custom preset creation.
  - Gate: UnitTests **9/9**, IntegrationTests **19/19**, Angular `lint` & `build` **PASSED**, Playwright E2E **7/7**, `e2e:clean` + `check-clean.ps1` **PASSED**.
- [x] **M3 — Sibling `SceneBoards` & `LookbookSubjects` Slice** (`2026-12-13`)
  - Migration: `AddSceneBoardsAndLookbooks` (`SceneBoards`, `LookbookSubjects`, plus nullable `SceneBoardId`/`LookbookSubjectId`/`ShotCode` on `Assets`, `Jobs`, `OutputClips`).
  - Backend: `Features/SceneBoards/SceneBoardEndpoints.cs` (`/api/scene-boards`, Lookbook CRUD, `enqueue-exploration` with Lookbook primary-reference auto-binding) + `IngestPipeline`/`Clips`/`Assets` provenance & filtering.
  - Frontend: Added `/scene-boards` (`SceneBoardsPage`), D1 grouped top-nav dividers (`Core | Reel Factory | Film Studio`), and SceneBoard filtering/tagging in `GalleryPage`.
  - Gate: UnitTests **9/9**, IntegrationTests **20/20**, Angular `lint` & `build` **PASSED**, Playwright E2E **7/7**, `e2e:clean` + `check-clean.ps1` **PASSED**.
- [x] **M4 — Sibling `FilmSequences` (Animatics) & NLE Export Slice** (`2026-12-13`)
  - Migration: `AddFilmSequences` (`FilmSequences`, `FilmSequenceShots`).
  - Backend: `Features/FilmSequences/FilmSequenceEndpoints.cs` (`/api/film-sequences`, selective `upscale-shots`, `SequenceAssemblerService` `-an` assembly, `.otio`, `.edl`, shot-list `.json`), `NleTimelineExporter.cs`, SignalR `FilmSequenceAssembled` / `FilmSequenceAssemblyFailed`.
  - Frontend: Added `/sequences` (`SequencesPage`) timeline strip, aspect/scale/burn-in/upscale controls, MP4 preview, and NLE export links.
  - Gate: UnitTests **11/11**, IntegrationTests **21/21**, Angular `lint` & `build` **PASSED**, Playwright E2E **7/7**, `e2e:clean` + `check-clean.ps1` **PASSED**.
- [x] **M5 — Full Regression, Playwright E2E Suite & Project Skill Sync** (`2026-12-13`)
  - Playwright E2E: Added `web/e2e/film-studio.spec.ts` covering Cinematography Preset sweep, T2I still ingestion + Gallery aspect/image triage + asset promotion, `SceneBoard` + `LookbookSubject` I2V reference auto-binding, and `FilmSequence` (`2.39:1` + burn-in slate) assembly + `.otio`/`.edl` NLE exports.
  - Skill Docs: Updated `.agents/skills/comfy-orchestrator/references/backend-architecture-and-data.md` and `frontend-and-testing-runbook.md`.
  - Final Gate: UnitTests **11/11**, IntegrationTests **21/21**, Angular `lint` & `build` **PASSED**, Playwright E2E **8/8**, `e2e:clean` + `check-clean.ps1` **PASSED**.
