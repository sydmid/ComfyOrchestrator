# ComfyOrchestrator — User Manual & Procedures Guide

**ComfyOrchestrator** is a local-first studio web application for orchestrating ComfyUI video generation queues, curating generated clips, managing interior-design **Material Kits**, and assembling **15-second silent `1080×1920` Instagram Reels** paired with **timecoded ElevenLabs Farsi voiceover cue sheets**.

---

## Table of Contents

1. [Interface Overview & Global Controls](#1-interface-overview--global-controls)
2. [Quick-Start Procedures](#2-quick-start-procedures)
   - [Procedure A: Generate a Single Clip or Batch Matrix](#procedure-a-generate-a-single-clip-or-batch-matrix)
   - [Procedure B: Produce a 15s Silent Reel + ElevenLabs Farsi Cue Sheet](#procedure-b-produce-a-15s-silent-reel--elevenlabs-farsi-cue-sheet)
   - [Procedure C: Bulk-Import a Catalog CSV & Queue an Overnight Batch](#procedure-c-bulk-import-a-catalog-csv--queue-an-overnight-batch)
3. [Page-by-Page UI Reference](#3-page-by-page-ui-reference)
   - [3.1 Templates (`/templates`)](#31-templates-templates)
   - [3.2 Asset Library (`/library`)](#32-asset-library-library)
   - [3.3 Batch & Job Composer (`/compose`)](#33-batch--job-composer-compose)
   - [3.4 GPU Queue (`/queue`)](#34-gpu-queue-queue)
   - [3.5 Gallery & Theatre Triage (`/gallery`)](#35-gallery--theatre-triage-gallery)
   - [3.6 Material Kits (`/material-kits`)](#36-material-kits-material-kits)
   - [3.7 Reels Storyboard & Cue Sheets (`/reels` & `/reels/:id`)](#37-reels-storyboard--cue-sheets-reels--reelsid)
   - [3.8 Scene Boards (`/scene-boards` & `/scene-boards/:id`)](#38-scene-boards-scene-boards--scene-boardsid)
   - [3.9 Film Sequences (`/sequences` & `/sequences/:id`)](#39-film-sequences-sequences--sequencesid)
4. [Reference: 12 Shot Archetypes & 5 Reel Recipes](#4-reference-12-shot-archetypes--5-reel-recipes)
5. [Reference: Bulk CSV Import Format](#5-reference-bulk-csv-import-format)
6. [Troubleshooting & Operational Tips](#6-troubleshooting--operational-tips)

---

## 1. Interface Overview & Global Controls

The persistent top navigation bar appears on every page:

- **Brand & Mode Badge:** `◆ ComfyOrchestrator` plus the server mode badge (e.g. `CoLocated`).
- **Workspace Switcher & Pinned Navigation:**
  - **Studio** (`Compose`, `Library`, `Templates`, `Taxonomies`)
  - **Reel Factory** (`Material Kits`, `Reels`)
  - **Film Studio** (`Scene Boards`, `Sequences`)
  - **Pinned 1-Click Links:** **Gallery** (`/gallery`) and **Queue** (`/queue`) remain visible across every workspace. On narrow viewports (`≤ 960px`), use the `☰` menu button to expand navigation.
- **Server Status & Live Progress Pill (top-right):**
  - **Connection State:** `● Connected` (green), `● Degraded` / `● Unknown` (amber), or `● Disconnected` (red).
  - **Latency & VRAM Readout:** Displays round-trip ping (ms) and GPU free/total VRAM (e.g. `10.5/12 GB free`).
  - **Live Job Pill:** When a job is executing, displays `Running · <pct>% · ETA <time>` and links directly to `/queue`.
  - **Paused Badge:** Appears whenever the GPU queue is paused.
  - **Free VRAM Button:** Calls ComfyUI to unload cached models and free GPU memory without stopping the orchestrator.
- **Live Alerts, Toasts & Confirmations:**
  - **Alerts Banner:** Appears below the top bar for OOM warnings, queue auto-pauses, or worker alerts.
  - **Toast Stack:** Shows non-blocking confirmations, errors, and 5-second **Undo** actions (e.g., after removing a shot from a sequence timeline).
  - **Confirmation Dialogs:** Permanent destructive actions (clearing pending queue, deleting kits, reels, scenes, sequences, assets, or discarding unsaved edits) require explicit confirmation.

---

## 2. Quick-Start Procedures

### Procedure A: Generate a Single Clip or Batch Matrix
1. **Ensure a template is active:** Open **Templates** (`/templates`), drop or load your **Workflow API JSON** and **Descriptor JSON** `.json` files (or paste JSON), click **Validate**, then click **Import & Activate** (or click **Use in Compose →** on an active template).
2. *(Optional for Image-to-Video)* **Upload assets:** Open **Library** (`/library`) and click **Upload Files** (or drag and drop files onto the dropzone).
3. **Compose jobs:** Open **Compose** (`/compose`):
   - Choose **Batch Matrix** (multiple prompts × seeds × input assets) or **Single Job**. Your draft prompt, template, presets, and bound assets persist if you switch tabs.
   - Select your **Workflow Template** from the dropdown.
   - Enter your prompt(s) — in **Batch Matrix** mode, put one prompt variation per line. Use **Cinematography Preset Packs** (`Expand Prompt × Presets` with one-click **Undo Expansion**).
   - Adjust template parameters (steps, resolution, duration, seed mode).
   - If the template has **Input Asset Slots** (e.g., `start_image`), drag assets from the right panel (or from disk) into the slot, or click compatible `+ <slot>` buttons.
   - In Batch Matrix mode, the **Queue Batch (N jobs · ~Xm)** button meters job count and estimated GPU time live (or click **Preview Matrix** for server-side warnings), then click **Queue Batch** (or **Queue Job** in Single Job mode).
4. **Watch progress:** Watch the live progress pill in the top bar or open **Queue** (`/queue`) to see real-time step progress (`Step X / Y (%) · ETA ~Xm Ys`), collapsible batch groups, drag-reorder pending jobs, or pause/cancel.
5. **Review output:** Open **Gallery** (`/gallery`), click any clip to open the shared Theatre modal, and use keyboard shortcuts (`s` Star, `a` Approve, `x` Archive, `Shift+←/→` step ±0.1s, `Ctrl/Cmd+S` save metadata) to shortlist your best takes.

---

### Procedure B: Produce a 15s Silent Reel + ElevenLabs Farsi Cue Sheet
1. **Create a Material Kit:** Open **Material Kits** (`/material-kits`), click **+ New Material Kit** to open the slide-over drawer, and fill out:
   - **Product Name (EN)** (used in English ComfyUI video prompts, e.g., `Calacatta Gold Quartz`).
   - **Product Name (FA)** (used in Farsi voiceover cue sheets and captions, e.g., `کوارتز کالاکاتا گلد`, `dir="auto"`).
   - **Category** (`Glass`, `StoneAndMarble`, `WoodAndFluted`, `WallPanel`, `Flooring`, `MetalAndHardware`, `FabricAndAcoustic`, `Other`).
   - **Preferred Recipe** (`discovery`, `durability`, `transformation`, `architect-spec`, `luxury-rapid`).
   - **Semantic Farsi Claims** (optional, one short phrase each): **Hook Claim**, **Durability Claim**, **Use-Case Claim**, **Luxury Claim**, **Comparison Claim**, plus **Selling Points** (one per line) and **CTA (FA)**.
   - Click **Create Kit**.
2. **Upload Showroom Photos (Recommended for I2V Realism):**
   - On the kit card, choose the target archetype in the **Suggested archetype** dropdown (e.g., `HookMacro — Macro Texture`, `HeroLuxury — Luxury Interior`) and upload a showroom photo via the file picker.
   - Archetype pills with a matching showroom photo display a blue **`I2V`** badge.
3. **Generate Missing Archetype Clips:**
   - In the **Material Kits** header, select your **T2V Template** (required) and optionally an **I2V Template** (when selected, archetypes with showroom photos automatically bind to their photo for Image-to-Video; others fall back to T2V).
   - Select the desired recipe on the kit card and click **Queue Missing Shots**.
   - Wait for the clips to complete on **Queue** (`/queue`). As clips finish, the kit's 12-archetype pill bar turns green (`ready`) and increments its clip count.
4. **Auto-Draft the Storyboard:**
   - On the kit card, click **Auto-Draft 15s Reel**. You are taken directly to `/reels/:id` with 6 recipe-ordered slots populated from your kit's clips.
5. **Refine, Upscale, & Assemble:**
   - Reorder slots with `◀` / `▶`, click **Swap** to open the visual **Clip Picker** modal, click **Preview** on a slot poster to scrub inline and click **Set In** / **Set Out** to capture trims, or edit **Start (s)** / **End (s)** and **Visual Cue Override** directly.
   - *(Optional AI Upscale)* Click **Settings** in the header, select an upscaler workflow in **Upscale template**, and click **Upscale Shortlisted Clips**. Slot badges update from `Raw` → `Upscaling…` → `HD Upscaled` as each clip completes.
   - Keep **Prefer Upscaled** checked and click **Assemble Silent MP4**.
6. **Export:**
   - Preview the silent `1080×1920` MP4 in the **Assembled Silent Reel** player or click **Download MP4**.
   - Review the **ElevenLabs Farsi Cue Sheet** timecodes and click **Copy Prompt** to paste the `<break time="0.2s" />`-annotated narration prompt straight into ElevenLabs.

---

### Procedure C: Bulk-Import a Catalog CSV & Queue an Overnight Batch
1. Open **Material Kits** (`/material-kits`) and click **Import CSV**.
2. Click **Download CSV Template** (UTF-8 with BOM, opens cleanly in Excel) to get the exact column headers and 3 sample rows.
3. Fill in your product catalog (up to hundreds of products) and upload the `.csv` file via the file input in the **Import Material Kits from CSV** modal. Existing kits matching by `Slug` are updated idempotently; new rows are created.
4. Select your **T2V Template** (and optional **I2V Template**) in the header.
5. Tick the checkboxes next to the Material Kits you want to run overnight. The **Overnight Batch** toolbar appears showing the estimated RTX 3080 Ti runtime (`~2.4m` per clip).
6. Set **Max Jobs Cap** (1–500) to limit total GPU jobs, then click **Queue Overnight Batch**.

---

## 3. Page-by-Page UI Reference

### 3.1 Templates (`/templates`)
Manage declarative ComfyUI workflow templates without hardcoding node IDs:
- **Workflow API JSON & Descriptor JSON:** Paste JSON directly or drag-and-drop / load `.json` files via **Drop / Load .json**.
- **Actions:**
  - **Validate:** Checks JSON syntax, node IDs, and binding targets before saving.
  - **Import & Activate:** Saves the template version and marks it active for **Compose**, **Material Kits**, and **Reels**.
  - **Dry-Run Diff:** Previews the exact node parameter writes produced by default bindings.
  - **Check Server:** Verifies that the connected ComfyUI server has the nodes/models required by the template.
  - **Activate / Deactivate:** Toggle `IsActive` per template without affecting queued jobs; inactive templates show an `Inactive` badge and are hidden from **Compose** and **Material Kits** until reactivated.
  - **Bindings Summary & Use in Compose →:** Expand **Bindings Summary** to inspect `prompt`, `seed`, `media`, and parameter bindings, or click **Use in Compose →** (when active) to jump to `/compose` with that template preselected.

### 3.2 Asset Library (`/library`)
Central store for reusable input images, videos, and extracted frames:
- **Filters:** Filter by **All Types** / **Images** / **Videos** / **Audio** and search by filename (`250ms` debounced).
- **Upload:** Click **Upload Files** (multi-file) or drag and drop files onto the dashed dropzone. Uploads are deduplicated by SHA-256.
- **Delete:** Prompts for confirmation before permanently removing an asset.

### 3.3 Batch & Job Composer (`/compose`)
- **Persistent Draft State:** Prompt text, selected template, presets, seed config, and bound asset slots persist in `ComposeDraftService` when navigating to other tabs.
- **Mode Toggle:** Switch between **Batch Matrix** (Cartesian product of prompts × seeds × assets) and **Single Job**.
- **Cinematography Preset Packs:** Expand presets, toggle modifiers, click **Expand Prompt × Presets**, and revert anytime with **Undo Expansion**.
- **Dynamic Parameter Form:** Renders inputs from the template's Descriptor JSON (sliders/numbers with min/max/step, dropdowns for enums, checkboxes for booleans, and **Random N** or **Fixed list** seed modes in Batch Matrix mode).
- **Input Asset Slots:** Accepts drag-and-drop from the right-hand **Asset Drawer** or from disk; incompatible asset types are automatically disabled per slot. Navigating with `?startAssetId=...` auto-selects an I2V/media-binding template.
- **Live Batch Metering:** **Queue Batch (N jobs · ~Xm)** displays live job count and estimated GPU runtime (with a warning badge when `N > 20`); **Preview Matrix** shows server-side warnings.

### 3.4 GPU Queue (`/queue`)
Live execution control backed by SignalR:
- **Toolbar:** Displays queue state (`Running` or `Paused` + pause reason), **Pause Queue** / **Resume Queue**, and **Clear Pending** (confirmation-gated).
- **Active Job Card:** Shows the currently executing job, attempt count (`Attempt X/Y`), seed, live step progress bar (`Step X / Y (%) · ETA ~Xm Ys`), and **Cancel**.
- **Pending List:** Consecutive jobs sharing a `batchId` are grouped under collapsible **Batch · N remaining** headers while preserving drag-and-drop (`⋮⋮`) reordering across the queue.
- **History List:** Shows `Completed`, `Failed` (with `failureKind` and error details), and `Cancelled` jobs, with a **Failed only** filter toggle, **Retry All Failed** (confirmation-gated server-side batch retry via `POST /api/jobs/retry-failed`), and per-job **Retry** / **Delete**.

### 3.5 Gallery & Shared Theatre Triage (`/gallery`)
- **Status Tabs:** 1-click triage tabs for `All`, `Inbox`, `Starred`, `Approved`, `Published`, or `Archived` (with live counts).
- **Compact Filter Bar & Active Chips:** Search prompts/notes, toggle **Media Type** (`All | Video | Still`), and open **Filters (N)** popover for **Tag**, **Collection**, **Material Kit**, **Scene Board**, **Shot Archetype**, **Card Aspect**, and inline **+ Collection** creation. Active popover filters appear as removable chips with **Clear all**.
- **Bulk Selection:** Check multiple clip cards to bulk-**Star**, **Approve**, or **Archive**.
- **Shared Theatre Modal (`Gallery` & `Scene Boards`):** Click any clip card to open full-screen playback with:
  - **Triage & Workflow Loops:** Star, Approve, Publish, Archive, Undo, **Re-run New Seed**, **Extract Frame**, **Promote to I2V Asset**, and **Send to Sequence** (appends directly to a chosen Film Sequence).
  - **Unified Metadata Save & Dirty Guard:** Edit Tags, Note/URL, Material Kit, Shot Archetype, Visual Cue, Scene Board, and Shot Code in one form with a sticky **Save Metadata (Ctrl+S)** button and unsaved-changes confirmation before stepping or closing.
  - **Provenance Panel:** Displays template key/version, seed, prompt, parent clip ID (if rerun), and expandable **Frozen Workflow JSON**.

#### Shared Theatre Keyboard Shortcuts
| Key | Action |
|---|---|
| `j` or `→` | Next clip |
| `k` or `←` | Previous clip |
| `Shift` + `←` / `→` | Step video playback `±0.1s` (pauses playback) |
| `Space` | Play / Pause video |
| `Ctrl/Cmd` + `s` | Save all clip metadata |
| `s` | Mark **Starred** |
| `a` | Mark **Approved** |
| `p` | Mark **Published** |
| `x` | Mark **Archived** |
| `i` | Move back to **Inbox** |
| `z` | Undo last status change |
| `r` | **Re-run** with a new seed |
| `f` | **Extract Frame** to Library |
| `?` | Toggle keyboard shortcut help |
| `Esc` | Close Theatre modal |

### 3.6 Material Kits (`/material-kits`)
- **Slide-Over Create / Edit Drawer:** Click **+ New Material Kit** (or **Edit** on a kit card) to configure English/Farsi names (`dir="auto"`), Category, Preferred Recipe, 5 Semantic Farsi Claims, Selling Points, and CTA.
- **Filter Bar & Legend:** Search kits by EN/FA name or slug, filter by **Category** or **Readiness** (`All Readiness`, `Missing Shots`, `Reel Ready`), and view the inline legend for archetype pill states (`Required by recipe`, `Clip ready`, `I2V photo bound`).
- **Header Controls:** **Import CSV**, **T2V Template** (filtered to non-I2V templates), and **I2V Template** (filtered to `i2v` templates).
- **Overnight Batch Bar:** Appears when ≥ 1 kit checkbox is ticked; lets you cap **Max Jobs** (1–500), shows estimated RTX 3080 Ti hours, and queues via **Queue Overnight Batch**.
- **Kit Cards:** 12-archetype readiness bar, showroom photo uploader, recipe picker, **Queue Missing Shots**, and **Auto-Draft 15s Reel**.

### 3.7 Reels Storyboard & Cue Sheets (`/reels` & `/reels/:id`)
- **Left Sidebar (Reel Drafts):** Lists all Reel drafts with title, status (`Draft`, `Assembling`, `Ready`, `Failed`), slot count, and duration. Switching drafts prompts if there are **Unsaved changes**.
- **Header & Settings Bar:** Primary actions (**Save Slots**, **Assemble Silent MP4**, **Delete**) stay visible; click **Settings** to access **New Draft w/ Recipe**, **Upscale template**, **Upscale Shortlisted Clips**, and **Prefer Upscaled**.
- **Storyboard Strip (6 Slots):** Reorder with `◀` / `▶`, click **Swap** for the cursor-paged visual **Clip Picker** modal (`Load more` for large catalogs), click **Preview** on a slot poster for inline `<video>` playback with **Set In** / **Set Out** trim capture, or edit trims and **Visual Cue Override** (`dir="auto"`).
- **Output Grid (when Ready):** Silent `1080×1920` MP4 player + **Download Silent MP4**, and `dir="auto"` **ElevenLabs Farsi Cue Sheet** with **Copy ElevenLabs Prompt**.

### 3.8 Scene Boards (`/scene-boards` & `/scene-boards/:id`)
- **Slide-Over Drawer & Scenes List:** Click **+ New Scene** to create a scene board (`SC01`, aspect profile, time of day, synopsis).
- **Lookbook Subjects:** Add `Character`, `Location`, `Prop`, or `LightingRig` prompt anchors with optional reference images.
- **Shot & Mood-Board Exploration:** Enter shot prompts, expand all presets via **Show all (N)**, and queue T2I/T2V/I2V explorations.
- **Mood Board Grid:** Click any generated still or video take to open the shared **Theatre** modal for triage, frame extraction, or **Send to Sequence**.

### 3.9 Film Sequences (`/sequences` & `/sequences/:id`)
- **Slide-Over Drawer & Sequence List:** Click **+ New Sequence** to create an animatic timeline (optionally seeded from a Scene Board) with `16:9`, `2.39:1`, `1.85:1`, or `9:16` output profile.
- **Header, Settings & Dirty Guard:** **Save Timeline**, **Assemble Animatic MP4**, and **Delete** stay in the primary row; **Settings** toggles output profile, scale mode (`Fit / Letterbox` vs `Fill / Crop`), **Burn-In Slate**, **Prefer Upscaled**, and **Upscale Video Shots**. Unsaved changes are guarded on draft switches and route navigation.
- **Pacing Bar & Timeline Shots:** Proportional **pacing bar** visualizes shot durations at a glance. Click **+ Add Shot** or **Swap** to use the visual **Clip Picker** modal, click **Preview** for inline **Set In** / **Set Out** trimming, reorder with `◀` / `▶`, or remove shots with a 5-second **Undo** toast.
- **NLE Handoff:** Export `.otio` (Resolve/Premiere), `.edl` (CMX 3600), Shot-List JSON, and assembled Animatic MP4.

---

## 4. Reference: 12 Shot Archetypes & 5 Reel Recipes

### 12 Shot Archetypes
1. `HookMacro` — Macro handheld tilt / close-up texture
2. `HeroLuxury` — Slow architectural dolly toward backlit installation
3. `PovDemo` — First-person touch / light-reflection test
4. `EdgeStrength` — Rim-lit edge thickness & structural build quality
5. `SwatchGrid` — Overhead flat-lay finish & color-tone grid
6. `AmbientCloser` — Serene twilight architectural push-in
7. `DramaticReveal` — Light-beam / shadow-sweep reveal
8. `TortureTest` — Durability stress test (scratch, water, or heat)
9. `MaterialCompare` — Split-frame vs. conventional material comparison
10. `BeforeAfterSpace` — Raw room vs. finished installation contrast
11. `HandPickSwatch` — Curated swatch selection on an architect's desk
12. `DetailInstall` — Precision joinery, mitered corner, or hardware fit

### 5 Rotating 15s Reel Recipes
| Recipe ID | Name | Default 6-Slot Sequence |
|---|---|---|
| `discovery` | *99% Don't Know* | `HookMacro` → `HeroLuxury` → `PovDemo` → `EdgeStrength` → `SwatchGrid` → `AmbientCloser` |
| `durability` | *Durability & Myth-Buster* | `TortureTest` → `EdgeStrength` → `MaterialCompare` → `DetailInstall` → `HeroLuxury` → `AmbientCloser` |
| `transformation` | *Space Transformation* | `BeforeAfterSpace` → `DramaticReveal` → `PovDemo` → `HandPickSwatch` → `HeroLuxury` → `AmbientCloser` |
| `architect-spec` | *Architect's Spec* | `DramaticReveal` → `DetailInstall` → `EdgeStrength` → `SwatchGrid` → `HeroLuxury` → `AmbientCloser` |
| `luxury-rapid` | *Rapid Luxury Loop* | `HookMacro` → `HandPickSwatch` → `HeroLuxury` → `PovDemo` → `DramaticReveal` → `HookMacro` |

> **Semantic Claim Mapping:** Slot 0 always prioritizes `HookClaimFa` so every recipe opens with a scroll-stopping hook, while subsequent slots map to `DurabilityClaimFa`, `UseCaseClaimFa`, `LuxuryClaimFa`, `ComparisonClaimFa`, and `CtaTextFa` without repeating claims across beats.

---

## 5. Reference: Bulk CSV Import Format

Download the live template anytime via **Material Kits → Import CSV → Download CSV Template** (`GET /api/material-kits/import-template.csv`).

Supported columns:
- `NameEn` *(required)* — English product name used in ComfyUI prompts
- `NameFa` — Persian product name used in cue sheets & captions
- `Slug` — Unique identifier for idempotent updates (auto-generated from `NameEn` if omitted)
- `Category` — `Glass`, `StoneAndMarble`, `WoodAndFluted`, `WallPanel`, `Flooring`, `MetalAndHardware`, `FabricAndAcoustic`, or `Other`
- `PreferredRecipeId` — `discovery`, `durability`, `transformation`, `architect-spec`, or `luxury-rapid`
- `HookClaimFa`, `DurabilityClaimFa`, `UseCaseClaimFa`, `LuxuryClaimFa`, `ComparisonClaimFa` — Dedicated Farsi semantic beat claims
- `SellingPoints` — Pipe-separated (`|`) or semicolon-separated (`;`) fallback selling points
- `CtaTextFa` — Closing Persian call-to-action
- `DefaultAspectRatio` — Defaults to `9:16`

---

## 6. Troubleshooting & Operational Tips

- **GPU Out of Memory (OOM):** The queue worker automatically detects ComfyUI OOM errors, requests ComfyUI to free VRAM, and retries up to `MaxOomRetries`. You can also click **Free VRAM** in the top bar anytime.
- **Queue Auto-Paused:** After consecutive failures (`AutoPauseAfterConsecutiveFailures`), the queue pauses automatically and raises an alert banner so the GPU isn't flooded. Inspect the failed job on **Queue** (`/queue`), fix the template/parameter, click **Retry**, and click **Resume Queue**.
- **Duplicate-Free Upscaling:** **Upscale Shortlisted Clips** only queues clips whose status is `None` or `Failed` — clicking it again skips clips already `Queued`, `Running`, or `Ready`, and upscaled files are stored separately without cluttering your Gallery with duplicate clips.
- **Silent Video Guarantee:** Assembled Reels always strip audio (`-an`) and output `1080×1920` `yuv420p` H.264 MP4s ready for Instagram Reels + external ElevenLabs Persian voiceover mixing.
- **Persian (Farsi) Encoding:** Always save CSV files as **UTF-8** (or **UTF-8 with BOM** for Excel) so Persian characters render cleanly in Material Kits and ElevenLabs cue sheets.

---

## 7. Dynamic Taxonomies (`/taxonomies`)

Under **Studio → Taxonomies**, you can manage creative classifications across both **Reel Factory** and **Film Studio** without touching code:
- **Shot Archetypes** (`shot-archetype`): Add new video shot types with custom `{name}` / `{cue}` prompt templates, visual cue summaries, Farsi RTL caption stubs, and semantic claim slots.
- **Material Categories** (`material-category`): Add new interior material verticals with custom texture prompt cues.
- **Preset Categories** (`preset-category`) & **Lookbook Kinds** (`lookbook-kind`): Extend Film Studio's cinematography preset axes and SceneBoard continuity subject types.
- **Non-Destructive Defaults & Packs:** System defaults (`IsSystem = true`) can be edited or deactivated (`IsActive = false`) without ever being overwritten on restart. Click **Sync Defaults** (`POST /api/taxonomies/seed-defaults`) to restore any missing system defaults non-destructively, or use **Export JSON** / **Import JSON** (`GET /api/taxonomies/export`, `POST /api/taxonomies/import`) to share taxonomy packs.

