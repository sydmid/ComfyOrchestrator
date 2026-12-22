# Production Templates & Use-Case Handbook

A step-by-step practical guide to authoring, validating, importing, and running the **10 essential production templates** across every workspace in **ComfyOrchestrator** (`/templates`, `/library`, `/compose`, `/gallery`, `/scene-boards`, `/sequences`, `/material-kits`, `/reels`, and `/node-editor`).

> **Reference Fixture Catalog:** [`web/e2e/fixtures/production-templates.ts`](../web/e2e/fixtures/production-templates.ts)  
> **End-to-End Audit Spec:** [`web/e2e/production-scenarios-audit.spec.ts`](../web/e2e/production-scenarios-audit.spec.ts)  
> **Backend Descriptor Schema:** [`src/ComfyOrchestrator.Application/Features/Templates/TemplateDescriptorModels.cs`](../src/ComfyOrchestrator.Application/Features/Templates/TemplateDescriptorModels.cs)  
> **Runtime Binder & Transforms:** [`src/ComfyOrchestrator.Application/Features/Templates/TemplateBinder.cs`](../src/ComfyOrchestrator.Application/Features/Templates/TemplateBinder.cs)

---

## 1. How ComfyOrchestrator Templates Work

Every ComfyOrchestrator template pairs two JSON artifacts with **zero hardcoded ComfyUI node IDs in C# or Angular**:

1. **ComfyUI Workflow (API Format JSON):** Exported from ComfyUI via **Dev Mode → Save (API Format)**. Each top-level key is a node ID mapping to `{ "class_type": "...", "inputs": { ... } }`. *(UI-format `{ "nodes": [...], "links": [...] }` JSON is rejected.)*
2. **Template Descriptor (`schemaVersion: 1` JSON):** Declaratively describes:
   - `key` (`a-z0-9-`, unique slug), `kind` (`t2v | i2v | r2v | other`), `displayName`
   - `defaultsSource` (`"workflow"` or `"descriptor"`)
   - `constants[]` — fixed values injected into node inputs (e.g. `filename_prefix`)
   - `bindings[]` — typed user parameters (`text`, `string`, `int`, `float`, `bool`, `enum`, `seed`, `media`) with `constraints`, `media.accepts`, `media.cardinality`, `targets[]` (including optional `transforms[]`), and `ui` grouping hints
   - `computed[]` — derived fields (`size`, `frames`, `format`) computed from virtual parameters whose `targets` are `[]`
   - `progress.primaryNodes[]` — which sampler node(s) drive live step `%` and ETA
   - `outputs[]` — one or more outputs (`Video` / `Image`), `historyKeys`, `extensions`, `pick` (`"last"` | `"all"`), and `primary`

### Supported `computed` & `transforms` Ops (`TemplateBinder.cs`)
- **`computed[].op`:** `size` (`aspect`, `megapixels`, `multipleOf`), `frames` (`duration`, `fps`, `snapMultiple`, `plus`), `format` (`template`)
- **`targets[].transforms[].op`:** `scale`, `offset`, `round`, `floor`, `ceil`, `clamp`, `snap` (`multipleOf`, `plus`, `mode`), `map`, `format`, `toString`, `toInt`, `toFloat`, `toBool`

---

## 2. Step-by-Step: How to Add a Template in the UI (`/templates`)

You can import any template via **Smart Paste**, **Raw JSON**, or the **Visual Builder**:

### Method A — Smart Paste (Fastest for AI-Generated Descriptors)
1. Go to **Studio → Templates** (`/templates`).
2. Click **Smart Paste** to open the **Smart Paste AI Response** modal.
3. Paste a 4-section Markdown response containing:
   - `### 1. Workflow API JSON` (` ```json ... ``` `)
   - `### 2. Descriptor JSON` (` ```json ... ``` `)
   - `### 3. Version Notes`
   - `### 4. Binding Check Table`
