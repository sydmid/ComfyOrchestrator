# Multi-Domain Film Pre-Viz Studio — Architecture & Implementation Plan

> **Execution Model:** Two-phase, milestone-gated delivery (`M1` → `M5`).  
> **Stage 1 Status:** Audit & Planning complete (codebase untouched). **Implementation begins only after explicit `APPROVE`.**

---

## 0. Baseline Audit Findings (Verified Against Live Repo)

- **Stack & Patterns Verified:** `.NET 10` Minimal APIs (`Features/*` Vertical Slices) + `EF Core 10` (`SQLite WAL`) + `SignalR` (`/hubs/studio`) + `Angular 21` (Standalone + Signals + `OnPush`) + `FFmpeg`/`FFprobe` (`FfmpegMediaTool`) + `MockComfy` (`:8189`).
- **Baseline Test Execution (`dotnet test ComfyOrchestrator.slnx --nologo`):**
  - `ComfyOrchestrator.UnitTests`: **9/9 Passed** (7s).
  - `ComfyOrchestrator.IntegrationTests`: **6/16 Passed, 10/16 Failed** — all 10 failures are `Win32Exception: The system cannot find the file specified` when starting `ffmpeg`, because `ffmpeg`/`ffprobe` are not currently installed on `PATH` or under `tools/ffmpeg/` on this workstation.
  - `npm --prefix web run lint`: `npm` / `Node.js` is not currently on the Windows shell `PATH` and `web/node_modules` is absent on this workstation.
- **Environment Prerequisite for Stage 2 Verification Gates:** Before running the full `M1`–`M5` verification gates (`dotnet test`, `npm --prefix web run lint/build/e2e`), ensure `ffmpeg.exe`/`ffprobe.exe` (on `PATH` or in `tools/ffmpeg/`), `Node.js 22+` / `npm`, `web/node_modules`, and Google Chrome (`channel: 'chrome'`) are available in the execution environment.

---

## 1. Non-Negotiable Isolation & Coexistence Strategy

| Layer | Ownership | Rule |
|---|---|---|
| **Layer A (Shared Core)** | `GpuWorker`, `IComfyUiClient`, `MockComfy`, `TemplateBinder`, `IngestPipeline`, `AssetService`, `BatchMatrixExpander`, `FfmpegMediaTool`, `SequenceAssemblerService` *(extracted)*, `StudioHub`, `/compose`, `/queue`, `/gallery`, `/library`, `/templates` | Upgraded **only via additive/backward-compatible contracts** (nullable columns, safe defaults, preserved endpoints & CSS test hooks). |
| **Layer B1 (Interior-Design Reels)** | `MaterialKit`, `MaterialCategory`, `ShotArchetype` (`1..12`), `ArchetypePromptLibrary`, `ReelRecipeCatalog`, `ReelDraft`, `ReelSlot`, `ReelAssemblerService`, `ReelCueSheetGenerator`, `/api/material-kits/*`, `/api/reels/*`, `/material-kits`, `/reels` | **100% preserved.** No renames, no enum renumbering, no response-shape changes, no `1080×1920` silent default changes, no cue-sheet regressions. |
| **Layer B2 (Film Pre-Viz Studio)** | `Features/Presets/*`, `Features/SceneBoards/*`, `Features/FilmSequences/*`, `NleTimelineExporter`, `/presets` (or embedded in `/compose`), `/scene-boards`, `/sequences` | Built as **clean sibling slices** + standalone lazy-loaded Angular routes. Never crammed into `MaterialKit` or 6-slot `ReelDraft`/`ReelSlot`. |

---

## 2. Additive EF Core Schema & Migration Plan

All migrations will be generated exclusively via:
```powershell
dotnet tool run dotnet-ef migrations add <MigrationName> --project src/ComfyOrchestrator.Api --output-dir Infrastructure/Persistence/Migrations
```

