# Adversarial Playwright E2E Audit Report (Layer B1 & Layer B2)

**Date:** 2026-12-14  
**Scope:** Layer B1 (Interior-Design Reel Factory), Layer B2 (Film Pre-Viz Studio), and Shared Layer A Core Engine  
**Environment:** Isolated `MockComfy` (`:8191`) + `ComfyOrchestrator.Api` (`:5081`) + Angular (`:4201`), Chrome headless, `workers: 1`, `retries: 0`

---

## 1. Stage 2 Verification Summary (Complete)

| Check | Result | Details |
|---|---|---|
| `dotnet test ComfyOrchestrator.slnx --nologo` | **PASSED** | UnitTests: **18/18** passed · IntegrationTests: **25/25** passed |
| `npm --prefix web run lint` | **PASSED** | `tsc --noEmit` 0 errors |
| `npm --prefix web run build` | **PASSED** | `ng build` 0 errors |
| `npm --prefix web run e2e` (Run 1) | **PASSED** | **19/19** passed (`1.2m`) |
| `npm --prefix web run e2e` (Run 2 — Flake Check) | **PASSED** | **19/19** passed (`1.1m`) |
| `npm --prefix web run e2e:clean` & `scripts/check-clean.ps1` | **PASSED** | Clean working tree verified |

### Adversarial Suites Added
- `web/e2e/helpers/audit-fixture.ts` — Auto-attaches `pageerror`, `console.error`, `/api/*` 5xx, and `/hubs/studio` negotiation/4xx+ listeners per test.
- `web/e2e/helpers/audit-helpers.ts` — `assertImageLoaded`, `assertVideoPlayable`, `readDownloadedText`, `seedTemplate`.
- `web/e2e/audit-reel-scope.spec.ts` (`A1`–`A4`) — Layer B1 Reel Factory adversarial suite.
- `web/e2e/audit-film-scope.spec.ts` (`B1`–`B4`) — Layer B2 Film Studio adversarial suite.
- `web/e2e/audit-cross-domain-and-resilience.spec.ts` (`C1`–`C3`) — Cross-domain isolation, `[[mock:oom]]` recovery, and deep-link reload durability.

### Regression Tests Added
- `tests/ComfyOrchestrator.UnitTests/AuditRegressionUnitTests.cs` (`BUG-07`, `LOGIC-05`)
- `tests/ComfyOrchestrator.IntegrationTests/AuditRegressionIntegrationTests.cs` (`BUG-04`, `BUG-05`, `BUG-06`, `BUG-07` real FFmpeg `BurnInSlate`, `BUG-08`, `LOGIC-01`, `LOGIC-04`, `LOGIC-05`, `LOGIC-10`, `LOGIC-11`)

---

## 2. Confirmed Bugs (`BUG-*`)

### `BUG-01` — Re-assembled Sequence `<video>` Serves Stale Cached Dimensions (`1080` instead of `804`)
- **Severity:** `P1`
- **Scope:** Film (`SequencesPage`) + Reel (`ReelsPage`)
- **Failing Spec & Test:** `web/e2e/audit-film-scope.spec.ts` — `B4: Mixed Still+Video FilmSequences, 16:9 & 2.39:1 + BurnInSlate, Upscale SignalR & NLE Exports (.otio/.edl/.json)`
- **Expected vs. Actual:** After assembling a `16:9` sequence (`1920×1080`), changing the profile to `2.39:1` (`1920×804`) and re-assembling, `<video data-testid="seq-preview-video">` should load and play the new `1920×804` MP4. Actual: `videoHeight` remained `1080`.
- **Root Cause:** `web/src/app/pages/sequences/sequences.page.ts:225` binds `[src]="seq.videoUrl"`, which is always `/api/film-sequences/{id}/video` with no cache-busting query parameter. When `assemble()` or `sequenceAssembled$` updates `activeSeq`, the URL string is identical, so the browser `<video>` element does not reload the new MP4. (Same pattern exists in `web/src/app/pages/reels/reels.page.ts` for `reel-preview-video`.)
- **Proposed Minimal Fix:** Append a cache-busting query param derived from `updatedAt` or `actualDurationSec` (e.g., `seq.videoUrl + '?v=' + encodeURIComponent(seq.updatedAt)`) in `sequences.page.ts` and `reels.page.ts` (or in the API DTO `videoUrl`).