4. Confirm the green badges light up (**`✓ Workflow`**, **`✓ Descriptor`**, **`✓ Version Notes`**).
5. Click **Extract & Fill** — all three fields auto-populate.

### Method B — Raw JSON + Visual Builder + Live Preview
1. Paste or drop your API-format JSON into **1. ComfyUI Workflow (API Format)**.
   - Confirm the green badge says **`✓ Valid API JSON · N nodes found`**.
2. Paste your descriptor into **2. Parameter Bindings (Descriptor)** (or click **Visual Builder** to edit parameters visually, add labels/types/required toggles, and map targets from workflow node dropdowns).
3. In the right-hand Assistant panel, open **Live `/compose` Preview** to verify how every slider, dropdown, media slot, and text box will render.
4. Return to **Raw JSON** if needed, add optional **Version Notes**, and click **Validate**.
5. Click **Import & Activate**.

### Post-Import Safety Verification (Always Do These 3 Checks)
1. **Dry-Run (`tpl-dryrun-btn`):** Inspect the resolved diff table — verify `computed` outputs (`width`, `height`, `length`), `constants`, and `transforms` produce exact expected numbers.
2. **Check Server (`tpl-check-server-btn`):** Checks `/object_info` on the connected ComfyUI server to verify all node `class_type`s and model files exist.
3. **Smoke Test (`tpl-smoke-test-btn`):** Runs an ephemeral clamped 4-step render without mutating saved defaults or polluting Gallery `Inbox` (ingests as `Archived` tagged `smoke-test`).

---

## 3. Catalog of the 10 Production Templates

*(All 10 fixtures use MockComfy-executable node classes for automated testing. Swap `class_type`s and node IDs to your real ComfyUI nodes when deploying to your live GPU server.)*

| # | Key | Kind | Output(s) | Key Contract Features Demonstrated |
|---|---|---|---|---|
| **1** | `prod-t2v-studio` | `t2v` | `Video` | Virtual inputs (`aspect_ratio`, `megapixels`, `duration` w/ `targets: []`), `computed` `size` (`multipleOf: 16`) + `frames` (`snapMultiple: 4, plus: 1`), `constants` (`5.filename_prefix`) |
| **2** | `prod-i2v-fl2v` | `i2v` | `Video` | Required `start_image` + optional `end_image` (`media: Image`), `defaultsSource: "descriptor"` |
| **3** | `prod-video-upscale-2x` | `other` | `Video` | `source_video` (`media: Video`), `upscale_model` (`enum` w/ `constraints.values`), `denoise` w/ `clamp` transform (`0.05..0.6`) |
| **4** | `prod-t2i-concept-batch` | `other` | `Image` (`pick: "all"`) | Multi-image concept still batch (`batch_size`), `computed` `size`, `pick: "all"` to ingest all images in the batch |
| **5** | `prod-multi-ref-r2v` | `r2v` | `Video` | Multi-slot `char_refs` (`cardinality: { min: 1, max: 3 }`) mapped via `targets[].index` (`0`, `1`, `2`) |
| **6** | `prod-video-character-swap` | `r2v` | `Video` | Dual media (`source_video` Video + `replacement_image` Image), `target_subject` string, `computed` `size` & `frames` |
| **7** | `prod-audio-lipsync` | `i2v` | `Video` | Mixed media (`start_image` Image + `voice_audio` Audio), verifies non-image extensions flow cleanly |
| **8** | `prod-v2v-relight-revision` | `other` | `Video` | `source_video` Video, `strength` w/ chained transforms (`scale` `×100` → `snap` `multipleOf: 5`), `progress.primaryNodes: ["3"]` |
| **9** | `prod-image-upscale-4x` | `other` | `Image` | `source_image` Image, `sharpness` w/ `round` transform, **no `prompt` binding** |
| **10** | `prod-dual-output-video-poster` | `t2v` | `Video` (primary) + `Image` (poster) | Regex `constraints.pattern` (`^[a-z0-9_]+$`) on `tag`, 2 entries in `outputs[]`, plus **`v2` drift variant** renaming `tag` → `clip_tag` and adding `mood` |

