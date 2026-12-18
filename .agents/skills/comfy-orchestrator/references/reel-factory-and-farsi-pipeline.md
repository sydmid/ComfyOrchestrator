# Reel Factory & Farsi Cue Sheet Pipeline

## Material Kits API (`Features/MaterialKits/MaterialKitEndpoints.cs`)
- `POST /api/material-kits` — Create kit (`NameEn`, `NameFa`, `Slug?`, `Category?`, `PreferredRecipeId?`, `SellingPoints?`, `HookClaimFa?`, `DurabilityClaimFa?`, `UseCaseClaimFa?`, `LuxuryClaimFa?`, `ComparisonClaimFa?`, `CtaTextFa?`, `DefaultAspectRatio`).
- `GET /api/material-kits` — List kits with 12-archetype readiness `coverage` counts, `i2vReadyArchetypes`, `coveredArchetypes`, `totalArchetypes` (`12`), `totalClips`, `assetCount`.
- `GET /api/material-kits/{id}` / `PUT /api/material-kits/{id}` / `DELETE /api/material-kits/{id}`.
- `POST /api/material-kits/{id}/enqueue-kit` — Enqueues missing (or all) archetypes using `recipeId` (defaults to `kit.PreferredRecipeId ?? "discovery"`) or explicit `archetypes[]`, generating prompts via `ArchetypePromptLibrary`. Supports optional `i2vTemplateId` + `i2vFallbackToAnyKitImage` (default `true`) for smart I2V showroom-photo auto-binding (binds matching `SuggestedArchetype` image or falls back to any kit image, else T2V), returning `i2vCount` and `t2vCount`.
- `GET /api/material-kits/import-template.csv` — UTF-8 BOM CSV template with 3 sample interior-design rows.
- `POST /api/material-kits/import-csv` — Accepts `multipart/form-data` (`file`), JSON `{ csvText }`, or raw CSV body (`MaterialKitCsvHelper.cs`); idempotent upsert by `Slug`.
- `POST /api/material-kits/enqueue-bulk` — Accepts `{ kitIds[], workflowTemplateId, i2vTemplateId?, i2vFallbackToAnyKitImage?, seedsPerArchetype, maxTotalJobs, onlyMissingArchetypes }`; enforces `maxTotalJobs` cap (1..500) for controlled overnight runs and returns `i2vCount`/`t2vCount`.

## Shot Archetypes, Material Categories & Dynamic Taxonomies
- Built-in defaults (`12` `ShotArchetype`s, `8` `MaterialCategory` values, and `5` `ReelRecipe`s) are seeded idempotently on startup by `TaxonomyBaseFeeder` (`Infrastructure/Persistence/TaxonomyBaseFeeder.cs`) and cached in `ITaxonomyRegistry` (`Infrastructure/Taxonomies/TaxonomyRegistryService.cs`).
- Users can add/edit/deactivate archetypes, categories, and recipes at `/taxonomies` or `/api/taxonomies/{groupKey}` & `/api/reels/recipes` without C# changes or recompilation.
- Prompts are parameterized by `MaterialKit.NameEn` + `MaterialCategoryMeta.CategoryPromptCue` + `ShotArchetypeMeta.PromptTemplate` + anti-artifact constraints (`slow optical camera move, locked geometry, sharp material texture, zero shimmer, no text, no watermarks, no dissolves`).

