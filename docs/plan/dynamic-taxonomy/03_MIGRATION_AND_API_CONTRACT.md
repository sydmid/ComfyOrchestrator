# 03 — Zero-Loss SQLite Migration & API / UI Contract

## 1. Current SQLite Storage Audit (Zero-Loss Verification)

Inspection of `src/ComfyOrchestrator.Infrastructure/Persistence/Configurations/*.cs` and `StudioDbContextModelSnapshot.cs` confirms **all 4 target enums are already stored as SQLite `TEXT` columns** via `.HasConversion<string>()` / `.HasConversion<string?>()`:

| Table | Column | Current EF Type | Current SQLite Type | Sample Live Values |
|---|---|---|---|---|
| `Assets` | `SuggestedArchetype` | `ShotArchetype?` | `TEXT` (nullable) | `"HookMacro"`, `NULL` |
| `Jobs` | `ShotArchetype` | `ShotArchetype?` | `TEXT` (nullable) | `"HeroLuxury"`, `NULL` |
| `OutputClips` | `ShotArchetype` | `ShotArchetype?` | `TEXT` (nullable) | `"PovDemo"`, `NULL` |
| `ReelSlots` | `ShotArchetype` | `ShotArchetype` | `TEXT` (non-null) | `"EdgeStrength"` |
| `MaterialKits` | `Category` | `MaterialCategory` | `TEXT` (non-null, default `"Other"`) | `"Glass"`, `"StoneAndMarble"` |
| `PromptPresets` | `Category` | `PresetCategory` | `TEXT` (non-null) | `"Framing"`, `"CameraMove"` |
| `LookbookSubjects` | `Kind` | `LookbookKind` | `TEXT` (non-null) | `"Character"`, `"LightingRig"` |

### Why This Eliminates Migration Risk on Live DBs
- **No integer-to-string conversion needed** on `.data/db/studio.db` or Ubuntu `/data/comfy-orchestrator/db/studio.db`.
- Changing the C# entity properties from `ShotArchetype` / `MaterialCategory` / `PresetCategory` / `LookbookKind` to `string` / `string?` (with `MaxLength(64)`) produces an **additive-only** migration:
  1. `CREATE TABLE "TaxonomyItems" (...)` + `CREATE UNIQUE INDEX "IX_TaxonomyItems_GroupKey_Code" ON "TaxonomyItems" ("GroupKey", "Code")`.
  2. Existing columns on `Assets`, `Jobs`, `OutputClips`, `ReelSlots`, `MaterialKits`, `PromptPresets`, `LookbookSubjects` remain `TEXT` with **zero table rebuilds** and **100% row preservation**.
  3. On startup, `StorageInitializer.InitializeDatabaseAsync` runs `Database.MigrateAsync()` then `TaxonomyBaseFeeder.EnsureSeededAsync()` to populate all 28 system taxonomy items.

### Key Compatibility Choice: Canonical `Code` Format
- **Recommended:** Keep `Code` equal to the existing PascalCase `TEXT` values (`"HookMacro"`, `"StoneAndMarble"`, `"Framing"`, `"LightingRig"`) OR store `Code` as kebab-case (`"hook-macro"`) and normalize existing DB rows in the migration.
- **Why PascalCase `Code` (or dual-match with PascalCase `Code`) is safest:**
  - Zero `UPDATE` statements needed on existing `Assets`, `Jobs`, `OutputClips`, `ReelSlots`, `MaterialKits`, `PromptPresets`, `LookbookSubjects` rows.
  - Zero risk of breaking existing API clients, OpenAPI contracts, Playwright specs, or CSV exports (`interior_materials_master_60.csv`).
  - `LegacyName` still supports aliases (e.g., kebab-case `"hook-macro"` or snake_case) if desired, and new user-created items can use any URL-safe slug (`^[a-zA-Z0-9_-]{2,64}$`).
  - *(Flagged in `CHECKPOINT.md` as Open Decision D1 for user confirmation.)*

---

## 2. Backward-Compatible API & CSV Resolution