### Key Template Design Patterns (Copy-Paste Recipes)

#### Pattern A — Virtual Aspect/MP/Duration → Computed `size` & `frames`
Keep `targets: []` on `aspect_ratio`, `megapixels`, and `duration`, then wire them into `computed[]`:
```json
{
  "computed": [
    {
      "name": "size",
      "op": "size",
      "inputs": { "aspect": "aspect_ratio", "megapixels": "megapixels" },
      "args": { "multipleOf": 16 },
      "targets": [
        { "ref": "2.width", "from": "width" },
        { "ref": "2.height", "from": "height" }
      ]
    },
    {
      "name": "frames",
      "op": "frames",
      "inputs": { "duration": "duration" },
      "args": { "fps": 24, "snapMultiple": 4, "plus": 1 },
      "targets": [{ "ref": "2.length", "from": "frames" }]
    }
  ]
}
```

#### Pattern B — Multi-Reference Image Binding (`cardinality > 1`)
Use `targets[].index` so the binder maps uploaded images positionally (`0`, `1`, `2`):
```json
{
  "name": "char_refs",
  "label": "Character Refs",
  "type": "media",
  "required": true,
  "media": { "accepts": ["Image"], "cardinality": { "min": 1, "max": 3 } },
  "targets": [
    { "ref": "4.image", "index": 0 },
    { "ref": "6.image", "index": 1 },
    { "ref": "7.image", "index": 2 }
  ]
}
```

#### Pattern C — Chained Numeric Transforms (`scale` → `snap` / `clamp` / `round`)
```json
{
  "ref": "3.strength_steps",
  "transforms": [
    { "op": "scale", "args": { "by": 100 } },
    { "op": "snap", "args": { "multipleOf": 5, "mode": "round" } }
  ]
}
```

#### Pattern D — Testing Template Version Drift (`v1 → v2`)
Import a second template with the **exact same `key`** (`prod-dual-output-video-poster`), incrementing schema changes (e.g., renaming `tag` → `clip_tag` and adding `mood`). `TemplateService` automatically increments `version` to `2`, deactivates `v1`, and lets saved `/node-editor` graphs upgrade safely without breaking existing runs.

---

## 4. Step-by-Step Production Use-Case Workflows

### Use Case 1 — Frame Capture from Video → 4× Image Upscale (`/library` → `/compose`)
1. Open **Studio → Library** (`/library`) and upload a `.mp4` video (plus optional `.png` and `.wav` assets).
2. Click the video tile to open the **`media-chrome` Source Monitor**.
3. Step frame-by-frame using **`,` / `.`** (or transport buttons).
4. Click **Capture Frame to Library** — FFmpeg extracts a lossless frame linked via `DerivedFromAssetId` / `DerivedAtMs`. *(Capturing the exact same frame twice deduplicates safely by SHA-256.)*
5. Click **Use in Template →** on the post-capture banner:
   - Single-slot template (`prod-image-upscale-4x`) jumps directly to `/compose` with `source_image` bound.
   - Multi-slot template (`prod-i2v-fl2v`) offers inline **`Start Image`** / **`End Image`** buttons.
6. Switch `/compose` to **Single Job** (or configure a sweep in **Batch Matrix**) and click **Queue Job**.

### Use Case 2 — Multi-Reference R2V & Dual-Output Jobs (`/compose`)
1. Open **Studio → Compose** (`/compose`) and pick `prod-multi-ref-r2v`.
2. In the right-hand asset panel, click **`+ char_refs`** on 2–3 images to populate the multi-image slot.
3. Add prompt variations and cinematography preset chips (`<app-preset-picker>`), then queue.
4. For `prod-dual-output-video-poster`, enter a lowercase alphanumeric/underscore `tag` matching `^[a-z0-9_]+$` (invalid tags fail validation immediately) and queue to ingest outputs into `/gallery`.