### `BUG-02` — `upscaleClips()` Wipes Unsaved Storyboard Edits via `loadReelDetail()`
- **Severity:** `P1`
- **Scope:** Reel (`ReelsPage`) + Film (`SequencesPage`)
- **Failing Spec & Test:** `web/e2e/audit-reel-scope.spec.ts` — `A3: Reel slot validation (inverted/negative/overflow trims), reorder persistence & SignalR upscale patch race`
- **Expected vs. Actual:** Editing an unsaved slot's visual cue (`UNSAVED_SIGNALR_RACE_CUE`) and trim (`1.35`) in `/reels/:id` and then clicking `Upscale Shortlisted Clips` should update upscale badges live via SignalR `clipUpscaled$` without wiping the user's unsaved slot edits. Actual: `slot2Cue` reverted to `"POV hand interaction demonstrating Race Audit Marble in a real interior space"`.
- **Root Cause:** `web/src/app/pages/reels/reels.page.ts:568` calls `this.loadReelDetail(reel.id)` inside `upscaleClips().subscribe({ next })`, which replaces `editableSlots` with server state (`lines 429-431`) and discards all unsaved user edits.
- **Proposed Minimal Fix:** Instead of calling `this.loadReelDetail(reel.id)` in `upscaleClips()` (and `upscaleShots()` in `sequences.page.ts`), patch `editableSlots` / `editableShots` in-place to set `upscaleStatus = 'Queued'` for the queued clips, letting `clipUpscaled$` handle subsequent `Running`/`Ready`/`Failed` transitions.

### `BUG-03` — Malformed CSV Upload Shows Zero Error Feedback Inside `csv-import-modal`
- **Severity:** `P2`
- **Scope:** Reel (`MaterialKitsPage`)
- **Failing Spec & Test:** `web/e2e/audit-reel-scope.spec.ts` — `A1: Persian CSV bulk import, UTF-8 integrity, idempotent re-import & malformed CSV 400 handling`
- **Expected vs. Actual:** Uploading a CSV missing the `NameEn` column inside `csv-import-modal` returns HTTP `400` and should display a visible `.badge.err` inside the modal. Actual: `csv-import-modal .badge.err` was not found; error was written to `this.err()` behind the modal backdrop.
- **Root Cause:** `web/src/app/pages/material-kits/material-kits.page.ts:272-274, 577` renders only `csvSummary()` inside `csv-import-modal`, while `onCsvSelected` sets `this.err.set(...)` on the underlying page.
- **Proposed Minimal Fix:** Add a `csvError` signal rendered as `<div class="badge err" data-testid="csv-import-error">{{ csvError() }}</div>` inside `csv-import-modal`, and also surface `res.errors` warnings when rows are skipped.

### `BUG-04` — Upscale Status Permanently Wedged When an Upscale Job Is Cancelled
- **Severity:** `P1`
- **Scope:** Shared (`GpuWorker.cs`, `JobEndpoints.cs`)
- **Root Cause:** `ReelEndpoints.cs:330` and `FilmSequenceEndpoints.cs:356` set `clip.UpscaleStatus = Queued` and skip clips in `Ready | Queued | Running`. `GpuWorker.PublishJobChangedAsync` (`GpuWorker.cs:809`) only updates `OutputClip.UpscaleStatus` for `Running` or `Failed`, never `Cancelled`. Cancelling an upscale job via `POST /api/jobs/{id}/cancel` (`JobEndpoints.cs:216-228`) leaves `UpscaleStatus` stuck in `Queued` or `Running` forever.
- **Proposed Minimal Fix:** Reset `OutputClip.UpscaleStatus = ClipUpscaleStatus.None` (and clear `UpscaleJobId`) when an upscale job transitions to `JobState.Cancelled` in both `JobEndpoints.cs` and `GpuWorker.cs`.