| Milestone | Migration Name | Table Changes (All Additive / Nullable or Safe-Defaulted) |
|---|---|---|
| **M1** | `AddOutputClipMediaType` | `OutputClips`: add `MediaType` (`string`, default `"Video"`), `MimeType` (`string`, default `"video/mp4"`). Existing rows remain `"Video"` / `"video/mp4"`. |
| **M2** | `AddPromptPresets` | New table `PromptPresets` (`Id`, `ProjectId?`, `PackKey`, `Category` [`Framing` \| `CameraMove` \| `LightingStock` \| `Custom`], `Key` UQ with `Category`, `Label`, `PromptFragment`, `CameraMetaJson?`, `IsBuiltIn`, `SortOrder`, `CreatedAt`).<br>`Jobs` & `OutputClips`: add nullable `PresetKeysJson?`, `CameraMetaJson?`. |
| **M3** | `AddSceneBoardsAndLookbooks` | New tables:<br>• `SceneBoards` (`Id`, `ProjectId`, `Title`, `SceneNumber`, `Slug` UQ, `Synopsis?`, `LocationNotes?`, `TimeOfDay?`, `MoodPaletteNotes?`, `DefaultOutputProfile` [default `"16:9"`], `TargetFps` [default `24.0`], `CreatedAt`, `UpdatedAt`).<br>• `LookbookSubjects` (`Id`, `ProjectId`, `SceneBoardId?`, `Kind` [`Character` \| `Location` \| `Prop` \| `LightingRig`], `Name`, `Slug`, `PromptAnchorText`, `Notes?`, `PrimaryReferenceAssetId?`, `CreatedAt`, `UpdatedAt`).<br>`Assets`, `Jobs`, `OutputClips`: add nullable `SceneBoardId?`, `LookbookSubjectId?`, `ShotCode?`. |
| **M4** | `AddFilmSequences` | New tables:<br>• `FilmSequences` (`Id`, `ProjectId`, `SceneBoardId?`, `Title`, `OutputProfile` [default `"16:9"`], `ScaleMode` [default `"FitLetterbox"`], `TargetFps` [default `24.0`], `BurnInSlate` [default `true`], `PreferUpscaled` [default `true`], `Status` [`Draft` \| `Assembling` \| `Ready` \| `Failed`], `OutputMp4Path?`, `ActualDurationSec?`, `ErrorMessage?`, `CreatedAt`, `UpdatedAt`).<br>• `FilmSequenceShots` (`Id`, `FilmSequenceId` Cascade, `OrderIndex`, `OutputClipId` Restrict, `ShotCode?`, `DirectorNote?`, `TrimStartSec`, `TrimEndSec`, `HoldDurationSec` [used when shot clip is `Image`], `CreatedAt`). |
| **M5** | *(none)* | Verification, Playwright E2E, and skill documentation sync only. |

---

## 3. API Endpoints & Angular Navigation Plan

### New / Extended Backend Endpoints

| Milestone | Route Group / Endpoint | Purpose |
|---|---|---|
| **M1** | `GET /api/clips/{id}/media` *(+ updated MIME on `/video`)*<br>`GET /api/clips?mediaType=...&sceneBoardId=...`<br>`POST /api/clips/{id}/promote-asset` | Serves accurate `image/*` or `video/mp4` MIME with Range support; filters clips by `mediaType`; promotes T2I still `OutputClip` into reusable `Asset` for I2V. |
| **M2** | `GET /api/presets`, `POST /api/presets`, `PUT /api/presets/{id}`, `DELETE /api/presets/{id}`<br>`POST /api/presets/import`, `GET /api/presets/export` | CRUD & JSON pack import/export for data-driven film framing, camera-move, and lighting/stock presets. Seeded idempotently at startup (`StorageInitializer` or `PresetSeeder`). |
| **M3** | `GET/POST /api/scene-boards`, `GET/PUT/DELETE /api/scene-boards/{id}`<br>`POST /api/scene-boards/{id}/lookbooks`, `PUT/DELETE /api/scene-boards/lookbooks/{subjectId}`<br>`POST /api/scene-boards/{id}/enqueue-exploration` | Manages `SceneBoard`s, `LookbookSubject`s, mood-board clips/assets, and batch/single shot exploration with Lookbook primary-reference auto-binding for I2V/R2V templates. |
| **M4** | `GET/POST /api/film-sequences`, `GET/PUT/DELETE /api/film-sequences/{id}`<br>`POST /api/film-sequences/{id}/upscale-shots`<br>`POST /api/film-sequences/{id}/assemble`<br>`GET /api/film-sequences/{id}/video`<br>`GET /api/film-sequences/{id}/export.otio`<br>`GET /api/film-sequences/{id}/export.edl`<br>`GET /api/film-sequences/{id}/export-shotlist.json` | Arbitrary-length animatic timeline management, selective upscaling (reusing `Job.SourceClipIdForUpscale`), FFmpeg assembly via `SequenceAssemblerService`, and NLE exports (OpenTimelineIO `.otio`, CMX 3600 `.edl`, Shot-List JSON).<br>SignalR events: `FilmSequenceAssembled`, `FilmSequenceAssemblyFailed`. |