### Use Case 3 — Film Studio Concept-to-Animatic (`/scene-boards` → `/sequences`)
1. Create a Scene Board (e.g. `SC01`, `9:16`, `24fps`) under **Film Studio → Scene Boards**.
2. Add a **Lookbook Subject** (`Pick Existing Asset` to bind your hero reference PNG). On a second scene (`SC02`), use **Reuse from Scene** to share the same continuity anchor.
3. Expand the **Beat Sheet**, paste script lines (1 per line), click **Split Script** (`+10` auto-numbering: `SC01_010`, `SC01_020`, `SC01_030`), select a **T2I/T2V template with zero required media inputs** (e.g. `prod-t2i-concept-batch`), and click **Enqueue Beats**.
4. Optionally click **Import External Take** to upload a local `.mp4` directly onto a shot lane (bound to hidden `__external-import`).
5. Review takes via **2-Up A/B Compare**, bulk-approve via `Shift+Click`, or click **Animate (I2V)** with `prod-i2v-fl2v` (preserving `sceneBoardId` + `shotCode`).
6. Click **Cut Sequence from Scene ↗** to open `/sequences/:id`, refine trim/hold on the magnetic timeline, run **Upscale Shots** with `prod-video-upscale-2x`, click **Assemble Animatic**, and export **`.OTIO (Absolute)`**, **`.OTIO (Relative)`**, **`.EDL (CMX 3600)`**, or **`Shot-List JSON`**.

### Use Case 4 — Reel Factory Silent Vertical Reel (`/material-kits` → `/reels`)
1. Under **Reel Factory → Material Kits**, create a kit with bilingual EN/FA names, `HookClaimFa`, selling points, and CTA, and attach a showroom photo for automatic I2V binding.
2. Queue missing archetype clips with `prod-i2v-fl2v` and auto-draft a Reel (`/reels/:id`).
3. Select `prod-video-upscale-2x` in the Reel settings bar, run **Upscale Shortlisted Clips**, toggle **`PreferUpscaled`**, and assemble the `1080×1920` silent (`-an`) MP4 + UTF-8 ElevenLabs Farsi cue sheet.

### Use Case 5 — Library Video Revision Pipeline with Deterministic Caching (`/node-editor`)
1. From `/library`, click **Node Editor** on a video tile to open `/node-editor?sourceAssetId=<id>`.
2. Build the chain: `source.asset` (`media`) → `media.trim` (`video`) → `prod-v2v-relight-revision` (`source_video` → `video`) → `prod-video-upscale-2x` (`source_video` → `video`) → `sink.save_asset` (`media`).
3. Click **Auto-Layout** (left-to-right Dagre), set fixed seeds, and click **Run All**.
   - Runs sequentially on the depth-1 GPU queue (`1` GPU job at a time); FFmpeg nodes run on an isolated CPU semaphore.
   - Intermediate clips are archived (`pipeline-intermediate`) so `/gallery` stays uncluttered.
4. Click **Run All** a second time unchanged → upstream GPU nodes show **`⚡ Cached`** and submit **0** new GPU prompts.
5. Tweak only `prod-video-upscale-2x` (e.g. change `seed` or `denoise`) and click **Run From Selected** (`Shift+Enter`) → upstream nodes remain **`Cached`** while only the upscaler + sink re-render.

### Use Case 6 — Mixed-Media Character Swap & Audio Lip-Sync (`/node-editor`)
- **Character Swap:** Wire `source.asset` (Video) → `source_video` + `source.asset` (Image) → `replacement_image` on `prod-video-character-swap` → `prod-video-upscale-2x` → `sink.save_asset`.
- **Audio Lip-Sync:** Wire `source.asset` (Image) → `start_image` + `source.asset` (Audio `.wav`/`.mp3`) → `voice_audio` on `prod-audio-lipsync` → `sink.save_asset` (or `media.assemble` for silent `-an` concatenation).
- Click **Inspect** on any completed/cached node to launch the full-resolution `LibraryPreviewModal` or `ClipTheatre`.