### `BUG-05` — `UNIQUE` Index Crash (`500`) on `Assets.Sha256` When Re-Upscaling After Asset Soft-Delete
- **Severity:** `P1`
- **Scope:** Reel (`ReelEndpoints.cs:341-370`) & Film (`FilmSequenceEndpoints.cs:366-395`)
- **Root Cause:** Both upscale endpoints query `db.Assets.FirstOrDefaultAsync(a => a.Sha256 == clip.Sha256 && a.DeletedAt == null)`. If a soft-deleted `Asset` (`DeletedAt != null`) has the same `Sha256`, inserting a new `Asset` violates the `UNIQUE` index on `Assets.Sha256` (`StudioDbContext.cs:62`) and throws `500 DbUpdateException`.
- **Proposed Minimal Fix:** Query `db.Assets.FirstOrDefaultAsync(a => a.Sha256 == clip.Sha256)` without filtering `DeletedAt == null`; if found and `DeletedAt != null`, restore it (`DeletedAt = null`) instead of inserting a duplicate row.

### `BUG-06` — Concurrent `assemble` Requests Race on Output Files & DB State
- **Severity:** `P1`
- **Scope:** Reel (`ReelEndpoints.cs:454-493`) & Film (`FilmSequenceEndpoints.cs:471-550`)
- **Root Cause:** Neither `POST /api/reels/{id}/assemble` nor `POST /api/film-sequences/{id}/assemble` rejects requests when `Status == Assembling` or uses a per-entity lock, allowing two concurrent requests to overwrite `silent_reel.mp4` / `animatic.mp4` simultaneously.
- **Proposed Minimal Fix:** Return `409 Conflict` if `Status == Assembling`, or serialize per-entity assembly with a keyed `SemaphoreSlim`.

### `BUG-07` — FFmpeg `drawtext` Command-Line Quoting Breaks on `"` in `ShotCode`
- **Severity:** `P2`
- **Scope:** Film (`SequenceAssemblerService.cs:179-182, 248-253`, `MediaTool.cs:163`)
- **Root Cause:** `EscapeDrawtextText` escapes `\`, `:`, `'`, `%`, but not `"`, while `AssembleSequenceFilterComplexAsync` wraps `filterComplex` in double quotes `-filter_complex "{filterComplex}"`. A `"` in `ShotCode` breaks FFmpeg CLI quoting when `BurnInSlate == true`.
- **Proposed Minimal Fix:** Strip or escape `"` in `EscapeDrawtextText` (and/or sanitize `ShotLabel`).

### `BUG-08` — Stale Video / Cue-Sheet Served After Editing Slots or Shots
- **Severity:** `P2`
- **Scope:** Reel (`ReelEndpoints.cs:260-262`) & Film (`FilmSequenceEndpoints.cs:287-289`)
- **Root Cause:** `PUT /api/reels/{id}/slots` and `PUT /api/film-sequences/{id}` reset `Status = Draft` but leave `OutputMp4Path`, `CueSheetJsonPath`, `ElevenLabsPromptPath`, and `ActualDurationSec` populated, so `GET .../video` and `GET .../cue-sheet` continue serving stale files.
- **Proposed Minimal Fix:** Clear `OutputMp4Path`, `CueSheetJsonPath`, `ElevenLabsPromptPath`, and `ActualDurationSec` when `Slots`/`Shots` are replaced.

---

## 3. Logic, UX & Validation Improvements (`LOGIC-*`)

