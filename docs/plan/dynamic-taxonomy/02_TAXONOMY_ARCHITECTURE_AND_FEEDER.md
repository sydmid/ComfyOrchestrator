# 02 — Taxonomy Architecture, Base Feeder & ReelRecipe Evaluation

## 1. Architecture Comparison: Option A vs. Option B

### Option A — Unified Generic `TaxonomyItem` Registry Table (RECOMMENDED)
A single `TaxonomyItems` table keyed by `(GroupKey, Code)` (with `Domain` column for workspace/flow scoping such as `reel-factory`, `film-studio`, or future flows), paired with **strongly-typed C# metadata records** per `GroupKey` serialized in `MetadataJson`.

### Option B — Separate Typed Definition Tables
Four distinct tables (`ShotArchetypeDefinitions`, `MaterialCategoryDefinitions`, `PresetCategoryDefinitions`, `LookbookKindDefinitions`), each with its own EF Core entity, configuration, migration, service methods, API endpoints, and Angular admin tabs.

### Decision Matrix

| Criterion | Option A: Unified `TaxonomyItem` | Option B: Separate Typed Tables | Winner |
|---|---|---|---|
| **SQLite Migration Simplicity** | **1 table + 1 unique index** `(GroupKey, Code)`. Adding a 5th taxonomy group or 3rd video flow later requires **zero** DDL migrations. | 4 separate tables initially; every new taxonomy or 3rd video flow requires a new EF Core migration + DbSet + endpoints. | **Option A** |
| **FK / Referential Integrity** | Existing entity columns (`ShotArchetype`, `Category`, `Kind`) remain `TEXT` storing `Code` (e.g. `"HookMacro"` / `"hook-macro"` — see `03_MIGRATION_AND_API_CONTRACT.md`). Application-layer validation via cached `ITaxonomyRegistry` ensures valid active `Code`s, while historical clips/kits remain readable even if a taxonomy item is deactivated (`IsActive = false`). | Same in SQLite: you wouldn't put a hard `RESTRICT` FK from `OutputClips` to a definition table if you want soft-deactivation (`IsActive = false`) without breaking historical clips. | **Tie (Option A simpler)** |
| **Avoiding Untyped JSON Fragility** | `MetadataJson` is **never** accessed as raw `JsonNode` by business logic. `ITaxonomyRegistry` deserializes `MetadataJson` into a **strongly-typed C# `sealed record`** per `GroupKey` (`ShotArchetypeMeta`, `MaterialCategoryMeta`, etc.) at cache load time, with validation on write. | Native columns per table, zero JSON deserialization. | **Option B (slight), mitigated in Option A by typed records** |
| **Angular UI Maintainability** | **1 generic `TaxonomyService` + 1 `/taxonomies` manager component** driven by group descriptors (`GroupKey`, schema fields for metadata). Every dropdown (`MaterialKit`, `Compose`, `SceneBoard`, `Gallery`, `ClipTheatre`) reads from the same signal store. | 4 separate API clients, 4 forms, 4 state stores. | **Option A** |
| **Adding a 3rd Video Flow Later** | Add a new `Domain` + `GroupKey` via seed or UI—**zero C# schema changes** for labels, colors, sort order, and bilingual EN/FA names. | Requires new C# entity, migration, service, controller, and UI page. | **Option A** |

**Clear Winner:** **Option A (Unified `TaxonomyItem` Registry with Strongly-Typed `MetadataJson` Records)**.

---

## 2. Exact Entity & Table Schema (`TaxonomyItems`)

Table name: `TaxonomyItems`