### Angular 21 Routes & Top Navigation (`web/src/app/app.ts` + `app.routes.ts`)

Top navigation keeps every existing link intact and clearly groups the two verticals alongside the shared core:
- **Shared Core:** `Compose` (`/compose`) · `Queue` (`/queue`) · `Gallery` (`/gallery`) · `Library` (`/library`) · `Templates` (`/templates`)
- **Reel Factory (Layer B1):** `Material Kits` (`/material-kits`) · `Reels` (`/reels`, `/reels/:id`)
- **Film Studio (Layer B2):** `Scene Boards` (`/scene-boards`, `/scene-boards/:id`) · `Sequences` (`/sequences`, `/sequences/:id`)

*(Exact grouping style governed by Decision **D1** below.)*

---

## 4. Milestone Breakdown & Acceptance Criteria

### M1 — Shared Media Foundation & Sequence Assembly Extraction
- **Backend:**
  - Add `MediaType` + `MimeType` to `OutputClip` via `AddOutputClipMediaType` migration; update `IngestPipeline.IngestJobRunAsync` to detect image extensions (`.png`, `.jpg`, `.jpeg`, `.webp`), extract thumbnail via `ExtractImageThumbAsync`, and store `DurationMs = 0`, `MediaType = MediaType.Image`, `MimeType = image/*`.
  - Update `ClipEndpoints` (`ToDto` includes `mediaType`, `mimeType`, `mediaUrl`; `/api/clips/{id}/video` and `/api/clips/{id}/media` serve accurate MIME; add `mediaType` filter on `GET /api/clips` and `POST /api/clips/{id}/promote-asset`).
  - Update `MockComfy` (`MockComfyWorker.cs` + `Program.cs` + `Fixtures/sample.png`) so workflows with `MockSaveImage` or `[[mock:image]]` emit `images` output and serve PNG bytes from `/view` (preserving all video tests).
  - Extract `Features/SequenceAssembly/SequenceAssemblerService.cs` supporting:
    - Profiles: `9:16` (`1080×1920 @ 30fps`), `16:9` (`1920×1080 @ 24fps`), `2.39:1` (`1920×804 @ 24fps`), `1.85:1` (`1920×1038 @ 24fps`).
    - `ScaleMode`: `FillCrop` vs `FitLetterbox` (with black pillarbox/letterbox padding, `setsar=1`).
    - Still-image shot holds (`Image` clips converted into `HoldDurationSec` segments via `-loop 1 -t ...` or `loop` filter).
    - Optional Windows-safe `BurnInSlate` (`drawtext` with resolved & escaped font path `C\:/Windows/Fonts/consola.ttf` / `arial.ttf` fallback, rendering shot label, seed, and running timecode).
  - Refactor `ReelAssemblerService` to delegate to `SequenceAssemblerService` with `9:16`, `1080×1920`, `30fps`, `FillCrop`, `BurnInSlate = false`, `StripAudio = true`.
- **Frontend:**
  - Update `OutputClip` in `models.ts` + `studio-api.service.ts` (`mediaType`, `mimeType`, `mediaUrl`, `promoteClipToAsset`).
  - Update `GalleryPage`: add `MediaType` filter, aspect-ratio toggle (`9:16` default for B1 compatibility / `Auto` / `16:9`), render `<img>` when `clip.mediaType === 'Image'` (preserving `.video-wrap` click handler and `<video>` for video clips), and add a "Promote to I2V Asset" button for image clips in Theatre.
- **Tests:**
  - Unit & integration tests for `SequenceAssemblerService` (`16:9` 24fps, `2.39:1` 24fps `FitLetterbox`, Windows `drawtext` burn-in slate, still-image hold, and T2I image ingestion/serving) + verify existing `ReelAssemblyIntegrationTests` pass untouched.

