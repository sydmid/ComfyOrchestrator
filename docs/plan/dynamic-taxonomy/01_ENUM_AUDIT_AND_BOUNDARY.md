# 01 — Full 16-Enum Audit & Architectural Boundary

> **Scope:** Forensic read-only audit of all 16 enums in `src/ComfyOrchestrator.Domain/Enums/DomainEnums.cs` across `src/`, `tests/`, and `web/src/`.  
> **Guiding Principle:** Avoid the *Inner-Platform Anti-Pattern*. Engine invariants, state machines, and ComfyUI/FFmpeg protocol contracts stay strictly typed as C# `enum`s; creative/domain taxonomies that users extend across **Layer B1 (Reel Factory)**, **Layer B2 (Film Studio)**, and future video flows move to DB-backed taxonomies.

---

## Summary Split

| Classification | Count | Enums |
|---|---:|---|
| **Keep as C# Enum (Engine / State-Machine / Protocol)** | **10** | `MediaType`, `AssetOrigin`, `JobState`, `FailureKind`, `JobRunState`, `ServerConnectionState`, `ReelDraftStatus`, `ClipUpscaleStatus`, `FilmSequenceStatus`, `SequenceScaleMode` |
| **Borderline → Keep as C# Enum** | **2** | `TemplateKind`, `ClipStatus` |
| **Convert to DB-Backed Taxonomy** | **4** | `ShotArchetype`, `MaterialCategory`, `PresetCategory`, `LookbookKind` |

*(Plus `ReelRecipe` in `ReelRecipeCatalog.cs` — evaluated in `02_TAXONOMY_ARCHITECTURE_AND_FEEDER.md` as a companion catalog for `ShotArchetype`.)*

---

## Complete 16-Enum Forensic Table

All 16 enums are currently configured in `src/ComfyOrchestrator.Infrastructure/Persistence/Configurations/*.cs` with `.HasConversion<string>()` (or `.HasConversion<string?>()`), meaning **every enum column in SQLite is already stored as `TEXT`** (never `INTEGER`).

