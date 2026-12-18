# Film Studio UX Elevation & Architecture Plan (`ComfyOrchestrator`)

> **Status:** Planning Complete — Ready for Phased Execution (`E1` → `E5`)
> **Canonical Baseline:** [`.agents/skills/comfy-orchestrator/SKILL.md`](../../.agents/skills/comfy-orchestrator/SKILL.md)
> **Execution Tracker:** [`docs/plans/CHECKPOINT.md`](./CHECKPOINT.md)

---

## Phase 0 — Forensic Codebase Discovery Summary

### 1. Root Cause of `GET /api/queue` `500 Internal Server Error` & Queue Auto-Pause Gaps
- **Forensic Stack Trace (`src/ComfyOrchestrator.Api/.data/logs/studio-20261218.log`):**
  - `System.InvalidOperationException: Cannot convert string value 'Succeeded' from the database to any value in the mapped 'JobState' enum` thrown at [`QueueService.cs#L37-L42`](../../src/ComfyOrchestrator.Application/Features/Queue/QueueService.cs#L37-L42).
  - **Why it happened:** `JobRunState` uses `Succeeded` ([`DomainEnums.cs#L48-L57`](../../src/ComfyOrchestrator.Domain/Enums/DomainEnums.cs#L48-L57)), whereas `JobState` uses `Completed` ([`DomainEnums.cs#L25-L35`](../../src/ComfyOrchestrator.Domain/Enums/DomainEnums.cs#L25-L35)). [`JobConfiguration`](../../src/ComfyOrchestrator.Infrastructure/Persistence/Configurations/JobQueueConfigurations.cs#L22) uses EF Core's strict `.HasConversion<string>()`, so a single legacy/imported `Jobs` row with `State = 'Succeeded'` crashes materialization of the entire `Take(200)` query.
- **Sticky Auto-Pause Counter Bug in `GpuWorker`:**
  - [`GpuWorker.cs#L38`](../../src/ComfyOrchestrator.Infrastructure/Queue/GpuWorker.cs#L38) holds `private int _consecutiveFailures;` in memory and increments it at [`GpuWorker.cs#L706-L719`](../../src/ComfyOrchestrator.Infrastructure/Queue/GpuWorker.cs#L706-L719).
  - [`QueueService.ResumeAsync`](../../src/ComfyOrchestrator.Application/Features/Queue/QueueService.cs#L63-L72) clears `queue.paused` in SQLite `Settings` and wakes the worker, **but never resets `_consecutiveFailures` in `GpuWorker`**. Any single failure after resuming immediately trips `fails >= threshold` (`4 >= 3`) and re-pauses the queue on the first error instead of allowing 3 fresh attempts.
- **Missing Scene Context on Queue DTOs:**
  - [`JobSummaryDto`](../../src/ComfyOrchestrator.Application/Features/Queue/QueueDtos.cs#L11-L32) omits `SceneBoardId`, `LookbookSubjectId`, and `ShotCode`, preventing `/scene-boards` from rendering live per-shot rendering cards without extra per-job `GET /api/jobs/{id}` calls.

### 2. Template Validation, `/object_info` & Mock vs. Live Ambiguity
- **Shallow `/object_info` Check:** [`TemplateService.CheckServerAsync`](../../src/ComfyOrchestrator.Application/Features/Templates/TemplateService.cs#L170-L189) only checks `!objInfo.ContainsKey(classType)`. It does **not** inspect `input.required` keys, `COMBO` model filenames (`unet_name`, `clip_name`, `vae_name`, `ckpt_name`, `lora_name`), or `COMFY_DYNAMICCOMBO_V3` value shapes (string option key vs. object, which caused `DecodeAndSaveVideo.execute() missing 1 required positional argument: 'tiling'`).
- **Mock vs. Live Confusion:** `Mock*` node classes (`MockTextEncode`, `MockSampler`, `MockSaveVideo` in [`template-workflow.utils.ts#L121-L390`](../../web/src/app/pages/templates/template-workflow.utils.ts#L121-L390)) display identical green `Active` badges on [`template-card.component.ts#L35-L39`](../../web/src/app/pages/templates/template-card.component.ts#L35-L39) even when `ServerStatus.mode === 'RemoteLan'`.
- **No Live Smoke Test or Server Model Catalog:** No endpoint exposes installed models/nodes from `IComfyGateway.GetObjectInfoAsync` ([`IComfyGateway.cs#L96`](../../src/ComfyOrchestrator.Application/Abstractions/Comfy/IComfyGateway.cs#L96)) to pre-populate a guided builder, and there is no 1-click low-step smoke-test runner.

### 3. `SceneBoards`, `OutputClips`, `enqueue-exploration` & External Media Constraints
- **Single-Shot Batch Limitation:** [`EnqueueSceneExplorationRequest`](../../src/ComfyOrchestrator.Application/Features/SceneBoards/SceneBoardDtos.cs#L26-L35) binds an entire `List<string>? Prompts` array to **one** `ShotCode` and **one** `LookbookSubjectId` ([`SceneBoardService.cs#L353-L412`](../../src/ComfyOrchestrator.Application/Features/SceneBoards/SceneBoardService.cs#L353-L412)).
- **Story Order Inversion:** [`SceneBoardService.GetByIdAsync`](../../src/ComfyOrchestrator.Application/Features/SceneBoards/SceneBoardService.cs#L110-L113) returns `OutputClips` ordered by `OrderByDescending(c => c.Id)`, and [`scene-take-board.component.ts#L246-L255`](../../web/src/app/pages/scene-boards/scene-take-board.component.ts#L246-L255) preserves arrival order when building shot groups—causing `SC04_100` to appear above `SC04_010`.
- **`OutputClip` Foreign Key Invariant for External Take Import:**
  - `OutputClips` enforces `NOT NULL` `JobId` (`ON DELETE RESTRICT`) and `NOT NULL UNIQUE` `JobRunId` (`ON DELETE RESTRICT`) ([`ClipConfigurations.cs#L18-L21`](../../src/ComfyOrchestrator.Infrastructure/Persistence/Configurations/ClipConfigurations.cs#L18-L21)).
  - Rather than rebuilding `OutputClips` in SQLite to make `JobId`/`JobRunId` nullable, external take uploads (`POST /api/scene-boards/{id}/import-take`) should record a completed provenance `Job` + `JobRun` against an idempotent inactive system template (`key: "__external-import"`), keeping [`ClipService.GetProvenanceAsync`](../../src/ComfyOrchestrator.Application/Features/Clips/ClipService.cs#L308-L335) and all existing EF queries 100% intact with zero table rebuild.

### 4. `FilmSequences`, Aspect Ratios & OpenAPI Contract Baseline
- **Hardcoded `16:9` Containers:** [`scene-take-board.component.ts#L194`](../../web/src/app/pages/scene-boards/scene-take-board.component.ts#L194), [`sequences.page.ts#L407`](../../web/src/app/pages/sequences/sequences.page.ts#L407), and [`clip-picker-modal.component.ts#L139`](../../web/src/app/shared/clip-picker-modal.component.ts#L139) hardcode `aspect-ratio: 16 / 9; object-fit: cover;`, cropping `9:16` (`384×672` / `1080×1920`) vertical frames and distorting `2.39:1` (`1920×804`) scope framing.
- **No Client-Side Rough-Cut Playback or Inspector Architecture:** [`sequences.page.ts`](../../web/src/app/pages/sequences/sequences.page.ts) places the `<video>` player at the bottom of the page (`#L280-L307`), requires a full FFmpeg `POST /api/film-sequences/{id}/assemble` pass before previewing cuts, and renders permanently expanded form inputs inside every shot card (`#L192-L260`).
- **OpenAPI Snapshot Gate:** [`ContractBaselineTests.cs#L47-L62`](../../tests/ComfyOrchestrator.IntegrationTests/ContractBaselineTests.cs#L47-L62) asserts an exact sorted list of every HTTP route in `/openapi/v1.json`. Every new endpoint added in Phase 2 must update `expectedRoutes` in lockstep.

---

## Phase 1 — Target UX & Interaction Specification (NLE-Inspired)

### 1.1 Global Shell & Queue Health Recovery Banner (`app.ts` + `<app-queue-health-banner>`)
When `serverStatus().queuePaused` is `true` (especially after `QUEUE_AUTO_PAUSED`) or `serverStatus().state === 'Disconnected'`, render a persistent, high-signal recovery strip directly beneath `.topbar` across `/scene-boards`, `/sequences`, `/compose`, and `/queue`:

```text
┌─ TOPBAR: ◆ ComfyOrchestrator   [Studio | Reel Factory | Film Studio]   [Gallery] [Queue]   [Running 42% · ETA 1m10s] [●] ─┐
├─ QUEUE HEALTH BANNER (only when queuePaused || queueError) ───────────────────────────────────────────────────────────────┤
│ ⚠ GPU Queue Auto-Paused (3 consecutive failures) · DecodeAndSaveVideo: missing positional arg 'tiling' (tpl: minimax-h3)  │
│                                      [Inspect Failed Job]  [Open Template]  [Retry Failed & Resume ▶]  [Resume Only]      │
└───────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────┘
```

### 1.2 `/templates` — Server Discovery Wizard, Trust Badges & 1-Click Live Smoke Test
```text
┌─ INSTALLED TEMPLATES ────────────────────────────────────────────────────────────────────── [⚡ Discover from ComfyUI] ───┐
│ ┌─ MiniMax H3 Vertical T2V (9:16)  [minimax-h3 v2] [T2V] [Active] [✓ Server Verified · RTX 3080 Ti] ────────────────────┐ │
│ │  UNET: minimax_h3_fl2va_pruned_int8  ·  CLIP: qwen3vl_32b  ·  VAE: minimax_h3_video_vae                               │ │
│ │  [▶ Smoke Test (1s / 4-step)]  [Check Server]  [Dry-Run Diff]  [Inspect]  [Deactivate]  [Use in Compose →]            │ │
│ └───────────────────────────────────────────────────────────────────────────────────────────────────────────────────────┘ │
│ ┌─ Mock MiniMax H3 T2V             [mock-t2v v1]   [T2V] [Active] [⚠ Mock Only — Incompatible with RemoteLan] ──────────┐ │
│ │  Uses Mock* emulator nodes. Will fail on live ComfyUI 0.39.0.                           [Deactivate Mock Templates]   │ │
│ └───────────────────────────────────────────────────────────────────────────────────────────────────────────────────────┘ │
├─ SERVER DISCOVERY WIZARD DRAWER (reads GET /api/templates/server-catalog) ────────────────────────────────────────────────┤
│  Connected Server: ComfyUI 0.39.0 (RemoteLan · 12.0 GB VRAM)                                                              │
│  1. Pipeline Family: [MiniMax H3 Video (Detected ✓)]  [Standard UNET/Checkpoint T2I]  [Custom Graph]                      │
│  2. Detected Models: UNET [minimax_h3_fl2va... ▾] · CLIP [qwen3vl_32b... ▾] · VAE [minimax_h3_video_vae... ▾]             │
│  3. Profile Defaults: Aspect [9:16 (384×672) ▾] · Frames [73 (~3.0s) ▾] · Steps [8] · Low-VRAM Chunks [4]                 │
│  [Generate & Validate Template]  [Run 4-Step Smoke Test & Activate]                                                       │
└───────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────┘
```

### 1.3 `/scene-boards` — Shot-First Storyboard Canvas, Beat-Sheet Drawer & Frame.io Dailies
Dailies and shot lanes become the primary canvas (sorted **ascending** by `shotCode`: `SC04_010` → `SC04_020` → …). Prompt composition moves into a collapsible **Beat-Sheet Drawer / Slide-Down Studio** so takes are never pushed off-screen.

```text
┌─ Scenes (260px) ─┬─ SC04 — Vertical Neo-Noir Short  [9:16 · 24fps] [Night Ext]  [Sequences: 30s Sample ↗] ────────────────┐
│ + New Scene      │  [+ Generate Beats (Drawer)]  [⬆ Import External Take]  [Cut Sequence from Scene ↗]  [Edit]  [Delete]  │
│ ▸ SC01 Diner Ext ├────────────────────────────────────────────────────────────────────────────────────────────────────────┤
│   SC02 Booth #4  │ LOOKBOOK STRIP (compact horizontal chips + "+ Subject" / "Reuse")                                      │
│   SC03 Alleyway  │  [img] Detective Mara [Use]   [img] Neon Diner Facade [Use]   [rig] Sodium + Cyan Rain [Use]           │
│ ● SC04 9:16 GPU  ├────────────────────────────────────────────────────────────────────────────────────────────────────────┤
│                  │ FILTER & BULK BAR: [All 12 | Stills 2 | Video 10 | Approved 8]   Aspect: [Auto (9:16) ▾] [Safe Guides] │
│                  │ (When ≥1 selected): 4 takes selected · [✓ Approve (A)] [★ Star] [+ Send to Seq] [Rename Shot] [Archive]│
│                  ├────────────────────────────────────────────────────────────────────────────────────────────────────────┤
│                  │ SHOT LANE: SC04_010 — Diner Exterior Push-In (2 takes + 1 rendering)         [✓ Approve Best] [+ Beat] │
│                  │  ┌───────────┐  ┌───────────┐  ┌ ─ ─ ─ ─ ─ ┐                                                           │
│                  │  │   9:16    │  │   9:16    │  ┆  9:16     ┆  <-- Aspect-aware 9:16 portrait cards (no 16:9 crop!)     │
│                  │  │ [✓ Appr]  │  │ [★ Star]  │  ┆ Rendering ┆                                                           │
│                  │  │   03.0s   │  │   03.0s   │  ┆ Step 5/8  ┆  <-- Live SignalR placeholder from active/pending queue   │
│                  │  │  [☐] [A/B]│  │  [☐] [A/B]│  ┆ ETA ~38s  ┆                                                           │
│                  │  └───────────┘  └───────────┘  └ ─ ─ ─ ─ ─ ┘                                                           │
│                  │ SHOT LANE: SC04_020 — Mara Steps Out of Sedan (1 still + 1 I2V take)         [Compare A/B] [+ Animate] │
└──────────────────┴────────────────────────────────────────────────────────────────────────────────────────────────────────┘
```

#### Collapsible Beat-Sheet Composer Drawer (`scene-beat-composer.component.ts`)
- **Mode A — Structured Beat Sheet (Default):** Table/cards of beats with auto-incremented `Shot Code` (`SC04_010`, `SC04_020`, `+10` step):
  - Each row has: `[SC04_010]` | `[Prompt textarea]` | `[Lookbook multi-chips: Mara, Diner]` | `[Preset chips: Slow Dolly, Sodium]` | `[Seeds: 1]` | `[Ref/Start Image (optional)]`.
  - **`Paste Script / Multi-Line Split`** button: pasting 10 lines automatically splits them into 10 numbered beat rows (`SC04_010` .. `SC04_100`) instead of dumping all 10 onto a single shot code!
- **Mode B — Quick Single/Legacy Batch:** Preserves `exp-tpl-select`, `exp-i2v-select`, `exp-lb-select`, `exp-shotcode-input`, `exp-prompts-input`, `exp-enqueue-btn` DOM contracts for zero E2E regression.

#### Frame.io-Style Dailies Lightbox & 2-Up A/B Compare (`clip-theatre.component.ts` + `clip-ab-compare.component.ts`)
- **Version Stack Strip:** Bottom filmstrip inside Theatre shows sibling takes sharing the same `shotCode` (`v1`, `v2`, `Still`, `HD`).
- **2-Up Side-by-Side A/B Mode (`C` key or `Compare A/B` button):** Plays Take A and Take B in synchronized lockstep (`play`, `pause`, `currentTime` scrub synced) with 1-click `Pick A (Approve)` / `Pick B (Approve)`.

#### Smart `Cut Sequence from Scene` Preview Drawer
- Shows every distinct `shotCode` in ascending story order (`SC04_010` → `SC04_100`), pre-selecting the best take per shot (`Approved` > `Starred` > latest `Inbox`, preferring `Video` over `Image` when toggle enabled), flags any shot with only unapproved/missing takes, and creates the `FilmSequence` in 1 click.

### 1.4 `/sequences` — DaVinci Resolve Cut-Page Rough-Cut Workstation
```text
┌─ Sequences (240px) ─┬─ SC04 — 30s Vertical Short  [← Scene SC04] [9:16 · 30fps · FillCrop] [Ready · 30.3s] ───────────────┐
│ [Filter: All ▾]     │  [Unsaved ●]  [Save (Ctrl+S)]  [⚙ Render Settings]  [🎬 Assemble MP4]  [Export ▾ (.OTIO/.EDL/JSON)] │
│ + New Sequence      ├─────────────────────────────────────────────────┬───────────────────────────────────────────────────┤
│ ▸ Act 1 Diner 2.39  │ PROGRAM MONITOR (Aspect-Aware 9:16 / 2.39:1)    │ CLIP INSPECTOR (Selected: #2 · SC04_020)          │
│ ● SC04 30s 9:16     │  Mode: [● Instant Rough Cut] [○ Assembled MP4]  │  Shot Code: [SC04_020          ] [Take: v2/3 ▾]   │
│                     │           ┌───────────────┐                     │  Media: Video · 384×672 · 24fps · Seed 91023      │
│                     │           │               │                     │  Trim Range (0.2s — 2.8s · Dur 2.6s):             │
│                     │           │     9:16      │                     │   [├───●══════════════●──┤]  [Set I] [Set O]      │
│                     │           │   VIEWPORT    │                     │   In: [0.20s]   Out: [2.80s]                      │
│                     │           │  [Safe Guide] │                     │  Director Note:                                   │
│                     │           └───────────────┘                     │   [Mara steps under streetlight...             ]  │
│                     │  [⏮] [⏪ J] [⏸/▶ Space] [⏩ L] [⏭]  00:04:12 / 30s │  Actions: [Swap Clip] [Duplicate] [Open Theatre]  │
│                     ├─────────────────────────────────────────────────┴───────────────────────────────────────────────────┤
│                     │ VIEW: [● Magnetic Timeline] [○ Storyboard Grid]   [+ Add Shot] [Auto-Sort by Shot Code] [Zoom ──●─] │
│                     │ 00:00       00:03        00:06        00:09        00:12        00:15                     ▼ Playhead│
│                     │ ┌──────────┐┌───────────┐┌───────────┐┌───────────┐┌───────────┐┌───────────┐                       │
│                     │ │▋SC04_010▐││▋SC04_020 ▐││▋SC04_030 ▐││▋SC04_040 ▐││▋SC04_050 ▐││▋SC04_060 ▐│ ... (CDK Drag & Trim) │
│                     │ │ 3.0s [v1]││ 2.6s [v2▾]││ 3.0s [HD] ││ 2.0s Still││ 3.0s [v1] ││ 3.0s [v1] │                       │
│                     │ └──────────┘└───────────┘└───────────┘└───────────┘└───────────┘└───────────┘                       │
└─────────────────────┴─────────────────────────────────────────────────────────────────────────────────────────────────────┘
```
- **Instant Client-Side Rough-Cut Engine (`sequence-rough-cut-player.component.ts`):**
  - Preloads current + next shot (`double-buffered <video>` + `<img>` timer for `Still` holds), plays continuously from `trimStartSec` to `trimEndSec` across cuts without waiting for FFmpeg assembly, and syncs a live playhead cursor across the Magnetic Timeline.
  - Toggle switches seamlessly between **Instant Rough Cut** (always available, even while `isDirty()`) and **Assembled Animatic MP4** (`seq.videoUrl` once `status === 'Ready'`).

### 1.5 Aspect-Ratio System Spec (`9:16`, `2.39:1`, `1.85:1`, `16:9`, `1:1`)
- **CSS Custom Properties (`web/src/styles.scss`):**
  ```scss
  [data-aspect="16:9"]   { --media-aspect: 16 / 9; }
  [data-aspect="2.39:1"] { --media-aspect: 239 / 100; }
  [data-aspect="1.85:1"] { --media-aspect: 185 / 100; }
  [data-aspect="9:16"]   { --media-aspect: 9 / 16; }
  [data-aspect="1:1"]    { --media-aspect: 1 / 1; }
  ```
- **Container Sizing Strategy (`shared/aspect-frame.utils.ts`):**
  - **Scene Board & Storyboard Grids:** Grid `minmax()` column width adapts to board aspect (`9:16` uses `minmax(165px, 1fr)` portrait cards so 4–6 vertical shots fit per row cleanly; `16:9` / `2.39:1` uses `minmax(250px, 1fr)` widescreen cards).
  - **Mixed-Aspect Clips Inside Pickers/Gallery:** Default `object-fit: contain; background: #05070a;` when a clip's intrinsic ratio (`clip.width / clip.height`) differs by `> 12%` from container `--media-aspect` (zero silent head/foot cropping!), with a `Fit / Fill` toggle.
  - **Program Monitor:** Bounded stage (`max-height: min(52vh, 520px); aspect-ratio: var(--media-aspect); margin: 0 auto;`) with optional SVG overlay for **90% Action Safe / 80% Title Safe** guides.

### 1.6 Standardized Keyboard Shortcut & Focus-Trap Safety Map
All global shortcuts pass through `isEditableEventTarget(ev)` (`INPUT`, `TEXTAREA`, `SELECT`, `[contenteditable="true"]` → ignored, except `Cmd/Ctrl+S` which saves and blurs):

| Key | Dailies Lightbox (`ClipTheatre`) | Sequence Rough-Cut (`/sequences`) | Scene Board Grid (`/scene-boards`) |
|---|---|---|---|
| `Space` | Play / Pause active clip | Play / Pause Rough Cut or MP4 | Preview hovered/focused take |
| `J` / `K` / `L` | Shuttle `-1x` (`-2x`) / Pause / `+1x` (`+2x`) | Shuttle Rough Cut `-1x` / Pause / `+1x` | — |
| `←` / `→` | Prev / Next take in list | Select Prev / Next timeline shot | Move focus across cards |
| `Shift+←` / `Shift+→` | Step `-1` / `+1` frame (`1 / fps` s) | Nudge playhead `±1` frame | Range-select cards |
| `I` / `O` | — | Mark `Trim In` / `Trim Out` at playhead | — |
| `A` / `S` / `X` | `Approved` / `Starred` / `Archived` | — | Bulk apply to selected takes |
| `C` | Toggle 2-Up A/B Compare mode | — | Open 2 selected takes in A/B Compare |
| `Delete` / `Backspace` | — | Remove selected shot (with 5s Undo toast) | — |
| `Cmd/Ctrl+S` | Save clip metadata | Save sequence timeline | Save open drawer |

---

## Phase 2 — Backend, API, SignalR & Data Contract Plan

All database and API changes are strictly **additive** and preserve Layer B1 (`MaterialKits`, `Reels`, `TaxonomyItems`).

### 2.1 P0 Bugfix: `GET /api/queue` `500` & Structured Auto-Pause Recovery
- **Files:**
  - [`src/ComfyOrchestrator.Infrastructure/Persistence/Configurations/JobQueueConfigurations.cs`](../../src/ComfyOrchestrator.Infrastructure/Persistence/Configurations/JobQueueConfigurations.cs)
  - [`src/ComfyOrchestrator.Infrastructure/Storage/StorageInitializer.cs`](../../src/ComfyOrchestrator.Infrastructure/Storage/StorageInitializer.cs)
  - [`src/ComfyOrchestrator.Infrastructure/Queue/GpuWorker.cs`](../../src/ComfyOrchestrator.Infrastructure/Queue/GpuWorker.cs)
  - [`src/ComfyOrchestrator.Application/Features/Queue/QueueDtos.cs`](../../src/ComfyOrchestrator.Application/Features/Queue/QueueDtos.cs) & [`QueueService.cs`](../../src/ComfyOrchestrator.Application/Features/Queue/QueueService.cs)
  - [`src/ComfyOrchestrator.Api/Features/Queue/QueueEndpoints.cs`](../../src/ComfyOrchestrator.Api/Features/Queue/QueueEndpoints.cs)
- **Exact Changes:**
  1. **Tolerant `JobState` ValueConverter + Startup Hygiene:** Replace `.HasConversion<string>()` on `Job.State` with a resilient converter (`"Succeeded"` → `JobState.Completed`; unrecognized string → `JobState.Failed`) and run an idempotent `UPDATE Jobs SET State = 'Completed' WHERE State = 'Succeeded'` in `StorageInitializer.InitializeDatabaseAsync`.
  2. **Reset `_consecutiveFailures` on Resume:** Inject a shared `ResetConsecutiveFailures()` method on `IQueueWakeupSignal` (or check `wasPaused && !isPaused` inside `GpuWorker.TryProcessNextJobAsync`) so resuming a paused queue always grants a fresh `AutoPauseAfterConsecutiveFailures` budget.
  3. **Structured Pause Metadata & `POST /api/queue/retry-and-resume`:**
     - When auto-pausing in `GpuWorker`, write `queue.pausedMetaJson` (`{ failedJobId, templateId, templateKey, sceneBoardId, shotCode, failureKind, lastError, consecutiveFailures, pausedAtUtc }`) and include `QueuePauseDetailsDto? PauseDetails` on `ServerStatusResponseDto`, `QueueListResponse`, and `QueueStateEvent`.
     - Add `POST /api/queue/retry-and-resume` (retries recent failed jobs in the paused batch/template if requested, clears pause state, resets failure counter, and wakes `GpuWorker`).
  4. **Scene Metadata on `JobSummaryDto`:** Append `Guid? SceneBoardId`, `Guid? LookbookSubjectId`, `string? ShotCode`, and `IReadOnlyList<string>? PresetKeys` to `JobSummaryDto` so `/scene-boards` renders live pending/running shot placeholders directly.

### 2.2 Templates Server Discovery, Deep `/object_info` Validation & Live Smoke Test
- **Files:**
  - [`src/ComfyOrchestrator.Api/Features/Templates/TemplateEndpoints.cs`](../../src/ComfyOrchestrator.Api/Features/Templates/TemplateEndpoints.cs)
  - [`src/ComfyOrchestrator.Application/Features/Templates/TemplateDtos.cs`](../../src/ComfyOrchestrator.Application/Features/Templates/TemplateDtos.cs) & [`TemplateService.cs`](../../src/ComfyOrchestrator.Application/Features/Templates/TemplateService.cs)
- **Exact Changes:**
  1. **`GET /api/templates/server-catalog`:** Calls `IComfyGateway.GetObjectInfoAsync`, returning `ServerCatalogResponse`:
     - `IsMockServer` (`bool`), `ServerMode` (`string`), `Unets`, `Clips`, `ClipTypes`, `Vaes`, `Checkpoints`, `Loras`, `Samplers`, `Schedulers`, `DetectedPipelines` (`["minimax-h3", "flux-t2i", "sdxl-t2i", "wan-video"]`).
  2. **Deep Schema-Aware `POST /api/templates/{id}/check-server`:** Extend `CheckServerTemplateResponse` additively with:
     - `bool IsMockTemplate` (any `class_type` starting with `Mock`),
     - `IReadOnlyList<string> MissingInputs` (checks every required non-linked input in `/object_info`, including verifying `COMFY_DYNAMICCOMBO_V3` inputs receive a valid option key string rather than an unexpected JSON object),
     - `IReadOnlyList<string> MissingModels` (verifies literal `COMBO` values like `unet_name`, `clip_name`, `vae_name` exist in the server's option array).
  3. **`POST /api/templates/{id}/smoke-test`:** Accepts `SmokeTestTemplateRequest(string? Prompt = null, int MaxSteps = 4)`. Binds the template with clamped steps (`<= 4`) and minimal duration/frames if bound, inserts a high-priority `Job` (`QueueOrder = minPendingOrder - 1024`, `Label = $"Smoke Test · {tpl.DisplayName}"`), wakes `GpuWorker`, and returns `{ JobId }`.

### 2.3 Shot-First Beat-Sheet Enqueue, Multi-Lookbook & External Take Import
- **Files:**
  - Migration `AddMultiLookbookBindings` (`Job.LookbookSubjectIdsJson`, `OutputClip.LookbookSubjectIdsJson` — nullable `TEXT`)
  - [`src/ComfyOrchestrator.Api/Features/SceneBoards/SceneBoardEndpoints.cs`](../../src/ComfyOrchestrator.Api/Features/SceneBoards/SceneBoardEndpoints.cs)
  - [`src/ComfyOrchestrator.Application/Features/SceneBoards/SceneBoardDtos.cs`](../../src/ComfyOrchestrator.Application/Features/SceneBoards/SceneBoardDtos.cs) & [`SceneBoardService.cs`](../../src/ComfyOrchestrator.Application/Features/SceneBoards/SceneBoardService.cs)
  - [`src/ComfyOrchestrator.Api/Features/Clips/ClipEndpoints.cs`](../../src/ComfyOrchestrator.Api/Features/Clips/ClipEndpoints.cs) & [`ClipService.cs`](../../src/ComfyOrchestrator.Application/Features/Clips/ClipService.cs)
- **Exact Changes:**
  1. **Beat-Sheet `POST /api/scene-boards/{id}/enqueue-exploration` Extension:**
     - Add optional `IReadOnlyList<SceneBeatInput>? Beats` (`string? ShotCode`, `string Prompt`, `List<Guid>? LookbookSubjectIds`, `List<string>? PresetKeys`, `int? SeedsPerBeat`, `Guid? ReferenceAssetId`) and `bool AutoIncrementShotCodes = false` (`int StartShotNumber = 10`, `int ShotStep = 10`).
     - If `Beats` is non-empty, iterate per beat (concatenating all referenced `LookbookSubjects`' `PromptAnchorText` + beat `Prompt` + beat `PresetKeys`, and auto-binding `ReferenceAssetId` or primary lookbook reference asset). Legacy `Prompts` + `ShotCode` callers remain 100% unchanged.
  2. **Bulk Clip Triage & Renaming (`PATCH /api/clips/batch` + `POST /api/clips/bulk`):**
     - Accept `BatchPatchClipsRequest(List<Guid> Ids, string? Status = null, Guid? SceneBoardId = null, bool ClearSceneBoard = false, string? ShotCode = null, string? AutoNumberPrefix = null, int AutoNumberStart = 10, int AutoNumberStep = 10, string? AddTag = null, Guid? CollectionId = null)`.
  3. **Direct External Take Import (`POST /api/scene-boards/{id}/import-take`):**
     - Multipart form (`file`, `shotCode?`, `status? = "Approved"`, `prompt?`, `note?`, `lookbookSubjectId?`).
     - Validates image/video MIME, probes via `IMediaTool.ProbeAsync` (honoring concurrent stdout/stderr reads before `WaitForExitAsync`), generates `poster.jpg`, stores in `clips/{yyyy}/{MM}/{clipId}/`, creates provenance via inactive system template `__external-import` + completed `Job`/`JobRun` + `OutputClip`, and publishes `ClipReadyEvent`.

### 2.4 SignalR `/hubs/studio` Additive Payload Extensions
- **Files:** [`IStudioEventBus.cs`](../../src/ComfyOrchestrator.Application/Abstractions/Events/IStudioEventBus.cs), [`GpuWorker.cs`](../../src/ComfyOrchestrator.Infrastructure/Queue/GpuWorker.cs), [`IngestPipeline.cs`](../../src/ComfyOrchestrator.Infrastructure/Queue/IngestPipeline.cs), [`studio-realtime.service.ts`](../../web/src/app/core/studio-realtime.service.ts)
- **Additive Trailing Fields:**
  - `JobChangedEvent`: append `Guid? SceneBoardId = null, string? ShotCode = null, string? Label = null`
  - `JobProgressEvent`: append `Guid? SceneBoardId = null, string? ShotCode = null`
  - `ClipReadyEvent`: append `Guid? SceneBoardId = null, string? ShotCode = null, string? MediaType = null`
  - `QueueStateEvent`: append `QueuePauseDetailsDto? PauseDetails = null`

---

## Phase 3 — Phased Implementation Roadmap & Verification Plan

Each phase is independently shippable, keeps `Reel Factory` untouched, updates `ContractBaselineTests.cs` when routes change, and passes all 3 verification layers (`.NET`, Angular Vitest, Playwright E2E + `e2e:clean` + `scripts/check-clean.ps1`).

### Phase E1 — P0 Queue Resilience, Auto-Pause Recovery Banner & Aspect-Ratio Foundation
- **Backend Files:** `JobQueueConfigurations.cs`, `StorageInitializer.cs`, `QueueDtos.cs`, `QueueService.cs`, `QueueEndpoints.cs`, `ServerDtos.cs`, `ServerService.cs`, `GpuWorker.cs`, `IStudioEventBus.cs`, `ContractBaselineTests.cs`.
- **Frontend Files:** `styles.scss`, `shared/aspect-frame.utils.ts`, `shared/queue-health-banner.component.ts`, `app.ts`, `core/models.ts`, `core/studio-api.service.ts`, `core/studio-realtime.service.ts`, `pages/queue/queue.page.ts`, `pages/scene-boards/scene-take-board.component.ts`, `shared/clip-picker-modal.component.ts`, `pages/gallery/gallery.page.ts`.
- **Rollback / Compatibility:** Zero EF schema migration required; tolerant `ValueConverter` handles any legacy DB state safely.
- **Verification Gate:**
  - `.NET`: Unit test in `AuditRegressionUnitTests.cs` proving `JobState` converter tolerates `'Succeeded'` and unknown strings; Integration test in `OrchestratorPipelineTests.cs` proving `GET /api/queue` returns `200`, `POST /api/queue/retry-and-resume` resets `_consecutiveFailures`, and `QueuePauseDetailsDto` populates on 3 consecutive `[[mock:node_error]]` faults.
  - Angular/Vitest: `aspect-frame.utils.spec.ts` (`9:16`, `2.39:1`, `16:9` ratio calculation & mismatch containment).
  - Playwright E2E: New `e2e/film-queue-recovery-and-aspect.spec.ts` testing `9:16` vs `2.39:1` non-cropped card rendering + fault-injected auto-pause banner recovery.

### Phase E2 — `/templates` Server Discovery Wizard, Deep `/object_info` Validator & Live Smoke Test
- **Backend Files:** `TemplateEndpoints.cs`, `TemplateDtos.cs`, `TemplateService.cs`, `MockComfy/Program.cs` (enrich mock `/object_info` with realistic combo lists & `COMFY_DYNAMICCOMBO_V3` test schema), `ContractBaselineTests.cs`.
- **Frontend Files:** `pages/templates/template-card.component.ts`, `pages/templates/template-discovery-wizard.component.ts` *(new)*, `pages/templates/templates.page.ts`, `core/studio-api.service.ts`, `core/models.ts`.
- **Rollback / Compatibility:** Read-only `/object_info` introspection + normal `Job` enqueue for smoke test; zero DB schema changes.
- **Verification Gate:**
  - `.NET`: Unit/Integration tests verifying `CheckServerAsync` flags `Mock*` templates on non-mock mode, catches invalid `COMFY_DYNAMICCOMBO_V3` object vs. string inputs, catches missing model filenames, and runs `POST /api/templates/{id}/smoke-test`.
  - Angular/Vitest: Wizard draft generator unit spec.
  - Playwright E2E: Extend `e2e/ux-v1.2-api.spec.ts` (or `e2e/template-discovery-smoke.spec.ts`) covering Discovery Wizard -> Check Server -> 1-Click Smoke Test -> Active badge.

### Phase E3 — `/scene-boards` Shot-First Storyboard, Beat-Sheet Composer, Live Placeholders & External Take Import
- **Backend Files:** Migration `AddMultiLookbookBindings`, `SceneBoardEntities.cs` / `Job` / `OutputClip`, `SceneBoardDtos.cs`, `SceneBoardService.cs`, `SceneBoardEndpoints.cs`, `IngestPipeline.cs`, `ContractBaselineTests.cs`.
- **Frontend Files:** `pages/scene-boards/scene-beat-composer.component.ts` *(new)*, `pages/scene-boards/scene-import-take-modal.component.ts` *(new)*, `pages/scene-boards/scene-boards.page.ts`, `pages/scene-boards/scene-take-board.component.ts` (ascending natural `shotCode` sort + live SignalR rendering placeholder cards inside shot lanes).
- **Rollback / Compatibility:** Additive nullable `LookbookSubjectIdsJson` columns; legacy `EnqueueSceneExplorationRequest` (`Prompts` + single `ShotCode`) preserved so `film-studio.spec.ts` and `audit-film-scope.spec.ts` pass untouched.
- **Verification Gate:**
  - `.NET`: Integration tests in `SceneBoardsIntegrationTests.cs` for multi-beat auto-increment enqueue (`SC04_010`..`SC04_030`), multi-lookbook prompt concatenation, and `POST /api/scene-boards/{id}/import-take` (PNG + MP4 FFprobe extraction + provenance integrity).
  - Playwright E2E: Multi-line script paste -> 3 auto-numbered beats -> live rendering placeholders -> ascending `SC04_010..030` lanes + external MP4 take upload.

### Phase E4 — Fast Dailies Triage, Bulk Actions & Frame.io Lightbox with 2-Up A/B Compare
- **Backend Files:** `ClipDtos.cs`, `ClipService.cs`, `ClipEndpoints.cs` (`PATCH /api/clips/batch` + extended `POST /api/clips/bulk`), `ContractBaselineTests.cs`.
- **Frontend Files:** `pages/scene-boards/scene-bulk-toolbar.component.ts` *(new)*, `pages/scene-boards/scene-cut-sequence-drawer.component.ts` *(new)*, `shared/clip-ab-compare.component.ts` *(new)*, `shared/clip-theatre.component.ts` (`J/K/L` shuttle, `Shift+←/→` frame step, sibling version strip, 2-up A/B lockstep compare).
- **Rollback / Compatibility:** Purely additive endpoint and UI modes; existing single-click `✓ Approve` and Theatre hotkeys (`a`, `s`, `x`, `j`, `k`, `z`, `Esc`) remain intact.
- **Verification Gate:**
  - `.NET`: Integration test in `GalleryAndTriageIntegrationTests.cs` testing `PATCH /api/clips/batch` bulk status approval + sequential `SC04_010..040` auto-numbering.
  - Playwright E2E: Multi-select 4 takes -> bulk approve & auto-number -> open 2 takes in A/B Compare -> pick winner -> `Cut Sequence from Scene` preview drawer.

### Phase E5 — `/sequences` Resolve-Style Rough-Cut Workstation (Program Monitor, Magnetic Timeline & Inspector)
- **Backend Files:** None required (leverages `FilmSequenceService`, `NleTimelineExporter`, and `GET /api/clips?sceneBoardId=` for sibling take switching).
- **Frontend Files:**
  - `pages/sequences/sequence-program-monitor.component.ts` *(new — double-buffered client-side Rough-Cut player + Assembled MP4 toggle + `Space`/`J/K/L`/`I/O` transport)*
  - `pages/sequences/sequence-magnetic-timeline.component.ts` *(new — proportional `@angular/cdk/drag-drop` horizontal track, edge trim handles, playhead scrubber, `Swap Take` version badge)*
  - `pages/sequences/sequence-clip-inspector.component.ts` *(new — contextual right-hand inspector for `ShotCode`, dual-handle trim slider, frame-accurate inputs, `DirectorNote`, sibling take switcher)*
  - `pages/sequences/sequences.page.ts` (orchestrating Program Monitor + Magnetic Timeline / Storyboard Grid toggle + Inspector while preserving `seq-*` E2E testids).
- **Rollback / Compatibility:** Preserves `PUT /api/film-sequences/{id}`, `POST /assemble`, `.otio` (absolute/relative), `.edl`, and `shotlist.json` contracts and all `seq-*` testids.
- **Verification Gate:**
  - Angular/Vitest: `sequence-program-monitor.component.spec.ts` verifying shot-to-shot transition timing across trimmed video + held still image.
  - Playwright E2E: Full regression across **both** `9:16` vertical and `2.39:1` widescreen sequences (instant Rough-Cut playback before FFmpeg assembly, `I`/`O` trim marking, CDK drag-reorder, Inspector sibling take swap, FFmpeg MP4 assembly, and `.otio`/`.edl` verification) + full 24-spec baseline (`npm --prefix web run e2e && npm --prefix web run e2e:clean`) + `scripts/check-clean.ps1`.

---

## Decisions Needed Before Phase E1 Execution

1. **Default Composer Layout on `/scene-boards`:**
   - *Question:* To keep `film-studio.spec.ts` and `audit-film-scope.spec.ts` green (which fill `exp-*` inputs directly on `/scene-boards` without clicking an open-drawer button first) while keeping dailies high on screen, should the **Beat-Sheet / Shot Composer** be an **inline collapsible studio bar** (auto-collapsed once `clips().length > 0` in user sessions, or compact 1-row quick-bar that expands into full Beat Sheet) vs. a **strictly closed slide-over drawer** (which would require updating 2 lines in existing E2E specs to click `Open Beat Composer` first)?
   - **Recommended Default:** **Compact inline Beat Bar** (preserving direct DOM reachability of `exp-*` inputs when 0 takes exist, collapsing cleanly above the Take Board once dailies arrive, with an `"Expand Beat Sheet"` mode).
2. **External Take Import Provenance Strategy (`POST /api/scene-boards/{id}/import-take`):**
   - *Question:* Confirm using an idempotent inactive system template (`key: "__external-import"`) + synthetic completed `Job`/`JobRun` row (zero SQLite table rebuild on `OutputClips`) vs. rebuilding `OutputClips` in EF Core to make `JobId`/`JobRunId` nullable?
   - **Recommended Default:** **Synthetic `__external-import` provenance record** (zero SQLite table-rebuild risk, preserves `GET /api/clips/{id}/provenance` and all existing joins).
3. **Live Smoke Test Output Handling (`/templates`):**
   - *Question:* When a user clicks **`Smoke Test (1 Shot / Low-Step)`** on `/templates`, should the resulting clip be ingested normally into `Inbox` (tagged `smoke-test` so they can inspect visual quality in Theatre), or auto-archived/ephemeral so it doesn't clutter `Gallery`?
   - **Recommended Default:** **Ingest as `Archived` (with tag `smoke-test`)** and show an inline video/image preview right inside the Template Card upon `ClipReady` so `Gallery` `Inbox` stays clean.
4. **Sequence Timeline Track Model:**
   - *Question:* Keep `/sequences` as a **single magnetic primary storyline (`V1`, silent `-an`)** matching `SequenceAssemblerService` and `NleTimelineExporter`, or reserve an optional **reference audio guide track (`A1`, playback-only / scratch VO)** for cutting to rhythm before NLE export?
   - **Recommended Default:** **Single magnetic `V1` track (`-an`)** for Phase E5 to stay 100% aligned with the silent-video invariant, keeping reference scratch audio out of scope unless explicitly requested.
