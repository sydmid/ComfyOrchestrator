# 04 — Phased Implementation Plan & Verification Gates (T1 → T5)

Each phase is gated: do not advance until the listed build and test checks pass.

---

## Phase T1 — Domain Entity, `ITaxonomyRegistry`, EF Core Migration & `TaxonomyBaseFeeder`
- **Scope:**
  - Add `TaxonomyItem` entity (`src/ComfyOrchestrator.Domain/Entities/TaxonomyEntities.cs`) and typed metadata records (`ShotArchetypeMeta`, `MaterialCategoryMeta`, `PresetCategoryMeta`, `LookbookKindMeta`).
  - Add `ITaxonomyRegistry` + `TaxonomyRegistryService` (cached snapshot + invalidation).
  - Add `TaxonomyBaseDefaults` (all 28 system items with exact prompts/cues from `ArchetypePromptLibrary` & `BuiltInFilmPresetCatalog`) and `TaxonomyBaseFeeder.EnsureSeededAsync` wired into `StorageInitializer.InitializeDatabaseAsync`.
  - Change `ShotArchetype`, `MaterialCategory`, `PresetCategory`, `LookbookKind` properties on Domain entities to `string` / `string?` (`MaxLength(64)`) while keeping `DomainEnums.cs` legacy names/values documented or deprecated only after callers migrate.
  - Generate additive EF Core migration `AddDynamicTaxonomies`.
- **Verification Gate T1:**
  - `dotnet build ComfyOrchestrator.slnx --nologo` passes.
  - **Unit Tests:** `TaxonomyBaseFeederTests` (idempotency: running twice adds 0 rows; user-edited `PromptTemplate` & deactivated `IsActive = false` survive restart).
  - **Legacy SQLite Upgrade Integration Test:** Open a pre-migration SQLite DB fixture containing existing `MaterialKits` (`"Glass"`, `"StoneAndMarble"`), `OutputClips` (`"HookMacro"`), `ReelSlots`, `PromptPresets` (`"Framing"`), and `LookbookSubjects` (`"LightingRig"`), run `Database.MigrateAsync()` + `TaxonomyBaseFeeder.EnsureSeededAsync()`, and assert **100% row preservation** and valid `ITaxonomyRegistry` resolution.

---

## Phase T2 — Backend Vertical Slices Migration & `/api/taxonomies` Endpoints
- **Scope:**
  - Update `ArchetypePromptLibrary`, `ReelRecipeCatalog.ResolveSemanticClaim`, `ReelCueSheetGenerator`, `MaterialKitService`, `ReelService`, `ClipService`, `AssetService`, `JobService`, `PresetService`, and `SceneBoardService` to resolve codes & metadata via `ITaxonomyRegistry`.
  - Add `src/ComfyOrchestrator.Application/Features/Taxonomies/` (`TaxonomyService`, `TaxonomyDtos`) and `src/ComfyOrchestrator.Api/Features/Taxonomies/TaxonomyEndpoints.cs`.
  - Keep all existing API routes and CSV import (`MaterialKitCsvHelper`) 100% backward compatible.
- **Verification Gate T2:**
  - `dotnet test ComfyOrchestrator.slnx --nologo` — all existing Unit & Integration tests pass without regressions.
  - New `TaxonomyIntegrationTests`: CRUD, `seed-defaults` non-destructive sync, `export`/`import`, `IsSystem` delete protection, and creating a 13th `ShotArchetype` via `POST /api/taxonomies/shot-archetype` then enqueuing a `MaterialKit` job with it.

---

## Phase T3 — Angular `TaxonomyStoreService`, Dynamic Dropdowns & Taxonomy Manager UI
- **Scope:**
  - Add `TaxonomyStoreService` (`web/src/app/core/taxonomy-store.service.ts`) and load on app startup.
  - Update `models.ts`, `material-kits.page.ts`, `reels.page.ts`, `gallery.page.ts`, `clip-picker-modal.component.ts`, `clip-theatre.component.ts`, `compose.page.ts`, and `scene-boards.page.ts` to bind dynamically to `TaxonomyStoreService` signals.
  - Build `pages/taxonomies/taxonomies.page.ts` (`/taxonomies` route) for managing all 4 taxonomy groups (create, edit prompt templates/labels, activate/deactivate, sync defaults, JSON export/import).
- **Verification Gate T3:**
  - `npm --prefix web run lint && npm --prefix web run build && npm --prefix web run test` pass with zero errors.

---

## Phase T4 — DB-Backed `ReelRecipes` (Optional / Recommended Companion)
- **Scope:**
  - Add `ReelRecipeEntity` (`ReelRecipes` table) seeded idempotently by `TaxonomyBaseFeeder` with the 5 built-in recipes (`discovery`, `durability`, `transformation`, `architect-spec`, `luxury-rapid`).
  - Update `ReelService.GetRecipes` / `AutoDraftAsync` / `MaterialKitService.ResolveTargetArchetypes` to read from `ReelRecipes` (with `GET/POST/PUT/DELETE /api/reels/recipes`).
- **Verification Gate T4:**
  - Integration test: create 13th `ShotArchetype` -> create custom `ReelRecipe` referencing it -> `POST /api/reels/auto-draft` selects clips of that 13th archetype and generates valid `cue_sheet.json` + `elevenlabs_prompt.md`.

---

## Phase T5 — End-to-End Verification & Cleanliness Gate
- **Scope:**
  - Add Playwright E2E spec `web/e2e/dynamic-taxonomy.spec.ts`:
    1. Navigate to `/taxonomies`, create a brand-new custom `ShotArchetype` (e.g., `"NightGlow"`) with a custom prompt template.
    2. Navigate to `/material-kits`, verify `"NightGlow"` appears in the readiness legend/enqueue options without page reload or C# changes, enqueue a job, let MockComfy complete it, and verify the resulting clip appears in Gallery/Reel with the `"NightGlow"` badge.
    3. Deactivate `"NightGlow"`, verify it hides from new dropdowns while existing clips still render its label.
  - Run full regression suite.
- **Verification Gate T5:**
  - `dotnet test ComfyOrchestrator.slnx --nologo`
  - `npm --prefix web run e2e && npm --prefix web run e2e:clean`
  - `powershell -ExecutionPolicy Bypass -File scripts/check-clean.ps1`