| # | Enum | SQLite Storage | Key Codebase Usages (Observed) | Verdict | Rationale |
|---|---|---|---|---|---|
| 1 | `MediaType` (`Image, Video, Audio`) | `TEXT` (`Assets`, `OutputClips`) | `MediaTypeDetector.cs`, `IngestPipeline.cs` (16 refs), `SequenceAssemblerService.cs`, `NleTimelineExporter.cs`, `FilmSequenceService.cs`, `MaterialKitService.cs` (I2V image filter), `SceneBoardService.cs`, Angular `models.ts` / `sequences.page.ts` | **KEEP (C#)** | Core media pipeline invariant. Determines `ffprobe`/`ffmpeg` probing, poster extraction, HTML `<video>` vs `<img>` rendering, and NLE export tracks. |
| 2 | `AssetOrigin` (`Upload, ExtractedFromClip, Generated`) | `TEXT` (`Assets`) | `AssetService.cs`, `ClipService.cs`, `FilmSequenceService.cs`, `ReelService.cs` | **KEEP (C#)** | Internal provenance audit flag set by ingestion/extraction services. No user-extensible creative meaning. |
| 3 | `JobState` (`Pending..Cancelled`) | `TEXT` (`Jobs`) | `JobStateMachine.cs` (20 refs — `Allowed` transition graph, `IsActiveState`, `IsTerminal`), `GpuWorker.cs` (45 refs), `BatchService.cs`, `JobService.cs`, `QueueService.cs` | **KEEP (C#)** | Core depth-1 GPU queue state machine. Hardcoded transition invariants and active-job claim queries depend on compile-time safety. |
| 4 | `FailureKind` (`Validation..Unknown`) | `TEXT` (`Jobs`) | `JobStateMachine.cs`, `GpuWorker.cs` (14 refs — OOM `/free` + retry vs `Validation` no-retry), `QueueService.cs`, `JobService.cs`, `queue.page.ts` | **KEEP (C#)** | Protocol-level retry policy switch (`Oom` triggers `POST /free` and `MaxOomRetries`; `Validation` halts immediately). |
| 5 | `JobRunState` (`Preparing..Lost`) | `TEXT` (`JobRuns`) | `GpuWorker.cs` (19 refs), `IngestPipeline.cs` (3 refs) | **KEEP (C#)** | Internal execution attempt lifecycle for ComfyUI `/prompt` + `/ws` + `/history` reconciliation. |
| 6 | `ServerConnectionState` (`Unknown..Disconnected`) | `TEXT` (`ServerStates`) | `HeartbeatService.cs` (6 refs), `ServerStatusMonitor.cs`, `GpuWorker.cs` | **KEEP (C#)** | Infrastructure health state machine gating `GpuWorker` polling and UI `server-pill`. |
| 7 | `ReelDraftStatus` (`Draft..Published`) | `TEXT` (`ReelDrafts`) | `ReelService.cs` (9 refs — assembly lock & status transitions) | **KEEP (C#)** | Internal assembly workflow state (`Assembling` lock, `Ready`/`Failed` transitions, SignalR `ReelAssembled`). |
| 8 | `ClipUpscaleStatus` (`None..Failed`) | `TEXT` (`OutputClips`) | `GpuWorker.cs`, `IngestPipeline.cs`, `UpscaleCancellationHelper.cs`, `ReelService.cs`, `ReelAssemblerService.cs`, `FilmSequenceService.cs`, `NleTimelineExporter.cs` | **KEEP (C#)** | Internal upscale job-sync state machine (`Ready` gates `UpscaledFilePath` preference in FFmpeg & NLE export). |
| 9 | `FilmSequenceStatus` (`Draft..Failed`) | `TEXT` (`FilmSequences`) | `FilmSequenceService.cs` (13 refs) | **KEEP (C#)** | Internal animatic assembly workflow state (`Draft -> Assembling -> Ready/Failed`). |
| 10 | `SequenceScaleMode` (`FillCrop, FitLetterbox`) | `TEXT` (`FilmSequences`) | `SequenceAssemblerService.cs`, `ReelAssemblerService.cs`, `FilmSequenceService.cs`, `NleTimelineExporterTests.cs` | **KEEP (C#)** | Directly maps to `ffmpeg` `filter_complex` scaling/padding geometry (`force_original_aspect_ratio=increase`+`crop` vs `decrease`+`pad`). |
| 11 | `TemplateKind` (`T2v, I2v, R2v, Other`) | `TEXT` (`WorkflowTemplates`) | `TemplateService.cs` (56–62), `TemplateDescriptorModels.cs` (`schemaVersion: 1` JSON schema), `TemplateValidator.cs` (172–177: `V7` rules requiring `prompt` for `t2v`, `start_image` for `i2v`, `media` for `r2v`) | **BORDERLINE → KEEP (C#)** | See evaluation below. Tightly coupled to `TemplateValidator` V7 binding rules and `TemplateDescriptorModels` JSON schema. |
| 12 | `ClipStatus` (`Inbox, Starred, Approved, Published, Archived`) | `TEXT` (`OutputClips`) | `ClipService.cs` (sets `PublishedAt` on `Published`), `FilmSequenceService.cs` (126: filters `Approved \|\| Starred`), `ReelService.cs` (548: `StatusRank` `Approved=3, Starred=2, Inbox=1`), `IngestPipeline.cs` (`Inbox` default), Gallery tabs & keyboard triage (`s`/`a`/`p`/`x`) | **BORDERLINE → KEEP (C#)** | See evaluation below. Drives ranking, auto-draft selection, `PublishedAt` timestamping, and Gallery triage shortcuts. |
| 13 | `ShotArchetype` (12 values `1..12`) | `TEXT` (`Assets.SuggestedArchetype`, `Jobs.ShotArchetype`, `OutputClips.ShotArchetype`, `ReelSlots.ShotArchetype`) | `ArchetypePromptLibrary.cs` (12 prompt + visual cue templates), `ReelRecipeCatalog.cs` (5 recipes + `ResolveSemanticClaim` slot-claim mapping), `ReelCueSheetGenerator.cs` (`BuildRtlCaptionStub` + `GetDedicatedClaim`), `MaterialKitService.cs` (`AllArchetypes`, `ResolveShowroomImageForArchetype`, coverage dict), `ReelService.cs`, `ClipService.cs`, `JobService.cs`, `AssetService.cs`, `IngestPipeline.cs`, Angular `models.ts` (`SHOT_ARCHETYPES`), `gallery.page.ts`, `material-kits.page.ts`, `reels.page.ts`, `clip-picker-modal.component.ts`, `clip-theatre.component.ts` | **CONVERT TO DB** | **Primary pain point.** Adding a 13th archetype currently requires editing C# enum, `ArchetypePromptLibrary`, `MaterialKitService.AllArchetypes`, `ReelRecipeCatalog`, `ReelCueSheetGenerator`, and Angular `SHOT_ARCHETYPES`. |
| 14 | `MaterialCategory` (8 values `1..7, 99`) | `TEXT` (`MaterialKits.Category`, default `"Other"`) | `ArchetypePromptLibrary.GetCategoryCue` (8 hardcoded switch arms), `MaterialKitService.cs` (`ParseCategory`), `MaterialKitCsvHelper.cs` (CSV `Category` column), Angular `models.ts` (`MATERIAL_CATEGORIES`), `material-kits.page.ts` | **CONVERT TO DB** | **User-extensible domain axis.** Adding new interior material verticals (e.g. `CeramicAndPorcelain`, `LightingFixtures`, `AcousticBaffles`) should require zero C# edits and carry its own prompt cue. |
| 15 | `PresetCategory` (`Framing, CameraMove, LightingStock, Custom`) | `TEXT` (`PromptPresets.Category`) | `BuiltInFilmPresetCatalog.cs` (18 built-in presets across 3 categories), `PresetService.cs` (`Enum.TryParse`, `CreatePresetAsync`), Angular `models.ts`, `compose.page.ts` (hardcoded `<option>`s + `defs` array) | **CONVERT TO DB** | **User-extensible creative axis.** Film Studio users may want new preset axes (e.g. `ColorGrade`, `AspectLens`, `VfxPass`) rendered dynamically in Compose/SceneBoards without editing `compose.page.ts` or `PresetCategory`. |
| 16 | `LookbookKind` (`Character, Location, Prop, LightingRig`) | `TEXT` (`LookbookSubjects.Kind`) | `SceneBoardService.cs` (`Enum.TryParse` on create/update, `OrderBy(l => l.Kind)`), Angular `models.ts`, `scene-boards.page.ts` (hardcoded `<option>`s) | **CONVERT TO DB** | **User-extensible Film Studio axis.** Adding `Costume`, `Vehicle`, `SetDressing`, or `SoundStage` should be a DB row, not a deployment. |

---

## Borderline Evaluation: `TemplateKind` & `ClipStatus`

1. **`TemplateKind` (`T2v`, `I2v`, `R2v`, `Other`) — Recommendation: KEEP as C# Enum**
   - **Why:** `TemplateKind` is not a creative taxonomy; it is a **structural binding contract** enforced by `TemplateValidator.cs` (lines 172–177) and `TemplateDescriptorModels.cs` (`schemaVersion: 1` JSON schema). Every kind maps to required ComfyUI binding names (`prompt`, `start_image`, `media`).
   - **If made DB-driven:** Users could add a `Kind` like `"audio2v"` in the DB, but `TemplateValidator` and `MaterialKitService` (`i2vTemplateId` auto-binding) wouldn't know what bindings or anchor prefixes apply without code changes—creating a broken illusion of extensibility.

2. **`ClipStatus` (`Inbox`, `Starred`, `Approved`, `Published`, `Archived`) — Recommendation: KEEP as C# Enum**
   - **Why:** `ClipStatus` is a **lifecycle & ranking state** used by:
     - `IngestPipeline.cs` (initial `Inbox` assignment)
     - `ClipService.cs` (`Published` auto-stamps `PublishedAt`)
     - `ReelService.cs` (`StatusRank` prioritizes `Approved > Starred > Inbox` during auto-draft)
     - `FilmSequenceService.cs` (filters `Approved || Starred`)
     - Angular `ClipTheatreComponent` (single-key keyboard triage `s`/`a`/`p`/`x` and status tab counts).
   - **If made DB-driven:** Custom statuses would lack ranking weights, keyboard shortcuts, and `PublishedAt` semantics unless we rebuilt a mini workflow engine (classic Inner-Platform Anti-Pattern).