All existing endpoints that currently call `Enum.TryParse<T>(value, true, out ...)` will call `ITaxonomyRegistry.ResolveCode(groupKey, value)`:
1. Exact match on `Code` (case-insensitive).
2. Fallback match on `LegacyName` (case-insensitive).
3. Fallback match on `LegacyIntId` (if numeric string like `"1"` or `"99"`).
4. Returns canonical `Code` if found (or `null` if unknown, allowing `Validation` 400 error on strict endpoints or `"Other"` fallback on `MaterialKitService.ParseCategory` for CSV imports).
5. **CSV Compatibility:** `MaterialKitCsvHelper` and `MaterialKitService.ImportCsvAsync` continue accepting `"Glass"`, `"StoneAndMarble"`, `"WoodAndFluted"`, etc. case-insensitively, plus any newly added `material-category` `Code` from the DB!

---

## 3. REST API Contract (`/api/taxonomies`)

| Method & Route | Purpose | Request / Response |
|---|---|---|
| `GET /api/taxonomies` | List all taxonomy groups & items | Query: `?domain=&groupKey=&includeInactive=false`. Returns `TaxonomyItemDto[]` ordered by `GroupKey, SortOrder, DisplayNameEn`. |
| `GET /api/taxonomies/{groupKey}` | List items for one group | Returns `TaxonomyItemDto[]` (e.g. `/api/taxonomies/shot-archetype`). |
| `POST /api/taxonomies/{groupKey}` | Create custom taxonomy item | Body: `{ code?, displayNameEn, displayNameFa?, shortLabel?, badgeColor?, sortOrder?, metadata }` -> `201 Created`. Auto-slugifies `code` from `displayNameEn` if omitted. |
| `PUT /api/taxonomies/{groupKey}/{id}` | Update item (including system prompts/labels) | Body: `{ displayNameEn, displayNameFa?, shortLabel?, badgeColor?, sortOrder?, isActive?, metadata }`. `Code` is immutable after creation to protect historical references. |
| `PATCH /api/taxonomies/{groupKey}/{id}/active` | Soft-enable/disable item | Body: `{ isActive: bool }` -> `200 OK`. |
| `DELETE /api/taxonomies/{groupKey}/{id}` | Delete custom item | Rejects `IsSystem == true` with `400 Validation` ("System defaults cannot be deleted; deactivate instead."). |
| `POST /api/taxonomies/seed-defaults` | Idempotent feeder sync | Adds missing system defaults without overwriting user edits. Returns `{ addedCount, existingCount }`. |
| `GET /api/taxonomies/export` | Export taxonomy pack JSON | Query: `?domain=`. Returns versioned JSON pack. |
| `POST /api/taxonomies/import` | Import taxonomy pack JSON | Body: `{ items[], overwriteExisting: false }`. |

*(If `ReelRecipes` are included in T4: `GET /api/reels/recipes` reads from DB, plus `POST/PUT/DELETE /api/reels/recipes`.)*

---

## 4. Angular 21 UI Integration

1. **`TaxonomyStoreService` (`web/src/app/core/taxonomy-store.service.ts`):**
   - Root-scoped signal store loaded on app init (`loadAll()`) and refreshed after any taxonomy mutation.
   - Exposes computed signals: `shotArchetypes()`, `materialCategories()`, `presetCategories()`, `lookbookKinds()` (plus `active*()` filtered views for creation forms, and `labelFor(groupKey, code)` / `badgeColorFor(groupKey, code)` helpers for historical display).
   - Replaces hardcoded `SHOT_ARCHETYPES` and `MATERIAL_CATEGORIES` arrays in `models.ts` and hardcoded `<option>` lists in `compose.page.ts` and `scene-boards.page.ts`.
2. **Pages Updated to Read from `TaxonomyStoreService`:**
   - `material-kits.page.ts` (category dropdown/filter, readiness bar & legend, enqueue archetype chips)
   - `reels.page.ts` (slot archetype badges & selector)
   - `gallery.page.ts`, `clip-picker-modal.component.ts`, `clip-theatre.component.ts` (archetype filter & metadata editor)
   - `compose.page.ts` (dynamic `PresetCategory` groups & dropdown)
   - `scene-boards.page.ts` (dynamic `LookbookKind` dropdown & badges)
3. **New Taxonomy Manager Page (`/taxonomies`, `pages/taxonomies/taxonomies.page.ts`):**
   - Accessible from the Studio header / Workspace Switcher.
   - Group tabs (`Shot Archetypes`, `Material Categories`, `Preset Categories`, `Lookbook Kinds`), search, `+ Add Item` slide-over drawer, inline `Edit` (including `PromptTemplate` / `VisualCueTemplate` / `CategoryPromptCue` editors), `Activate / Deactivate` toggle, and `Sync Defaults` + `Export/Import JSON` buttons.