### Use Case 7 — Domain-Scoped Pipelines (`Film` vs. `Reels` Isolation)
- **Film Studio:** Click **Open Pipeline** from `/scene-boards/:id` or `/sequences/:id` (`/node-editor?scope=film&...`). Only Film nodes (`Lookbook`, `Scene Board`, `Scene Take`, `Sequence Clip`) appear; zero Reel nodes exist in the DOM.
- **Reel Factory:** Click **Open Pipeline** from `/material-kits/:id` or `/reels/:id` (`/node-editor?scope=reels&...`). Only Reel nodes (`Material Kit`, `Reel Slot`) appear; zero Film nodes exist in the DOM.
- Reloading the page preserves `?scope=film|reels` in the URL and active workspace highlight.

### Use Case 8 — Failure Recovery & Template Version Drift (`/node-editor`)
- **Failure Isolation:** When a mid-graph GPU node fails, downstream nodes immediately transition to **`Blocked`** (zero orphan `Pending` jobs). Fix the underlying issue (and use the global **Queue Health Banner** if auto-paused), then click **`Resume`** on the failed node to keep cached upstream outputs and finish downstream nodes.
- **Version Drift:** When a newer active version of a template is imported in `/templates`, reopening an older graph surfaces a drift indicator and **`Upgrade to vN`** action in the Right Inspector.
- **Ergonomics:** Use `Tab` / `Space` / `Shift+A` for **Quick-Add**, drag a wire to empty canvas for socket-filtered Quick-Add + auto-wire, `Ctrl+D` to duplicate, `M` to bypass intermediate nodes, `Ctrl+Z` / `Ctrl+Shift+Z` for 50-step Undo/Redo, **Map** for minimap, **Snap** for 16px grid, and **Export / Import** for `.json` portability.

---

## 5. Known Gotchas Discovered During Audit (Quick Reference)

These real behaviors were observed in our 10-scenario Playwright audit — keep them in mind when authoring or testing templates:

1. **Templates without a `prompt` binding on `/compose`:** `compose.page.ts` currently injects `prompt` into Single Job payloads unconditionally, causing `HTTP 400 Unknown parameter 'prompt'` on prompt-less workflows like `prod-image-upscale-4x`. *(Planned fix: send `prompt` only when declared in `descriptor.bindings`.)*
2. **Default template selection on Film Studio Beat Sheet & Film Pipeline Adapter:** When both `i2v` and `kind: "other"` T2I templates are active, alphabetical order picks `prod-i2v-fl2v` first, causing `start_image required` errors when no Lookbook image exists. Manually select your T2I/T2V template (`prod-t2i-concept-batch` or `prod-t2v-studio`) until the auto-picker fix lands.
3. **MockComfy `/object_info` & Dual Outputs:**
   - MockComfy's `/object_info` registers `MockTextEncode`, `MockSampler`, `MockLoadImage`, `MockEmptyLatentVideo`, `MockSaveVideo`, `MockSaveImage`, `MockUNETLoader`, and `MockDecodeAndSaveVideo` — templates using `MockLoadVideo` / `MockLoadAudio` execute on `POST /prompt` but are flagged as unknown nodes by **Check Server**.
   - MockComfy emits **1 output node per job** (`MockSaveImage` takes precedence over `MockSaveVideo` in `MockComfyWorker.cs:57-59`), so dual-output workflows should be validated end-to-end against real ComfyUI for simultaneous `Video` + `Image` extraction.
4. **Audio / No-Thumbnail Assets in `/node-editor`:** Selecting an Audio asset currently triggers `GET /api/assets/{id}/thumb` (`404`). *(Planned fix: check `asset.thumbUrl` before rendering `<img>`.)*
5. **Required `prompt` without a default in `/node-editor`:** Adding a `template.run` node whose `prompt` binding has `required: true` and no `default` leaves it empty — fill in the prompt in the Right Inspector (or set a default in the descriptor) before clicking **Run All**.