| ID | Scope | Location | Finding & Recommendation |
|---|---|---|---|
| `LOGIC-01` | Reel | `MaterialKitEndpoints.cs:488` | `import-csv` ignores an explicit `SellingPoints` CSV column and builds `sellingPoints` solely from the 5 semantic claim columns. Support `SellingPoints` (`\|`-separated) when present and fall back to semantic claims when absent. |
| `LOGIC-02` | Reel | `reels.page.ts:508-515` | `updateTrim` does not clamp or validate `trimStartSec >= 0`, `trimEndSec > trimStartSec`, or `trimEndSec <= clipDurationSec` in the UI before saving. |
| `LOGIC-03` | Film | `sequences.page.ts:457-467` | `updateShotNumber` allows negative `trimStartSec`, `trimEndSec <= trimStartSec`, and `holdDurationSec < 0.2` in the UI without inline validation. |
| `LOGIC-04` | Film | `FilmSequenceEndpoints.cs:256` | `PUT /api/film-sequences/{id}` accepts `Shots: []` (unlike `ReelEndpoints` which rejects empty `Slots`), and rejects `HoldDurationSec == 0.1` while `ResolveShotDurationSec` clamps to `0.2`. Align validation to `>= 0.2`. |
| `LOGIC-05` | Film | `FilmSequenceEndpoints.cs:219` | Unknown `OutputProfile` strings silently fall back to `"9:16"` instead of returning `400 Bad Request`. |
| `LOGIC-06` | Film | `gallery.page.ts:707` | Theatre keyboard shortcuts only match lowercase (`'s'`, `'a'`, `'f'`, etc.), failing when CapsLock is active; `Space` on a focused `<button>` can also trigger button click on `keyup`. Normalize `ev.key.toLowerCase()` and blur/preventDefault appropriately. |
| `LOGIC-07` | Film | `gallery.page.ts:497-500` | `onSearch` fires an API request on every keystroke with no debounce. Add a 250ms debounce. |
| `LOGIC-08` | Film | `sequences.page.ts:314` | `availableClips` is fetched only once on `ngOnInit` (no `clipReady$` subscription), so newly generated clips don't appear in `seq-add-clip-select` without page reload. |
| `LOGIC-09` | Reel | `material-kits.page.ts:206` | A single `uploadArchetype()` signal is shared across all kit cards; changing the archetype dropdown on one card mutates every card. |
| `LOGIC-10` | Reel | `MaterialKitEndpoints.cs:233-241` | Deleting a `MaterialKit` cascades to `ReelDraft` in SQLite but leaves orphaned `{MediaRoot}/reels/{reelId:N}` directories on disk. |
| `LOGIC-11` | Shared | `MaterialKitEndpoints.cs:650` | `enqueue-bulk` calls `TemplateBinder.Bind(...)` without `try/catch (TemplateBindException)`, returning `500` instead of `400`. |
| `LOGIC-12` | Shared | `web/src/app/pages/*` | Several interactive controls lack `data-testid` handles for deterministic QA (e.g., error `.badge.err` banners across pages, `Delete Scene` / `Delete` buttons, shot/slot trim & move buttons, `#kit-tpl-select`). |

---

## 4. Stage 2 Resolution Status