## 5 Rotating Reel Recipes (`Features/Reels/ReelRecipeCatalog.cs`)
Exposed at `GET /api/reels/recipes`:
1. `discovery` (*99% Don't Know*): `HookMacro (2.5s) -> HeroLuxury (2.5s) -> PovDemo (2.5s) -> EdgeStrength (2.5s) -> SwatchGrid (2.5s) -> AmbientCloser (2.5s)`
2. `durability` (*Durability & Myth-Buster*): `TortureTest (2.5s) -> EdgeStrength (2.5s) -> MaterialCompare (2.5s) -> DetailInstall (2.5s) -> HeroLuxury (2.5s) -> AmbientCloser (2.5s)`
3. `transformation` (*Space Transformation*): `BeforeAfterSpace (3.0s) -> DramaticReveal (2.5s) -> PovDemo (2.5s) -> HandPickSwatch (2.5s) -> HeroLuxury (2.5s) -> AmbientCloser (2.0s)`
4. `architect-spec` (*Architect's Spec*): `DramaticReveal (2.5s) -> DetailInstall (2.5s) -> EdgeStrength (2.5s) -> SwatchGrid (2.5s) -> HeroLuxury (2.5s) -> AmbientCloser (2.5s)`
5. `luxury-rapid` (*Rapid Luxury Loop*): `HookMacro (2.2s) -> HandPickSwatch (2.2s) -> HeroLuxury (2.6s) -> PovDemo (2.6s) -> DramaticReveal (2.6s) -> HookMacro (2.8s)`

### Semantic Claim-to-Slot Mapping (`ReelRecipeCatalog.ResolveSemanticClaim`)
- **Slot 0 (`slotIndex == 0`):** Always prioritizes `HookClaimFa` (e.g., `TortureTest` / `BeforeAfterSpace` openers lead with the scroll-stopping hook claim).
- `HookMacro | DramaticReveal` -> `HookClaimFa`
- `EdgeStrength | TortureTest` -> `DurabilityClaimFa`
- `PovDemo | DetailInstall` -> `UseCaseClaimFa`
- `HeroLuxury | BeforeAfterSpace` -> `LuxuryClaimFa`
- `MaterialCompare | SwatchGrid | HandPickSwatch` -> `ComparisonClaimFa`
- `AmbientCloser` -> `CtaTextFa`
- Deduplicates across slots via `usedClaims` (`HashSet<string>`), falling back to `SellingPointsJson` when dedicated claim fields are blank or already used.

## Reels API, FFmpeg Assembler & Cue Sheet Generator (`Features/Reels/`)
- **Endpoints (`ReelEndpoints.cs`):**
  - `POST /api/reels/auto-draft` (`{ materialKitId, recipeId?, title?, targetDurationSec, farsiWordsPerSec }`)
  - `GET /api/reels`, `GET /api/reels/{id}`, `PUT /api/reels/{id}/slots`, `DELETE /api/reels/{id}`
  - `POST /api/reels/{id}/upscale-clips` (`{ upscaleTemplateId }`) — Idempotently queues selective AI upscale jobs (`Job.SourceClipIdForUpscale`) for shortlisted slot clips not yet `Ready`/`Queued`/`Running`. `IngestPipeline.IngestUpscaleJobRunAsync` writes `{MediaRoot}/upscaled/{clipId:N}.mp4`, updates `OutputClip` without creating duplicate gallery clips, and broadcasts `ClipUpscaled`.
  - `POST /api/reels/{id}/assemble` (`{ preferUpscaled = true }`) — Runs `ReelAssemblerService` (preferring `UpscaledFilePath` when `Ready` and `preferUpscaled` is true) + `ReelCueSheetGenerator`, emits `ReelAssembled` / `ReelAssemblyFailed`
  - `GET /api/reels/{id}/video` (Range-enabled MP4), `GET /api/reels/{id}/cue-sheet` (JSON + markdown)
- **FFmpeg Contract (`ReelAssemblerService.cs`):**
  - Validates `0 <= TrimStartSec < TrimEndSec <= clipDurationSec`.
  - Single-pass `filter_complex`: `trim=start=...:end=...,setpts=PTS-STARTPTS,scale=1080:1920:force_original_aspect_ratio=increase,crop=1080:1920,fps=30,setsar=1` + `concat=n={N}:v=1:a=0[outv]`.
  - Output: `-map "[outv]" -an -c:v libx264 -preset fast -crf 18 -pix_fmt yuv420p -movflags +faststart` to `{MediaRoot}/reels/{reelId:N}/silent_reel.mp4`.
  - Probes output with `IMediaTool.ProbeAsync` and asserts `Width == 1080`, `Height == 1920`, `HasAudio == false`.
- **Cue Sheet (`ReelCueSheetGenerator.cs`):**
  - `maxFarsiWords = Math.Max(3, (int)Math.Floor(slotDuration * reel.FarsiWordsPerSec))`.
  - Writes `{MediaRoot}/reels/{reelId:N}/cue_sheet.json` (with `UnsafeRelaxedJsonEscaping` for UTF-8 Persian) and `elevenlabs_prompt.md` (timecoded visual cue table, `<break time="0.2s" />` markers, and 5–7 word RTL caption stubs).