| Column | Type (SQLite) | Constraints / Notes |
|---|---|---|
| `Id` | `TEXT` (Guid v7) | PK |
| `Domain` | `TEXT` | Workspace/flow scope: `"reel-factory"`, `"film-studio"`, or future flow slug (e.g. `"product-ads"`). Indexed. |
| `GroupKey` | `TEXT` | Taxonomy group: `"shot-archetype"`, `"material-category"`, `"preset-category"`, `"lookbook-kind"`. |
| `Code` | `TEXT` | Canonical URL/CSV-safe slug or stable key (e.g., `"HookMacro"` or `"hook-macro"` — see Decision D1 in `CHECKPOINT.md`). **Unique index on `(GroupKey, Code)`**. |
| `LegacyName` | `TEXT?` | Original C# enum member name (e.g., `"HookMacro"`, `"StoneAndMarble"`, `"LightingRig"`) for case-insensitive backward-compatible API/CSV resolution. |
| `LegacyIntId` | `INTEGER?` | Original C# enum numeric value (`1..12`, `99`, etc.) for legacy import/reference compatibility. |
| `DisplayNameEn` | `TEXT` | English label shown in UI (e.g., `"1. Hook Macro"`, `"Stone & Marble"`). |
| `DisplayNameFa` | `TEXT?` | Optional Persian/Farsi label (`dir="auto"`). |
| `ShortLabel` | `TEXT?` | Compact badge/pill label (e.g., `"Hook"`, `"POV"`, `"Closer"`). |
| `BadgeColor` | `TEXT?` | Optional hex/CSS token (e.g., `"#38bdf8"`) for UI pills/readiness bars. |
| `SortOrder` | `INTEGER` | Display & default ordering (`10, 20, 30...` or `1..12`). |
| `IsSystem` | `INTEGER` (bool) | `true` for seeded defaults (cannot be hard-deleted, only deactivated or edited). |
| `IsActive` | `INTEGER` (bool) | `true` by default; `false` hides from new dropdowns while preserving historical clips/kits. |
| `MetadataJson` | `TEXT` | Default `"{}"`. Deserialized into group-specific strongly-typed C# records. |
| `CreatedAt` | `TEXT` | UTC ISO-8601 `"O"` (matches existing `StudioDbContext` convention). |
| `UpdatedAt` | `TEXT` | UTC ISO-8601 `"O"`. |

### Strongly-Typed `MetadataJson` C# Records (Per `GroupKey`)

1. **`shot-archetype` → `ShotArchetypeMeta`**
   ```csharp
   public sealed record ShotArchetypeMeta(
       string PromptTemplate,          // Supports {name} and {cue} placeholders
       string VisualCueTemplate,       // Supports {name} placeholder
       string? SemanticClaimSlot,      // "Hook" | "Durability" | "UseCase" | "Luxury" | "Comparison" | "Cta" | null
       string? RtlCaptionPrefixFa      // Optional Farsi caption stub prefix (replaces hardcoded switch in ReelCueSheetGenerator)
   );
   ```
   - `ArchetypePromptLibrary.Generate(kit, archetypeCode)` becomes a pure template formatter using `ShotArchetypeMeta.PromptTemplate` + `AntiArtifactSuffix`, falling back gracefully if `{name}`/`{cue}` are omitted.
   - `ReelRecipeCatalog.ResolveSemanticClaim` reads `ShotArchetypeMeta.SemanticClaimSlot` instead of switching on the `ShotArchetype` enum!

2. **`material-category` → `MaterialCategoryMeta`**
   ```csharp
   public sealed record MaterialCategoryMeta(
       string CategoryPromptCue        // Injected as {cue} into ShotArchetypeMeta.PromptTemplate
   );
   ```
   - Replaces `ArchetypePromptLibrary.GetCategoryCue(MaterialCategory)`.

3. **`preset-category` → `PresetCategoryMeta`**
   ```csharp
   public sealed record PresetCategoryMeta(
       string? Description,
       bool AllowMultipleSelection = false
   );
   ```

4. **`lookbook-kind` → `LookbookKindMeta`**
   ```csharp
   public sealed record LookbookKindMeta(
       string? Description,
       string? DefaultPromptPrefix
   );
   ```

---

## 3. Idempotent First-Start Base Feeder (`TaxonomyBaseFeeder`)

Wired into `StorageInitializer.InitializeDatabaseAsync(StudioDbContext db, CancellationToken ct)` right after `await db.Database.MigrateAsync(ct);` (alongside `BuiltInFilmPresetSeeder.EnsureSeededAsync`):