### Bugs (`BUG-01`–`BUG-08`)
- `BUG-01` — **FIXED**: Appended `?v=<updatedAt>` cache-buster to `<video>` `[src]` in `web/src/app/pages/sequences/sequences.page.ts` and `web/src/app/pages/reels/reels.page.ts`. Verified by E2E `B4`.
- `BUG-02` — **FIXED**: Replaced `loadReelDetail` / `loadSequenceDetail` in `upscaleClips()` / `upscaleShots()` with non-destructive in-place `Queued` status patching in `reels.page.ts` and `sequences.page.ts`. Verified by E2E `A3`.
- `BUG-03` — **FIXED**: Added modal-scoped `csvError` signal and `data-testid="csv-import-error"` banner inside `csv-import-modal` in `web/src/app/pages/material-kits/material-kits.page.ts`. Verified by E2E `A1`.
- `BUG-04` — **FIXED**: Added `JobEndpoints.ResetCancelledUpscaleAsync` called from `POST /api/jobs/{id}/cancel` (`JobEndpoints.cs`) and `GpuWorker.PublishJobChangedAsync` (`GpuWorker.cs`) to restore `Ready` (if file exists) or reset to `None`. Verified by `AuditRegressionIntegrationTests`.
- `BUG-05` — **FIXED**: Used `IgnoreQueryFilters()` when resolving existing `Assets` by `Sha256` during upscale in `ReelEndpoints.cs` and `FilmSequenceEndpoints.cs`, restoring soft-deleted assets instead of inserting duplicates. Verified by `AuditRegressionIntegrationTests`.
- `BUG-06` — **FIXED**: Guarded `POST /assemble` with `409 Conflict` when already `Assembling` in `ReelEndpoints.cs` and `FilmSequenceEndpoints.cs` (paired with atomic `.tmp.mp4` + `File.Move(..., overwrite: true)`). Verified by `AuditRegressionIntegrationTests`.
- `BUG-07` — **FIXED**: Used `expansion=none` before `text=` in `SequenceAssemblerService.cs`, escaped `\`/`:`/`'` (`'\''`) in `EscapeDrawtextText`, and switched `FfmpegMediaTool.AssembleSequenceFilterComplexAsync` (`MediaTool.cs`) to `ProcessStartInfo.ArgumentList`. Verified by `AuditRegressionUnitTests` & `AuditRegressionIntegrationTests` (real `ffmpeg` + `ffprobe`).
- `BUG-08` — **FIXED**: Cleared `OutputMp4Path` / cue paths / `ActualDurationSec` and deleted stale output files best-effort on `PUT` slot/shot mutations in `ReelEndpoints.cs` and `FilmSequenceEndpoints.cs`. Verified by `AuditRegressionIntegrationTests`.

### Logic & Validation Improvements (`LOGIC-01`–`LOGIC-12`)
- `LOGIC-01` — **FIXED**: `MaterialKitEndpoints.cs` `import-csv` parses explicit `SellingPoints` (`|`/`;`/`\n`) when non-blank, falling back to semantic claims when absent. Verified by `AuditRegressionIntegrationTests` & E2E `A1`.
- `LOGIC-02` — **FIXED**: `reels.page.ts` `updateTrim` clamps `trimStartSec >= 0` and `trimEndSec >= trimStartSec + 0.1` within clip duration.
- `LOGIC-03` — **FIXED**: `sequences.page.ts` `updateShotNumber` clamps `holdDurationSec >= 0.2` and trim bounds within clip duration.
- `LOGIC-04` — **FIXED**: `FilmSequenceEndpoints.cs` enforces `HoldDurationSec >= 0.2`, allows saving `Shots: []`, and rejects empty sequences with `400` on `.otio`/`.edl`/`shotlist.json` exports. Verified by `AuditRegressionIntegrationTests`.
- `LOGIC-05` — **FIXED**: Added `SequenceOutputProfile.TryResolve` (`SequenceAssemblerService.cs`) and returned `400 BadRequest` for unknown `OutputProfile` in `FilmSequenceEndpoints.cs`. Verified by `AuditRegressionUnitTests` & `AuditRegressionIntegrationTests`.
- `LOGIC-06` — **FIXED**: `gallery.page.ts` normalizes single-char Theatre shortcuts via `toLowerCase()` and blurs focused buttons on `Space`.
- `LOGIC-07` — **FIXED**: `gallery.page.ts` debounces `onSearch` (250ms).
- `LOGIC-08` — **FIXED**: `sequences.page.ts` subscribes to `clipReady$` to refresh `availableClips`.
- `LOGIC-09` — **FIXED**: `material-kits.page.ts` scopes `uploadArchetypes` per kit ID.
- `LOGIC-10` — **FIXED**: `MaterialKitEndpoints.cs` `DELETE /{id}` removes orphaned `{MediaRoot}/reels/{reelId:N}` directories. Verified by `AuditRegressionIntegrationTests`.
- `LOGIC-11` — **FIXED**: `MaterialKitEndpoints.cs` `enqueue-bulk` catches `TemplateBindException` and returns `400 BadRequest`. Verified by `AuditRegressionIntegrationTests`.
- `LOGIC-12` — **FIXED**: Added `data-testid` handles (`seq-err`, `seq-delete-btn`, `reel-err`, `trim-start-*`, `kit-err`, `kit-tpl-select`, `theatre-video`, `theatre-close-btn`, `csv-import-error`).