### M2 — Data-Driven Cinematography `PresetPacks` Slice
- **Backend:**
  - `Features/Presets/PresetEndpoints.cs` + `PresetSeeder.cs` + `AddPromptPresets` migration.
  - Seed built-in packs: Framing (`Establishing Wide`, `Anamorphic Close-Up`, `Over-the-Shoulder`, `Dutch Angle`, `Prop Insert Macro`, `VFX Clean Plate`), Camera Moves (`Locked-Off Tripod`, `Slow Dolly Push-In`, `Steadicam Lateral Track`, `Handheld Cinema Verite`, `Crane Rise`, `Rack Focus`), Lighting/Stock (`Chiaroscuro Low-Key`, `Golden Hour Backlit Haze`, `Practical Tungsten + Cyan Fill`, `Sodium-Vapor Night`, `35mm Kodak Vision3 500T`).
  - Extend `BatchMatrixExpander` / `BatchEndpoints` / `JobEndpoints` with optional `PresetKeysJson?` & `CameraMetaJson?` (and optional `axes.presetFragments` or UI expansion into `axes.prompt` in `/compose`).
- **Frontend:**
  - Add collapsible **Cinematography Preset Bar** in `ComposePage` (`/compose`) allowing multi-select of Framing / Camera / Lighting chips to either append into the active prompt (Single mode) or generate Cartesian prompt combinations (Batch mode), plus a lightweight Preset Pack manager modal (add custom preset, import/export JSON).
- **Tests:**
  - Unit tests for preset CRUD/seeding & prompt composition + integration test for preset-tagged batch creation and `OutputClip` metadata propagation.

### M3 — Sibling `SceneBoards` & `LookbookSubjects` Slice
- **Backend:**
  - `Features/SceneBoards/SceneBoardEndpoints.cs` + `AddSceneBoardsAndLookbooks` migration.
  - Propagate `SceneBoardId?`, `LookbookSubjectId?`, and `ShotCode?` through `Job` → `IngestPipeline` → `OutputClip`, and add `sceneBoardId` filter to `GET /api/clips` + `GET /api/assets`.
  - Support `POST /api/scene-boards/{id}/enqueue-exploration` allowing multi-shot / lookbook reference auto-binding (`PrimaryReferenceAssetId` -> `start_image` / `reference_image` binding) without touching `MaterialKitEndpoints`.
- **Frontend:**
  - Add `web/src/app/pages/scene-boards/scene-boards.page.ts` (`/scene-boards`, `/scene-boards/:id`): Scene Board CRUD, Lookbook subject cards (Character/Location/Prop/LightingRig with reference image upload & anchor prompt), Mood Board clip/still grid filtered to the scene, and "Explore Shots" launcher (queued via active T2I/T2V/I2V template + presets).
  - Add optional `SceneBoard` filter & Theatre tagging selector in `GalleryPage` alongside Material Kit tagging (non-intrusive).
- **Tests:**
  - Integration tests for `SceneBoard` + `LookbookSubject` CRUD, Lookbook primary reference auto-binding into I2V jobs, and `SceneBoardId`/`ShotCode` provenance propagation onto ingested `OutputClip`s.

### M4 — Sibling `FilmSequences` (Animatics) & NLE Export Slice
- **Backend:**
  - `Features/FilmSequences/FilmSequenceEndpoints.cs` + `NleTimelineExporter.cs` + `AddFilmSequences` migration.
  - Endpoints for arbitrary-length shot lists (video clips + still image holds), selective upscaling (`POST /api/film-sequences/{id}/upscale-shots` reusing `Job.SourceClipIdForUpscale`), assembly (`SequenceAssemblerService`), MP4 Range streaming, and NLE exports:
    - `.otio`: valid OpenTimelineIO JSON (`Timeline.1`, `Track.1`, `Clip.1` with `RationalTime` at `24` or `30` rate and `ExternalReference` media URIs).
    - `.edl`: valid CMX 3600 EDL with 001..999 event numbers, `V C`, `HH:MM:SS:FF` source/record timecodes, and `* FROM CLIP NAME:` / `* COMMENT:` comments.
    - `export-shotlist.json`: structured production shot list (shot code, prompt, seed, trim, upscale status, file path, director notes).
  - SignalR events (`FilmSequenceAssembled`, `FilmSequenceAssemblyFailed`) in `StudioHub.cs` + `StudioRealtimeService`.