### Seed Inventory (28 System Items)
- **`shot-archetype` (12):** All 12 archetypes from `ArchetypePromptLibrary.cs` (`HookMacro`..`DetailInstall`) with exact `PromptTemplate`, `VisualCueTemplate`, `SemanticClaimSlot`, `ShortLabel`, `SortOrder`, and `LegacyIntId` `1..12`.
- **`material-category` (8):** All 8 categories from `MaterialCategory` (`Glass`..`Other`) with exact `CategoryPromptCue`s from `ArchetypePromptLibrary.GetCategoryCue`.
- **`preset-category` (4):** `Framing`, `CameraMove`, `LightingStock`, `Custom`.
- **`lookbook-kind` (4):** `Character`, `Location`, `Prop`, `LightingRig`.

### Idempotency & Non-Destructive Restart Rules
1. Query existing `(GroupKey, Code)` pairs from `TaxonomyItems` (`AsNoTracking()`).
2. For each built-in default in `TaxonomyBaseDefaults.All`:
   - If `(GroupKey, Code)` **already exists** (whether `IsActive == true` or `false`, and whether `DisplayNameEn` or `MetadataJson` was customized by the user): **SKIP**. Never overwrite user edits, custom prompt templates, or intentional deactivations.
   - If `(GroupKey, Code)` is **missing**: `Add` with `IsSystem = true`, `IsActive = true`.
3. `SaveChangesAsync` only if at least 1 row was added.
4. **Admin Sync Endpoint:** `POST /api/taxonomies/seed-defaults` runs the exact same non-destructive `TaxonomyBaseFeeder.EnsureSeededAsync` and returns `{ addedCount, existingCount }`.
5. **Pack Export / Import:** `GET /api/taxonomies/export?domain=...` and `POST /api/taxonomies/import` (upsert by `(GroupKey, Code)` with `overwriteExisting` flag defaulting to `false`).

---

## 4. Caching & Runtime Performance (`ITaxonomyRegistry`)

- **Service:** `ITaxonomyRegistry` (Singleton or Scoped backed by `IMemoryCache` / immutable `TaxonomySnapshot` with `SemaphoreSlim` refresh).
- **Snapshot Structure:** Holds `IReadOnlyDictionary<(string GroupKey, string Code), TaxonomyItem>` plus a case-insensitive lookup index by `Code` **and** `LegacyName` per `GroupKey`.
- **Hot-Path Readers:** `MaterialKitService`, `ArchetypePromptLibrary`, `ReelService`, `ReelCueSheetGenerator`, `PresetService`, `SceneBoardService`, `ClipService`, `AssetService`, `JobService` resolve codes and typed metadata **in-memory** with zero SQLite round-trips.
- **Invalidation:** Any `POST`, `PUT`, `PATCH`, `DELETE`, `import`, or `seed-defaults` on `TaxonomyService` immediately invalidates/rebuilds the snapshot so changes are live on the next request.

---

## 5. Bonus Check: Should `ReelRecipeCatalog` Also Move to DB?

**Analysis:**
Currently, `ReelRecipeCatalog.cs` defines 5 hardcoded recipes (`discovery`, `durability`, `transformation`, `architect-spec`, `luxury-rapid`) whose `Steps` are `List<ReelRecipeStep(ShotArchetype, double DurationSec)>`.
- If a user creates a **13th `ShotArchetype`** (e.g., `NightLighting`) in the Taxonomy Manager:
  - They **can** immediately tag Assets, enqueue `enqueue-kit` with explicit `archetypes: ["NightLighting"]`, filter Gallery clips, and manually swap it into a `ReelSlot`.
  - However, **`Auto-Draft 15s Reel`** (`ReelService.AutoDraftAsync`) picks clips using `ReelRecipeCatalog.GetOrDefault(recipeId)`. Without DB-backed `ReelRecipes`, the 13th archetype can never participate in a reusable 1-click Auto-Draft recipe!

**Recommendation:** **Include `ReelRecipes` as Phase T4 (or a dedicated table `ReelRecipes` seeded by `TaxonomyBaseFeeder` with the 5 built-in recipes)** right after `TaxonomyItems` is wired.
- A `ReelRecipe` is a small aggregate (`Id`, `Slug` UQ, `Name`, `Description`, `StepsJson` = `[{ archetypeCode, durationSec }]`, `IsSystem`, `IsActive`, `SortOrder`), not a flat `TaxonomyItem`. Keeping `ReelRecipes` as its own clean table (seeded idempotently alongside `TaxonomyItems`) completes the end-to-end "zero C# edits for new archetypes" loop.
