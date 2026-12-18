# Dynamic Taxonomy Plan — Execution Checkpoint

**Status:** `AWAITING USER APPROVAL` (Strictly Research & Planning Complete; Zero Code Edits Made)  
**Target Branch / Scope:** `docs/plan/dynamic-taxonomy/`

---

## Milestone Tracker

| Phase | Description | Status |
|---|---|---|
| **T0** | Forensic 16-enum audit, architecture design & planning docs | **DONE** |
| **T1** | `TaxonomyItem` entity, `ITaxonomyRegistry`, EF Core migration & `TaxonomyBaseFeeder` | **PENDING APPROVAL** |
| **T2** | Backend services migration & `/api/taxonomies` endpoints | **PENDING APPROVAL** |
| **T3** | Angular `TaxonomyStoreService`, dynamic UI bindings & `/taxonomies` manager | **PENDING APPROVAL** |
| **T4** | DB-backed `ReelRecipes` (companion to `ShotArchetype`) | **PENDING APPROVAL** |
| **T5** | Playwright E2E (`dynamic-taxonomy.spec.ts`) & full regression gate | **PENDING APPROVAL** |

---

## Open Decisions for User Confirmation (Before T1)

1. **D1 — Canonical `Code` Casing:**  
   Should seeded `TaxonomyItem.Code` values keep **PascalCase** (`"HookMacro"`, `"StoneAndMarble"`, `"Framing"`, `"LightingRig"`) so existing SQLite `TEXT` rows in `.data/db/studio.db` and `/data/comfy-orchestrator` match **with zero `UPDATE` statements**, or should they be converted to **kebab-case** (`"hook-macro"`) with a data-migration script? *(Plan recommends **PascalCase `Code`** for zero-touch DB compatibility + `LegacyName` alias support.)*

2. **D2 — Include `ReelRecipes` in T4:**  
   Should we include DB-backed `ReelRecipes` (Phase T4) in this milestone so a newly created 13th `ShotArchetype` can also be used inside 1-click `Auto-Draft 15s Reel`, or defer `ReelRecipes` to a follow-up? *(Plan recommends **including T4**.)*

3. **D3 — Navigation Placement for Taxonomy Manager:**  
   Should `/taxonomies` live as a top-level link in the **Studio** workspace group (alongside `/templates` and `/library`) or as a dedicated **Taxonomies / Settings** button in the header?

4. **D4 — System Default Deletion Policy:**  
   Confirm that `IsSystem = true` items (the 28 seeded defaults) can be **edited** (labels, prompts, cues, colors) and **deactivated** (`IsActive = false`), but **cannot be hard-deleted** (to protect `seed-defaults` idempotency and historical references).