- **Frontend:**
  - Add `web/src/app/pages/sequences/sequences.page.ts` (`/sequences`, `/sequences/:id`): sequence list, timeline shot strip (reorder, add from Scene Board / Gallery, delete shot, edit `ShotCode`, `DirectorNote`, `TrimStart`/`TrimEnd` or still `HoldDurationSec`), output profile selector (`16:9`, `2.39:1`, `1.85:1`, `9:16`), `ScaleMode` (`FitLetterbox`/`FillCrop`), `BurnInSlate` checkbox, `PreferUpscaled` checkbox, selective upscale trigger, MP4 preview player, and `.otio` / `.edl` / `.json` download links.
- **Tests:**
  - Unit tests for `NleTimelineExporter` (`.otio` `RationalTime` math & CMX 3600 timecode formatting) + integration tests for multi-shot `16:9` / `2.39:1` animatic assembly (including mixed video + still image hold + burn-in slate), selective upscaling, and `.otio`/`.edl` download endpoints.

### M5 — Full Regression, Playwright E2E Suite & Project Skill Sync
- **Tests:**
  - Add `web/e2e/film-studio.spec.ts` covering: T2I still + video Gallery triage (`Auto`/`16:9` aspect toggle) → Cinematography Preset sweep in `/compose` → `SceneBoard` & `LookbookSubject` creation → `FilmSequence` (`2.39:1` + burn-in slate) assembly → `.otio` & `.edl` downloads.
  - Confirm all existing specs (`m3-studio.spec.ts`, `m4-gallery.spec.ts`, `video-creation.spec.ts`, `reel-factory.spec.ts`) and all `.NET` tests pass 100%.
- **Docs:**
  - Update `.agents/skills/comfy-orchestrator/SKILL.md` and `.agents/skills/comfy-orchestrator/references/*.md` with verified Layer B2 slices, migrations, and routes.

---

## 5. Decision Checklist (`D1–D5`) — Confirm Before `APPROVE`

| ID | Decision Topic | Options | Recommended Default |
|---|---|---|---|
| **D1** | **Top Navigation Organization** | **A.** Keep flat pill bar grouped visually with subtle vertical dividers (`Core \| Reel Factory \| Film Studio`)<br>**B.** Domain mode switcher dropdown (`All` / `Reel Factory` / `Film Studio`) | **Option A** — zero extra clicks, preserves every existing E2E nav locator, and clearly separates Layer B1 (`Material Kits`, `Reels`) from Layer B2 (`Scene Boards`, `Sequences`). |
| **D2** | **Film Sequence Audio Handling** | **A.** Silent-first (`-an`) by default for animatics (matching ComfyUI video workflows cleanly), with optional `KeepClipAudio` flag if a source clip has audio<br>**B.** Always strip audio (`-an`) | **Option A (Silent `-an` default)** — ComfyUI outputs rarely have production audio, and `-an` guarantees `concat` never fails when mixing silent T2I holds / silent clips with clips that happen to have a dummy audio track. |
| **D3** | **`.otio` Media URI Format** | **A.** Absolute `file:///C:/...` URI pointing to the active clip file (`UpscaledFilePath` if ready & preferred, else `StoragePath`)<br>**B.** Relative path (`../../clips/...`) | **Option A (Absolute `file:///`)** — DaVinci Resolve and Premiere Pro OpenTimelineIO importers resolve `file:///` URIs immediately without manual relink prompts; also support optional `?uriMode=relative` query parameter for portable folder handoff. |
| **D4** | **FFmpeg `drawtext` Burn-In Font Fallback** | **A.** Auto-resolve `consola.ttf` → `arial.ttf` → Linux `DejaVuSans.ttf`, and if no font file exists on host, skip `drawtext` with a logged warning rather than failing assembly<br>**B.** Fail assembly if no TTF font is found | **Option A (Auto-resolve + graceful fallback)** — guarantees burn-in works cleanly on Windows 10/11 (`C\:/Windows/Fonts/consola.ttf`) without breaking headless/minimal Linux containers. |
| **D5** | **Cinematography Preset Pack Storage & Seed Format** | **A.** SQLite `PromptPresets` table seeded idempotently from an embedded C# catalog (`BuiltInFilmPresets.cs`) + user CRUD & JSON import/export<br>**B.** Static JSON file on disk only | **Option A (DB-seeded + JSON import/export)** — supports live editing in UI, user custom packs, and keeps everything transactional in `studio.db` alongside templates and scene boards. |

---

## 6. Hard Stop

**STAGE 1 COMPLETE.** Awaiting user `APPROVE` (and any `D1–D5` overrides) before writing any application code, migrations, or tests.
