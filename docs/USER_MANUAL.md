# ComfyOrchestrator — User Manual & Procedures Guide

**ComfyOrchestrator** is a local-first studio web workstation for orchestrating ComfyUI image and video generation queues, pre-visualizing and rough-cutting **short films & animatics** (**Film Studio**), and producing **15-second silent `1080×1920` Instagram Reels** paired with **timecoded ElevenLabs Farsi voiceover cue sheets** (**Reel Factory**).

---

## Table of Contents

1. [Interface Overview & Global Queue Health](#1-interface-overview--global-queue-health)
2. [Quick-Start Procedures](#2-quick-start-procedures)
   - [Procedure A: Discover Server Models, Smoke-Test a Template & Run a Batch Matrix](#procedure-a-discover-server-models-smoke-test-a-template--run-a-batch-matrix)
   - [Procedure B: Produce a 15s Silent Reel + ElevenLabs Farsi Cue Sheet (Reel Factory)](#procedure-b-produce-a-15s-silent-reel--elevenlabs-farsi-cue-sheet-reel-factory)
   - [Procedure C: Bulk-Import a Catalog CSV & Queue an Overnight Batch](#procedure-c-bulk-import-a-catalog-csv--queue-an-overnight-batch)
   - [Procedure D: Storyboard, Triage Dailies & Cut an NLE Film Sequence (Film Studio)](#procedure-d-storyboard-triage-dailies--cut-an-nle-film-sequence-film-studio)
3. [Page-by-Page UI Reference](#3-page-by-page-ui-reference)
   - [3.1 Templates, Server Discovery & Smoke Tests (`/templates`)](#31-templates-server-discovery--smoke-tests-templates)
   - [3.2 Asset Library (`/library`)](#32-asset-library-library)
   - [3.3 Batch & Job Composer (`/compose`)](#33-batch--job-composer-compose)
   - [3.4 GPU Queue & Auto-Pause Recovery (`/queue`)](#34-gpu-queue--auto-pause-recovery-queue)
   - [3.5 Gallery, Screening Room & 2-Up A/B Compare (`/gallery`)](#35-gallery-screening-room--2-up-ab-compare-gallery)
   - [3.6 Material Kits (`/material-kits`)](#36-material-kits-material-kits)
   - [3.7 Reels Storyboard & Cue Sheets (`/reels` & `/reels/:id`)](#37-reels-storyboard--cue-sheets-reels--reelsid)
   - [3.8 Scene Boards, Beat Sheets & Dailies Triage (`/scene-boards` & `/scene-boards/:id`)](#38-scene-boards-beat-sheets--dailies-triage-scene-boards--scene-boardsid)
   - [3.9 Film Sequences & Rough-Cut Workstation (`/sequences` & `/sequences/:id`)](#39-film-sequences--rough-cut-workstation-sequences--sequencesid)
   - [3.10 Universal Node-Based Pipeline Editor (`/node-editor`)](#310-universal-node-based-pipeline-editor-node-editor)
4. [Reference: 12 Shot Archetypes & 5 Reel Recipes](#4-reference-12-shot-archetypes--5-reel-recipes)
5. [Reference: Bulk CSV Import Format](#5-reference-bulk-csv-import-format)
6. [Troubleshooting & Operational Tips](#6-troubleshooting--operational-tips)
7. [Dynamic Taxonomies (`/taxonomies`)](#7-dynamic-taxonomies-taxonomies)

---

## 1. Interface Overview & Global Queue Health

The persistent top navigation shell appears on every page:

- **Brand & Mode Badge:** `◆ ComfyOrchestrator` plus the connected server mode badge (e.g., `CoLocated` or `Mock`).
- **Workspace Switcher & Pinned Navigation:**
  - **Studio** (`Compose`, `Library`, `Pipelines`, `Templates`, `Taxonomies`)
  - **Reel Factory** (`Material Kits`, `Reels`)
  - **Film Studio** (`Scene Boards`, `Sequences`)
  - **Pinned 1-Click Links:** **Gallery** (`/gallery`) and **Queue** (`/queue`) stay accessible across every workspace. On viewports `≤ 960px`, click `☰` to expand navigation.
- **Server Status & Live Progress Pill (top-right):**
  - **Connection State:** `● Connected` (green), `● Degraded` / `● Unknown` (amber), or `● Disconnected` (red).
  - **Latency & VRAM Readout:** Displays round-trip ping (ms) and free/total GPU VRAM (e.g., `10.5/12 GB free`).
  - **Live Job Pill:** While rendering, displays `Running · <pct>% · ETA <time>` and links straight to `/queue`.
  - **Free VRAM Button:** Tells ComfyUI to unload cached models and reclaim GPU memory without stopping the queue service.
- **Global Queue Health & Recovery Banner:**
  - Whenever the queue is paused—especially after **auto-pausing on consecutive GPU/node failures**—a global diagnostic banner appears across `/scene-boards`, `/sequences`, `/queue`, and Studio pages.
  - Displays the exact **root cause** (failed workflow template, shot code, failure category, and ComfyUI error summary) along with one-click recovery buttons:
    - **Retry Failed & Resume:** Re-queues the failed job, resets the failure streak counter, and resumes execution in one click.
    - **Resume Only:** Unpauses the queue and resets the failure streak without re-running the failed job.
    - **Inspect in Queue:** Jumps directly to `/queue` filtered to inspect full job diagnostics.
- **Toasts & Confirmations:**
  - **Toast Stack:** Non-blocking confirmations, errors, and 5-second **Undo** actions (e.g., after removing a shot from a sequence timeline).
  - **Confirmation Dialogs:** Permanent destructive actions (clearing pending queue, deleting kits/reels/scenes/sequences/assets, or discarding unsaved edits) require explicit confirmation.

---

## 2. Quick-Start Procedures

### Procedure A: Discover Server Models, Smoke-Test a Template & Run a Batch Matrix
1. **Inspect your connected ComfyUI server:** Open **Templates** (`/templates`) and click **Discover Connected Server** to view installed pipelines (`MiniMax H3`, `Wan 2.1/2.2`, `LTX-Video`, `Flux`, `SDXL`), UNETs, CLIPs, VAEs, LoRAs, and samplers reported live by ComfyUI.
2. **Import & verify a workflow template:**
   - Drop or load your ComfyUI **API-format Workflow JSON** and **Descriptor JSON** (or build bindings with the visual workbench), click **Validate**, and click **Import & Activate**.
   - On the saved Template Card, click **Check Server** to verify node classes, dynamic combo shapes, and exact model filenames, then click **▶ Smoke Test (4-step)** to run a fast, low-step front-of-queue test render. Watch the inline preview directly on the Template Card (smoke-test renders are automatically archived so they never clutter your Gallery Inbox).
3. **Compose jobs:** Open **Compose** (`/compose`):
   - Choose **Batch Matrix** (prompts × seeds × input assets) or **Single Job**.
   - Pick your verified **Workflow Template**, enter one prompt variation per line, and optionally apply **Cinematography Preset Packs** (`Expand Prompt × Presets` with 1-click **Undo Expansion**).
   - Drag reference media into **Input Asset Slots** if using I2V/R2V, check the live **Queue Batch (N jobs · ~Xm)** meter, and click **Queue Batch**.
4. **Monitor & triage:** Track real-time step progress and ETA in the topbar or `/queue`, then review completed clips in **Gallery** (`/gallery`).

---

### Procedure B: Produce a 15s Silent Reel + ElevenLabs Farsi Cue Sheet (Reel Factory)
1. **Create a Material Kit:** Open **Material Kits** (`/material-kits`), click **+ New Material Kit**, and enter **Product Name (EN)**, **Product Name (FA)** (`dir="auto"`), **Category**, **Preferred Recipe**, optional **Semantic Farsi Claims** (`Hook`, `Durability`, `Use-Case`, `Luxury`, `Comparison`), **Selling Points**, and **CTA (FA)**.
2. **Upload Showroom Photos (Recommended for I2V Realism):** Pick the target archetype on the kit card and upload a showroom photo; ready archetypes display a blue **`I2V`** badge.
3. **Generate Missing Archetype Clips:** Select your **T2V Template** (and optional **I2V Template**) in the header, choose a recipe, and click **Queue Missing Shots**.
4. **Auto-Draft, Refine & Assemble:** Click **Auto-Draft 15s Reel** to open `/reels/:id` with 6 populated slots. Trim or swap clips, optionally run **Settings → Upscale Shortlisted Clips**, and click **Assemble Silent MP4**.
5. **Deliver:** Download the silent `1080×1920` MP4 and click **Copy Prompt** on the **ElevenLabs Farsi Cue Sheet** to paste the timecoded narration script directly into ElevenLabs.

---

### Procedure C: Bulk-Import a Catalog CSV & Queue an Overnight Batch
1. Open **Material Kits** (`/material-kits`) → **Import CSV** → **Download CSV Template** (UTF-8 with BOM for Excel).
2. Populate your catalog rows and upload the `.csv` file (existing kits matching by `Slug` update idempotently).
3. Select **T2V** / **I2V** templates, tick the kits to run, set **Max Jobs Cap** (1–500) on the **Overnight Batch** bar, and click **Queue Overnight Batch**.

---

### Procedure D: Storyboard, Triage Dailies & Cut an NLE Film Sequence (Film Studio)
1. **Create a Scene Board:** Open **Scene Boards** (`/scene-boards`), click **+ New Scene**, and choose your **Scene #** (e.g., `SC04`), **Aspect Profile** (`9:16` Vertical, `16:9` HD, `2.39:1` CinemaScope, or `1.85:1` Flat), **Target FPS** (`24` or `30`), **Title**, **Synopsis**, and optional location/palette notes.
2. **Lock Continuity in the Lookbook Strip:** Add recurring `Character`, `Location`, `Prop`, or `LightingRig` subjects (uploading a reference image, picking an existing scene asset, or clicking **Reuse from Another Scene** to clone a character/location in one click).
3. **Break Down Shots in the Beat Sheet:**
   - Click **Expand Full Beat Sheet** on the composer bar.
   - Paste your multi-line shot list (or `|`-separated beats) and click **Split Script Lines into Beats**—shots are automatically numbered `SC04_010`, `SC04_020`, `SC04_030` (`+10` steps so insert shots like `SC04_015` fit cleanly later).
   - Toggle multiple **Lookbooks** (e.g., Character + Location) and **Cinematography** chips per beat, choose seed count (`×2` or `×3` for variations), and click **Queue Beat Sheet**.
   - *(Optional)* Click **⬆ Import External Take** in the scene header to drop external camera plates, Blender playblasts, or reference renders directly into a shot lane.
4. **Watch Live Lanes & Triage Dailies:**
   - Dashed aspect-aware **Rendering** placeholder cards appear inside each ascending shot lane (`SC04_010` → `SC04_020` → …) with live step progress and ETA, turning into playable take cards as they finish.
   - Click any shot with multiple variations and press **`c`** (or click **⊞ Compare A/B**) to play Take A and Take B side-by-side in lockstep and pick the winner (`✓ Pick A` / `✓ Pick B`).
   - Use **`Shift+Click`** on take checkboxes to range-select across lanes and bulk-approve via the sticky **Bulk Toolbar**.
5. **Cut & Preview Your Sequence:**
   - Click **Cut Sequence from Scene ↗** to open the smart preview drawer: shots appear in ascending story order with the best `Approved` (or `Starred`) take pre-selected and any unapproved shots flagged. Click **Create Rough Cut →**.
   - On `/sequences/:id`, press **`Space`** in the top **Program Monitor** for **Instant Rough Cut** playback across mixed stills and trimmed video clips—no FFmpeg wait required.
   - Drag clips to reorder or drag left/right clip edges on the **Magnetic Timeline** to fine-tune trims, swap alternate takes from the right-hand **Clip Inspector**, then click **Assemble Animatic MP4** or export **`.OTIO`** / **`.EDL`** directly into DaVinci Resolve or Premiere Pro.

---

## 3. Page-by-Page UI Reference

### 3.1 Templates, Server Discovery & Smoke Tests (`/templates`)
Manage declarative ComfyUI workflow templates with live server verification:
- **Discover Connected Server Wizard:** Reads `/object_info` from the active ComfyUI server to list detected model architectures (`MiniMax H3`, `Wan 2.1/2.2`, `LTX-Video`, `Flux`, `SDXL`), installed UNETs, CLIPs, VAEs, Checkpoints, LoRAs, and sampler/scheduler options so you can confirm model filenames before importing.
- **Trust Badges:** Each saved template displays clear provenance badges (`Mock Fixture` vs. `Live Workflow`, `Active` / `Inactive`, and `Server Verified` or `Incompatible` after checking).
- **Deep `Check Server` Diagnostics:** Validates not only node classes (`missingClasses`), but also required node inputs (`missingInputs`), modern ComfyUI V3 dynamic combo input shapes, and exact model filenames (`missingModels`) against the connected server.
- **1-Click `▶ Smoke Test (4-step)`:** Schedules a non-destructive, low-step (`4` steps, minimum frames) validation job at the front of the pending queue **without altering your saved template JSON** or interrupting a running GPU render. Once finished, an inline preview renders right inside the Template Card while storing the test clip under `Archived` (`smoke-test` tag) so your Gallery `Inbox` stays clean.
- **Import, Dry-Run & Visual Builder:** Drag-and-drop `.json` files, inspect **Dry-Run Diff** parameter writes, toggle **Activate / Deactivate**, and jump straight to `/compose` via **Use in Compose →**.

### 3.2 Asset Library (`/library`)
Central store for reusable input images, motion-reference videos, audio references, and extracted frames:
- Filter by **All Types** / **Images** / **Videos** / **Audio** and search by filename (`250ms` debounced).
- Multi-file upload or drag-and-drop with automatic SHA-256 deduplication and confirmation-gated deletion.
- **Source Monitor (`media-chrome`) & FFmpeg Frame Capture:** Click any video/image tile to inspect it in the preview modal. Step video frame-by-frame with `,` / `.` and click **Capture Frame to Library** (`POST /api/assets/{id}/capture-frame`) to save a lossless frame with full provenance (`DerivedFromAssetId` / `DerivedAtMs`).
- **Schema-Driven Template Handoff:** Click **Use in Template** to pick any active template accepting that media type and jump straight to `/compose` pre-bound to the asset, or click **Open in Node Editor** to launch a pre-wired revision pipeline at `/node-editor?sourceAssetId=<id>`.

### 3.3 Batch & Job Composer (`/compose`)
- **Persistent Draft State:** Prompt lines, selected template, presets, seed modes, and bound asset slots persist across tab switches.
- **Cinematography Preset Packs:** Categorized chips (`Framing & Lens`, `Camera Movement`, `Lighting & Film Stock`, `Custom`) with hover camera metadata, custom preset manager (create/edit/delete/JSON export & import), and **Expand Prompt × Presets** + **Undo Expansion**.
- **Scene Context Preservation:** Promoting a still (`Animate (I2V)` or Theatre `Use in Compose →`) carries `sceneBoardId`, `shotCode`, and `lookbookSubjectId` into `/compose` so generated I2V clips land straight back in the right shot lane on your Scene Board.

### 3.4 GPU Queue & Auto-Pause Recovery (`/queue`)
- **Toolbar & Recovery Banner:** Shows queue state (`Running` or `Paused` + root-cause banner), **Retry Failed & Resume**, **Pause / Resume Queue**, and confirmation-gated **Clear Pending**.
- **Active Job Card:** Real-time step progress bar (`Step X / Y (%) · ETA ~Xm Ys`), attempt counter, seed, and **Cancel**.
- **Pending & History Lists:** Collapsible **Batch · N remaining** groups with drag-and-drop (`⋮⋮`) priority reordering, **Failed only** history filter, and server-side **Retry All Failed**.

### 3.5 Gallery, Screening Room & 2-Up A/B Compare (`/gallery`)
- **Status Tabs & Aspect-Aware Cards:** Triage across `All`, `Inbox`, `Starred`, `Approved`, `Published`, and `Archived` with `Card Aspect` framing (`Auto`, `9:16`, `16:9`, `2.39:1`, `1.85:1`, `1:1`) that preserves vertical and scope compositions without awkward cropping.
- **Screening Room (`ClipTheatreComponent`):** Shared across `/gallery` and `/scene-boards`, featuring:
  - **Shuttle & Frame Step Bar:** `-1f` / `+1f` frame-accurate stepping (`Shift+←/→`), `0.5×` / `1×` / `2×` playback rate buttons (or press `l` to cycle shuttle speeds).
  - **Shot Version Stack Strip:** When viewing a take that shares a `Shot Code` with other takes, a bottom version bar (`v1 · Inbox`, `v2 · Approved`, …) lets you flip between takes instantly or launch **⊞ Compare A/B (`c`)**.
  - **2-Up Lockstep A/B Compare (`ClipAbCompareComponent`):** Side-by-side synchronized playback (`Space` plays/pauses both panes together, shared scrubber seeks both in lockstep). Click **✓ Pick A (Approve)** (key `1`) or **✓ Pick B (Approve)** (key `2`), with an optional **Archive non-selected take on pick** checkbox.
  - **Domain-Aware Inspector:** Automatically prioritizes **Film Scene Board & Shot Code** when opened on Film Studio clips (collapsing Reel Factory fields into a secondary drawer) and prioritizes **Material Kit & Archetype** in Reel Factory.

#### Screening Room & A/B Compare Keyboard Shortcuts
| Key | Action |
|---|---|
| `Space` | Play / Pause video (or both panes in 2-up A/B Compare) |
| `j` or `→` / `k` or `←` | Next / Previous take |
| `l` | Cycle shuttle speed (`1×` → `1.5×` → `2×` → `0.5×`) |
| `Shift` + `←` / `→` | Step `±1` exact frame (`1 / fps`) |
| `c` | Open **2-Up A/B Take Comparison** |
| `1` / `2` *(in A/B Compare)* | Approve Take A / Approve Take B |
| `a` / `s` / `p` / `x` / `i` | Mark **Approved** / **Starred** / **Published** / **Archived** / **Inbox** |
| `z` | Undo last status change |
| `r` / `f` | **Re-run** with new seed / **Extract Frame** to Library |
| `Ctrl/Cmd` + `S` | Save metadata changes |
| `?` / `Esc` | Toggle shortcut help / Close modal |

### 3.6 Material Kits (`/material-kits`)
Bilingual EN/FA interior-design material catalog with slide-over Create/Edit drawer, EN/FA search, Category & Readiness filters, 12-archetype coverage bar, showroom photo I2V uploader, UTF-8 CSV bulk importer, and **Overnight Batch** scheduler.

### 3.7 Reels Storyboard & Cue Sheets (`/reels` & `/reels/:id`)
6-slot vertical (`9:16`) Reel editor with inline slot preview & `Set In`/`Set Out` trim capture, selective **Upscale Shortlisted Clips**, silent `1080×1920` 30fps MP4 assembly, and `dir="auto"` ElevenLabs Farsi voiceover cue sheet.

### 3.8 Scene Boards, Beat Sheets & Dailies Triage (`/scene-boards` & `/scene-boards/:id`)
Visual pre-visualization workbench for scenes, continuity references, and dailies:
- **Rich Scene Header:** Displays scene number/title, aspect profile (`9:16`, `16:9`, `2.39:1`, `1.85:1`), target FPS, time of day, location & palette chips, clickable pills for linked Film Sequences, **⬆ Import External Take**, **Cut Sequence from Scene ↗**, and **Edit Scene**.
- **Visual Lookbook Strip:** Horizontal reference cards (`Character`, `Location`, `Prop`, `LightingRig`) with thumbnail, prompt anchor preview, inline **Edit**, **Use in Prompt**, **Pick Existing Asset**, and **Reuse from Another Scene** (clones recurring characters/locations across scenes).
- **Collapsible Beat Bar & Full Beat Sheet:**
  - Auto-expanded when a scene has `0` takes so you can start generating immediately, and auto-collapsed once dailies exist so the Shot & Take Board stays front-and-center (click the bar header, **Presets (N)**, or **Expand Full Beat Sheet** anytime).
  - **Quick Mode:** Base Workflow + optional I2V Workflow, Shot Code, Lookbook selector, multi-line prompts with **Auto-number multi-line shots (+10)** toggle, categorized **Cinematography Preset Packs**, and **Live Combined Prompt Preview** showing exact `lookbook anchor + prompt + presets` concatenation.
  - **Full Beat Sheet Mode:** Paste script lines to **Split Script Lines into Beats**, edit per-row shot codes (`SC01_010`, `SC01_020`, **Auto-Number (+10)**), toggle **multiple Lookbooks** and **Cinematography** chips per shot, set per-beat variation count (`×N`), and click **Queue Beat Sheet**.
- **Import External Take Modal:** Upload external images or MP4 clips with a Shot Code, initial status (`Approved` default), optional Lookbook link, description, and director note. Imported media is probed via FFprobe and placed directly into your shot lane with an `Imported` badge.
- **Shot & Take Board:**
  - Groups takes into **ascending natural story-order lanes** (`SC04_005` → `SC04_010` → `SC04_020` → `SC04_100`, with `Story ↑ | Newest` and `By Shot | Flat Grid` toggles) plus `All | Stills | Video | Approved` filters.
  - Renders **live dashed Rendering / Queued placeholder cards** inside each shot lane with step progress bars and ETA.
  - **Aspect Framing & Safe Guides:** Adapts automatically to the board's aspect ratio (with a quick aspect preview override and **Guides** button for 90% action-safe / 80% title-safe overlays).
  - **Multi-Select & Sticky Bulk Toolbar:** Tick take checkboxes (supports **`Shift+Click`** range selection and **Select All**) to **Approve**, **Star**, **# Auto-Number Shots (+10)**, **⊞ Compare A/B**, **Cut Sequence from Selected ↗**, or **Archive** in one batch. Multi-take lanes also expose 1-click **⊞ Compare A/B** and **Approve Shot (N)** actions.
  - **Animate (I2V) & Scene Assets Tray:** Image takes feature a 1-click **Animate (I2V)** button that promotes the still to a Scene Asset and opens `/compose` pre-bound with your scene, shot code, and I2V template.
- **Smart `Cut Sequence from Scene ↗` Drawer:** Previews all shots in ascending story order, automatically picks the best take per shot (`Approved` → `Starred` → latest), warns if any shots lack an approved take (with an **Approved takes only** filter), and creates + opens the rough cut in one click.

### 3.9 Film Sequences & Rough-Cut Workstation (`/sequences` & `/sequences/:id`)
An NLE-inspired rough-cut and animatic assembly workspace:
- **Header & Settings:** Shows linked **`← Scene SCxx`** back-link, output profile/scale/FPS badges, assembly status, **Settings** (`Title`, linked `Scene Board`, `Output Profile`, `Target FPS`, `Fit / Letterbox` vs. `Fill / Crop`, `Burn-In Slate`, `Prefer Upscaled`, and `Upscale Video Shots`), **Save Timeline**, and **Assemble Animatic MP4**. Failed assemblies show a persistent diagnostic error banner.
- **Top-Left Program Monitor:**
  - Dynamically framed to the sequence's aspect ratio (`9:16` vertical, `2.39:1` scope, `1.85:1` flat, `16:9` HD) with toggleable **Safe Guides**.
  - **Instant Rough Cut Mode:** Plays your ordered timeline **immediately in the browser**—seamlessly advancing across concept **Stills** (honoring `Still Hold` duration) and **Video** clips (honoring `Trim In`–`Trim Out` with background next-clip preloading) with live SMPTE non-drop timecode (`HH:MM:SS:FF`), shuttle speed toggle (`1×`/`1.5×`/`2×`/`0.5×`), and **`[I] Set In`** / **`Set Out [O]`** live trim marking.
  - **Assembled Animatic MP4 Mode:** Automatically activates once FFmpeg assembly reaches `Ready` (and you can toggle back to **Instant Rough Cut** anytime as you keep editing).
- **Top-Right Contextual Clip Inspector:**
  - Inspects the currently selected shot: resolution, active duration, source length, **Shot Code**, and **Director Note / Slate Caption**.
  - **Alternate Takes Switcher:** When the linked Scene Board has multiple takes for the same `Shot Code`, switch takes directly from a dropdown—if you swap in a shorter alternate take, `Trim Out` automatically clamps to a valid duration.
  - Visual active-trim range bar + frame-accurate **Trim In (s)** / **Trim Out (s)** inputs for video shots, or a **Still Hold Duration (s)** slider for concept stills.
- **Lower Workspace — Magnetic Timeline & Storyboard Grid:**
  - **Magnetic Timeline (`V1 SILENT`):** Proportional horizontal track with scrubbable timecode ruler & red playhead, **drag-and-drop shot reordering**, **draggable left/right clip edge handles** for visual trimming/hold resizing, alternate-take badges (`N takes ▾`), and quick `Preview` / `Swap` / `Dup` / `◀` / `▶` / `×` controls (with 5-second **Undo** toast on removal).
  - **Storyboard Grid Toggle:** Switches the lower deck to a clean, aspect-aware visual card grid without form clutter.
- **Complete NLE Handoff Bar:**
  - **Export .OTIO (Absolute):** OpenTimelineIO JSON with `file:///` media URIs for local DaVinci Resolve / Premiere Pro workstations.
  - **Export .OTIO (Relative):** Portable OpenTimelineIO JSON with relative media paths for shared/team drives.
  - **Export .EDL (CMX 3600):** Frame-accurate non-drop timecode edit decision list.
  - **Shot-List JSON** & **Download Animatic MP4**.

#### Film Sequences NLE Keyboard Shortcuts
| Key | Action |
|---|---|
| `Space` | Play / Pause Instant Rough Cut |
| `k` | Pause playback |
| `l` | Cycle shuttle speed (`1×` → `1.5×` → `2×` → `0.5×`) |
| `i` / `o` | Mark **Trim In** / **Trim Out** at current playhead on selected video shot |
| `←` / `→` | Select previous / next shot on timeline |
| `Ctrl/Cmd` + `S` | Save timeline |
| `Esc` | Close open drawer or picker |

### 3.10 Universal Node-Based Pipeline Editor (`/node-editor`)
Multi-step DAG pipeline studio built on `@foblex/flow` that works seamlessly across **Generic / Library revisions**, **Film Studio**, and **Reel Factory** with strict domain isolation:
- **Entry Points:**
  - **Studio → Pipelines (`/node-editor`):** Blank canvas, saved graphs, or built-in starter templates.
  - **Library & Gallery:** **Open in Node Editor** (on tiles, `LibraryPreviewModal`, post-capture banner, and Gallery `ClipTheatre`) pre-wires a revision graph bound to the selected asset or clip.
  - **Film Studio (`?scope=film`):** **Open Pipeline** from `/scene-boards/:id` or `/sequences/:id` exposes only Film context/sink nodes (`Lookbook`, `Scene Board`, `Scene Take`, `Sequence Clip`) with zero Reel Factory leakage.
  - **Reel Factory (`?scope=reels`):** **Open Pipeline** from `/material-kits/:id` or `/reels/:id` exposes only Reel context/sink nodes (`Material Kit`, `Reel Slot`) with zero Film Studio leakage.
- **Execution, Smart Caching & Recovery:**
  - Runs sequentially on the depth-1 GPU queue (`1` GPU job at a time); FFmpeg nodes (`Frame Capture`, `Trim`, silent `-an` `Assemble`) run on an isolated CPU semaphore.
  - Deterministic input-hash caching shows a **`Cached`** badge and skips re-rendering unchanged upstream nodes on subsequent runs.
  - Use **Run All**, **Run From Selected**, **Run Up To Selected**, **Cancel**, and **Fix & Resume From Here** on any failed node (downstream dependents are safely marked `Blocked`).
  - Intermediate clips are archived with tag `pipeline-intermediate` so `/gallery` stays uncluttered while final sink outputs land in `Inbox`, Scene Boards, Sequences, or Reel slots.
- **Inline Previews & Full-Res Inspection:** Completed/cached nodes show static matte thumbnails (no `<video>` elements on the canvas). Click **Inspect** on a node or in the Right Inspector to open the full-resolution `LibraryPreviewModal` or `ClipTheatre`.
- **Ergonomics & Import/Export:** Toolbar includes **Undo / Redo** (50-entry cap), **Auto-Layout** (left-to-right Dagre), **Fit**, **Map** (toggleable minimap), **Snap** (16px grid), **Export** (`.json`), and **Import** (file drop or JSON paste).

#### Node Editor Keyboard Shortcuts
*(Ignored when typing in inputs/textareas/selects, focused on buttons/links, or while modals are open.)*
| Key | Action |
|---|---|
| `Tab` / `Space` *(on canvas)* or `Shift`+`A` | Open searchable **Quick-Add** palette |
| Drag wire → empty canvas | Open socket-filtered **Quick-Add** & auto-wire compatible input |
| `Ctrl/Cmd` + `D` | Duplicate selected node(s) (copies internal edges) |
| `M` | Bypass / Mute selected intermediate node(s) (blocked on `source.*` / `sink.*`) |
| `Del` / `Backspace` | Delete selected node(s) or edge |
| `Ctrl/Cmd` + `Z` / `Ctrl/Cmd` + `Shift` + `Z` (`Ctrl`+`Y`) | Undo / Redo |
| `Ctrl/Cmd` + `Enter` | Run entire pipeline (`Full`) |
| `Shift` + `Enter` | Run from selected node (`FromNode`) |
| `Esc` | Close Quick-Add or clear selection |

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

- **GPU Out of Memory (OOM):** The queue worker automatically detects ComfyUI OOM errors, asks ComfyUI to free VRAM, and retries up to `MaxOomRetries`. You can also click **Free VRAM** in the top bar anytime.
- **Queue Auto-Paused Banner:** After consecutive failures (`AutoPauseAfterConsecutiveFailures`), the queue pauses automatically and displays the **Global Queue Health Banner** showing the exact workflow, shot code, and ComfyUI error. Fix the workflow/model issue (or run **Check Server** on `/templates`), then click **Retry Failed & Resume** right on the banner.
- **Smoke-Testing New Workflows Safely:** Before queuing a 10-shot scene batch on a newly imported ComfyUI workflow, click **▶ Smoke Test (4-step)** on `/templates`. It validates end-to-end GPU execution in seconds without modifying your saved step/frame defaults or cluttering your Gallery Inbox.
- **Duplicate-Free Upscaling:** **Upscale Shortlisted Clips** (`/reels`) and **Upscale Video Shots** (`/sequences`) only queue clips whose upscale status is `None` or `Failed`, attaching the HD file directly to the existing clip without creating duplicate Gallery items.
- **Silent Video Guarantee:** Both **Reels** (`1080×1920` @ 30fps) and **Film Sequence Animatics** (`16:9`, `2.39:1`, `1.85:1`, `9:16`) always strip audio (`-an`) and output `yuv420p` H.264 MP4s verified by FFprobe.
- **Persian (Farsi) Encoding:** Always save CSV files as **UTF-8** (or **UTF-8 with BOM** for Excel) so Persian characters render cleanly in Material Kits and ElevenLabs cue sheets.

---

## 7. Dynamic Taxonomies (`/taxonomies`)

Under **Studio → Taxonomies**, manage creative classifications across both **Reel Factory** and **Film Studio** without touching code:
- **Shot Archetypes** (`shot-archetype`): Add or customize video shot types with `{name}` / `{cue}` prompt templates, visual cue summaries, Farsi RTL caption stubs, and semantic claim slots.
- **Material Categories** (`material-category`): Add interior material verticals with custom texture prompt cues.
- **Preset Categories** (`preset-category`) & **Lookbook Kinds** (`lookbook-kind`): Extend Film Studio's cinematography preset axes and Scene Board continuity subject types.
- **Non-Destructive Defaults & Packs:** System defaults (`IsSystem = true`) can be edited or deactivated (`IsActive = false`) without ever being overwritten on restart. Click **Sync Defaults** to restore missing defaults non-destructively, or use **Export JSON** / **Import JSON** to share taxonomy packs.
