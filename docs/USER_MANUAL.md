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
4. [Reference: 12 Shot Archetypes & 5 Reel Recipes](#4-reference-12-shot-archetypes--5-reel-recipes)
5. [Reference: Bulk CSV Import Format](#5-reference-bulk-csv-import-format)
6. [Troubleshooting & Operational Tips](#6-troubleshooting--operational-tips)

---

## 1. Interface Overview & Global Controls

The persistent top navigation bar appears on every page:

- **Brand & Mode Badge:** `◆ ComfyOrchestrator` plus the server mode badge (e.g. `CoLocated`).
- **Primary Navigation Tabs:**
  - **Compose** (`/compose`) — Build single jobs or Cartesian batch matrices.
  - **Queue** (`/queue`) — Monitor live GPU progress, reorder pending jobs, pause/resume, and retry failures.
  - **Gallery** (`/gallery`) — Browse, filter, and triage generated clips in a full-screen Theatre modal.
  - **Library** (`/library`) — Manage reusable uploaded images, videos, and extracted frames.
  - **Templates** (`/templates`) — Import, validate, dry-run, and test ComfyUI workflow templates.
  - **Material Kits** (`/material-kits`) — Manage interior-design products, showroom photos, CSV imports, and 12-archetype coverage.
  - **Reels** (`/reels`) — Edit 6-slot storyboards, selectively upscale clips, assemble silent `1080×1920` MP4s, and copy ElevenLabs Farsi prompts.
- **Server Status Pill (top-right):**
  - **Connection State:** `● Connected` (green), `● Degraded` / `● Unknown` (amber), or `● Disconnected` (red).
  - **Latency & VRAM Readout:** Displays round-trip ping (ms) and GPU free/total VRAM (e.g. `10.5/12 GB free`).
  - **Paused Badge:** Appears whenever the GPU queue is paused.
  - **Free VRAM Button:** Calls ComfyUI to unload cached models and free GPU memory without stopping the orchestrator.
- **Live Alerts Banner:** Appears directly below the top bar for OOM warnings, queue auto-pauses, or worker alerts. Click `×` to dismiss an alert.

---

## 2. Quick-Start Procedures

### Procedure A: Generate a Single Clip or Batch Matrix
1. **Ensure a template is active:** Open **Templates** (`/templates`), paste your **Workflow API JSON** and **Descriptor JSON**, click **Validate**, then click **Import & Activate**.
2. *(Optional for Image-to-Video)* **Upload assets:** Open **Library** (`/library`) and click **Upload Files** (or drag and drop files onto the dropzone).
3. **Compose jobs:** Open **Compose** (`/compose`):
   - Choose **Batch Matrix** (multiple prompts × seeds × input assets) or **Single Job**.
   - Select your **Workflow Template** from the dropdown.
   - Enter your prompt(s) — in **Batch Matrix** mode, put one prompt variation per line.
   - Adjust template parameters (steps, resolution, duration, seed mode).
   - If the template has **Input Asset Slots** (e.g., `image`), drag assets from the right panel (or from disk) into the slot, or click assets to add them.
   - In Batch Matrix mode, click **Preview Matrix** to inspect the exact job count, then click **Queue Batch** (or **Queue Job** in Single Job mode).
4. **Watch progress:** Open **Queue** (`/queue`) to see real-time step progress (`Step X / Y`), drag-reorder pending jobs, or pause/cancel.
5. **Review output:** Open **Gallery** (`/gallery`), click any clip to open Theatre mode, and use keyboard shortcuts (`s` Star, `a` Approve, `x` Archive) to shortlist your best takes.

---

### Procedure B: Produce a 15s Silent Reel + ElevenLabs Farsi Cue Sheet
1. **Create a Material Kit:** Open **Material Kits** (`/material-kits`) and fill out the left-hand form:
   - **Product Name (EN)** (used in English ComfyUI video prompts, e.g., `Calacatta Gold Quartz`).
   - **Product Name (FA)** (used in Farsi voiceover cue sheets and captions, e.g., `کوارتز کالاکاتا گلد`).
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
   - Reorder slots with `◀` / `▶`, swap alternate takes via the **Clip** dropdown, adjust **Start (s)** / **End (s)** trims, or customize **Visual Cue Override**.
   - *(Optional AI Upscale)* Select an upscaler workflow in the **Upscale template** dropdown and click **Upscale Shortlisted Clips**. Slot badges update from `Raw` → `Upscaling…` → `HD Upscaled` as each clip completes.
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
- **Workflow API JSON:** Exported in ComfyUI's *Save (API Format)* JSON.
- **Descriptor JSON (Parameter Bindings):** Declares `key`, `version`, `displayName`, `kind` (`T2v`, `I2v`, `R2v`, `Other`), and `bindings` (`prompt`, `seed`, `media`, `int`, `float`, `enum`, `bool`, plus `video_path` for video upscalers).
- **Actions:**
  - **Validate:** Checks JSON syntax, node IDs, and binding targets before saving.
  - **Import & Activate:** Saves the template version and marks it active for **Compose**, **Material Kits**, and **Reels**.
  - **Dry-Run Diff:** Previews the exact node parameter writes produced by default bindings.
  - **Check Server:** Verifies that the connected ComfyUI server has the nodes/models required by the template.

### 3.2 Asset Library (`/library`)
Central store for reusable input images, videos, and extracted frames:
- **Filters:** Filter by **All Types** / **Images** / **Videos** / **Audio** and search by filename.
- **Upload:** Click **Upload Files** (multi-file) or drag and drop files onto the dashed dropzone. Uploads are deduplicated by SHA-256.
- **Delete:** Removes an asset from the Library.

### 3.3 Batch & Job Composer (`/compose`)
- **Mode Toggle:** Switch between **Batch Matrix** (Cartesian product of prompts × seeds × assets) and **Single Job**.
- **Workflow Template Picker:** Lists all active templates (`displayName`, `version`, `kind`).
- **Dynamic Parameter Form:** Renders inputs from the template's Descriptor JSON (sliders/numbers with min/max/step, dropdowns for enums, checkboxes for booleans, and **Random N** or **Fixed list** seed modes in Batch Matrix mode).
- **Input Asset Slots:** Appears when the template declares `media` bindings; accepts drag-and-drop from the right-hand **Asset Drawer** or directly from disk.
- **Preview Matrix & Queue Batch / Queue Job:** Computes exact job counts and warnings before enqueueing.

### 3.4 GPU Queue (`/queue`)
Live execution control backed by SignalR:
- **Toolbar:** Displays queue state (`Running` or `Paused` + pause reason), **Pause Queue** / **Resume Queue**, and **Clear Pending**.
- **Active Job Card:** Shows the currently executing job, attempt count (`Attempt X/Y`), seed, live step progress bar (`Step X / Y (%)`), and **Cancel**.
- **Pending List:** Drag the `⋮⋮` handle to reorder pending jobs in the queue, or click **Cancel** to remove a pending job.
- **History List:** Shows `Completed`, `Failed` (with `failureKind` and error details), and `Cancelled` jobs, with **Retry** and **Delete** actions.

### 3.5 Gallery & Theatre Triage (`/gallery`)
- **Status Tabs:** Filter clips by `All`, `Inbox`, `Starred`, `Approved`, `Published`, or `Archived` (with live counts).
- **Filter Toolbar:** Search prompts/notes, filter by **Tag**, **Collection**, **Material Kit**, or **Shot Archetype**, and click **+ Collection** to create a new collection.
- **Bulk Selection:** Check multiple clip cards to bulk-**Star**, **Approve**, or **Archive**.
- **Theatre Modal:** Click any clip card to open full-screen playback with:
  - **Triage & Workflow Loops:** Star, Approve, Publish, Archive, Undo, **Re-run New Seed**, and **Extract Frame** (saves a frame to Library as a reusable asset).
  - **Tags & Notes:** Comma-separated tags and social caption/URL notes.
  - **Reel Factory Tagging:** Assign/reassign a clip's **Material Kit**, **Shot Archetype**, and **Visual cue summary for ElevenLabs**, then click **Save Reel Tag**.
  - **Provenance Panel:** Displays template key/version, seed, prompt, parent clip ID (if rerun), and expandable **Frozen Workflow JSON**.

#### Gallery Theatre Keyboard Shortcuts
| Key | Action |
|---|---|
| `j` or `→` | Next clip |
| `k` or `←` | Previous clip |
| `Space` | Play / Pause video |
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
- **Left Panel (Create / Edit Kit):** Configure English/Farsi names, Category, Preferred Recipe, 5 Semantic Farsi Claims (`Hook`, `Durability`, `UseCase`, `Luxury`, `Comparison`), Selling Points, and CTA.
- **Header Controls:**
  - **Import CSV** button (opens CSV modal with **Download CSV Template** + file upload).
  - **T2V Template** selector (required for queueing).
  - **I2V Template** selector (optional; when set, showroom-photo-matched archetypes automatically route through I2V).
- **Overnight Batch Bar:** Appears when ≥ 1 kit checkbox is ticked; lets you cap **Max Jobs** (1–500), shows estimated RTX 3080 Ti hours, and queues via **Queue Overnight Batch**.
- **Kit Cards:**
  - **12-Archetype Readiness Bar:** Highlights archetypes required by the selected recipe (`required`), shows green when ≥ 1 clip exists (`ready`), and shows a blue **`I2V`** badge when a showroom photo is bound.
  - **Swatch / Showroom Photo Uploader:** Pick a **Suggested archetype** and upload an image directly to the kit.
  - **Recipe Picker + Actions:** **Queue Missing Shots** and **Auto-Draft 15s Reel**.

### 3.7 Reels Storyboard & Cue Sheets (`/reels` & `/reels/:id`)
- **Left Sidebar (Reel Drafts):** Lists all Reel drafts with title, status (`Draft`, `Assembling`, `Ready`, `Failed`), slot count, and duration.
- **Header Actions:**
  - **Re-draft Recipe** picker + **New Draft w/ Recipe** (creates a fresh draft from the same Material Kit using a different recipe).
  - **Upscale template** dropdown + **Upscale Shortlisted Clips** (idempotently queues AI upscale jobs for clips in the storyboard that are not yet `Ready`/`Queued`/`Running`).
  - **Prefer Upscaled** checkbox (defaults to checked; tells FFmpeg to use upscaled clip files whenever `HD Upscaled` is ready).
  - **Save Slots**, **Assemble Silent MP4**, and **Delete**.
- **Storyboard Strip (6 Slots):**
  - Each slot card displays its `#Order`, `ShotArchetype`, and upscale badge (`Raw`, `Upscaling…`, `HD Upscaled`, or `Failed`).
  - Reorder with `◀` / `▶`, swap between alternate generated clips in the **Clip** dropdown, edit **Start (s)** / **End (s)** trims (live total duration updates in the header badge), and edit **Visual Cue Override**.
- **Output Grid (when Ready):**
  - **Assembled Silent Reel:** `1080×1920` @ 30fps `yuv420p` silent MP4 player (`0` audio streams) + **Download MP4**.
  - **ElevenLabs Farsi Cue Sheet:** Timecoded beat table (`MM:SS.d–MM:SS.d`, Archetype, max Farsi word budget at `2.6 words/sec`, Visual Clue, Selling Point), full ElevenLabs narration prompt with `<break time="0.2s" />` markers, 5–7 word RTL caption stubs, and **Copy Prompt**.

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
