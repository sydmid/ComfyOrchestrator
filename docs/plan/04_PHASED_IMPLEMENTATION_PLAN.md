# 04 — Phased Implementation Plan

Rules for every milestone: work only inside the workspace; **a milestone is done only when all its Verification Gates pass and `CHECKPOINT.md` is updated**; commit per milestone (after D5 `git init`). Zero guessed remote contracts — anything unknown is config/template data (see `01 §3`).

## Global test & hygiene conventions
- **Layout:** `src/ComfyOrchestrator.{Api,Comfy,MockComfy}` · `tests/ComfyOrchestrator.{UnitTests,IntegrationTests}` · `web/` (Angular + `web/e2e/` Playwright) · `workflows/` · `scripts/` · `tests/fixtures/`.
- **Test traits:** `Category=Unit|Integration|Live`. `Live` tests are **skipped unless `COMFY_LIVE_BASEURL` is set** and their default subset is read-only.
- **Standard gate commands (all from repo root):**
  - `dotnet build -warnaserror`
  - `dotnet test --filter "Category!=Live"`
  - `npm --prefix web run lint && npm --prefix web run build`
  - `npm --prefix web run e2e` (wraps Playwright + cleanup, see below)
  - `powershell -ExecutionPolicy Bypass -File scripts/check-clean.ps1`
- **Playwright deterministic cleanup (no scratch files):**
  - Only committed TypeScript under `web/e2e/` (`global-setup.ts`, `global-teardown.ts`, `fixtures.ts`, `*.spec.ts`). **No ad-hoc `.cjs`/`.mjs` files — ever.**
  - `global-setup.ts` creates `.e2e-tmp/<runId>/` (storage root + SQLite file) and starts **MockComfy (8189)** and **API (5081, `ASPNETCORE_ENVIRONMENT=Testing`, `Storage__Root=.e2e-tmp/<runId>`)** via Playwright `webServer`; `global-teardown.ts` stops them and `fs.rm`s `.e2e-tmp/<runId>`.
  - Each test namespaces data with `e2e-<runId>-` prefix and an `afterEach` fixture calls `POST /api/__test/reset` (Testing env only) so tests are order-independent.
  - `npm run e2e` = `playwright test` then `e2e:clean` (removes `.e2e-tmp`, `test-results`; keeps `playwright-report` only on failure).
  - `scripts/check-clean.ps1` **fails** if it finds: stray `*.cjs|*.mjs|*.tmp|*.orig` outside an explicit allowlist, a leftover `.e2e-tmp`, `test-results`, or running `ComfyOrchestrator.*`/`node` child processes from tests, or any DB/media files outside `Storage:Root`.
  - Browser: `channel: 'chrome'` (installed) for H.264.
- **Determinism:** `Mock:TimeScale` accelerates steps (default 20× in tests); fixed seeds; `TimeProvider` abstraction everywhere (no `DateTime.UtcNow` in logic) so state-machine timing tests are instant.

---

## M0 — Pre-flight (needs your approvals; ~10 min)
- [ ] D5 `git init` + `.gitignore` · [ ] D6 install ffmpeg (winget or portable) · [ ] confirm D1–D4/D7.
- Verify: `ffmpeg -version`, `ffprobe -version`, `dotnet nuget list source` (NuGet reachable), `npm view @angular/cli version engines`.

## M1 — Solution skeleton + DB + `IComfyUiClient` + Mock ComfyUI Emulator
**Deliverables**
1. `ComfyOrchestrator.slnx`, `global.json`, `Directory.Build.props` (nullable, warnings-as-errors, `net10.0`), `Directory.Packages.props`, `.editorconfig`, `.config/dotnet-tools.json` (`dotnet-ef` 10.x).
2. `Api` host: options binding (`ComfyUi`, `Queue`, `Storage`, `Media`), Serilog, OpenAPI, `/healthz`, `/readyz`, SignalR hub shell, EF Core 10 SQLite with WAL pragmas, **initial migration = full schema from `03 §1`** (incl. Phase-2-ready columns), `TimeProvider`.
3. `Comfy` project: `IComfyUiClient`, typed DTOs + `ComfyEvent` union, `HttpComfyUiClient` (`IHttpClientFactory` + standard resilience on GETs; **no retry on POST /prompt**), `ComfyWsListener` with backoff, `InMemoryFakeComfyUiClient`.
4. `MockComfy` emulator (all endpoints + WS sequence + fault injection + `__mock/*` admin) as library + exe; fixtures (`sample.mp4`, `mock_t2v.api.json`, `mock_i2v.api.json`).
5. `HeartbeatService` + `ServerStatus` endpoint & hub event (works against Mock).
**Verification gates**
- G1.1 `dotnet build -warnaserror` clean; `dotnet ef migrations has-pending-model-changes` = none.
- G1.2 Unit: SQLite schema round-trip for every entity; WAL pragmas applied; GUIDv7 ordering; DateTimeOffset converter ordering test.
- G1.3 **Client contract tests vs in-proc Mock** (`ComfyUiClientContractTests`): upload→prompt→WS progress sequence→history→view (bytes equal fixture; Range works)→free→system_stats; `node_errors` surfaced as typed error; **OOM marker** emits `execution_error`; **ws_drop marker** closes socket and listener reconnects with same `clientId`; `offline` admin makes heartbeat → `Disconnected` then recovers.
- G1.4 Integration: `GET /api/server/status` over `WebApplicationFactory` pointing at Mock returns `Connected` + VRAM; SignalR test client receives `ServerStatus`.
- G1.5 `check-clean.ps1` passes.
**Exit:** `dotnet run` Api + MockComfy locally shows healthy status JSON.

## M2 — Persistent queue worker + template binder + ingest/ffmpeg
**Deliverables**
1. `Templates` slice: descriptor JSON Schema validation, import/validate/dry-run/activate, **`TemplateBinder`** (`03 §5`) + ops (`scale/offset/clamp/snap/map/format`, `size`, `frames`), `check-server`.
2. `Assets` slice: streamed upload, sha256 dedupe, ffprobe metadata, thumbnails, `AssetRemoteCopy`, `IAssetTransferStrategy` (`HttpUpload`; `SharedPath` stubbed behind interface).
3. `Jobs`/`Batches`/`Queue` slices: enqueue, matrix expansion (`cartesian|zip`, seed materialisation), reorder (gap keys), pause/resume, cancel, retry, delete.
4. `GpuWorker` + state machine + outbox→SignalR, `Reconciler`, failure taxonomy, OOM→`/free`→retry, auto-pause, free-on-idle, throttled `JobProgress`.
5. `IngestPipeline` (`/view` → tmp → ffprobe verify → poster → sidecars → `OutputClip`), startup tmp sweep, nightly `VACUUM INTO` backup.
**Verification gates**
- G2.1 **Binder golden tests**: for `mock_t2v`/`mock_i2v`, params ⇒ exact expected JSON; un-targeted nodes byte-identical; link-input targets rejected; invalid descriptors (V1–V9) each produce expected error; descriptor with `jsonPath` and with `ref` give identical results; 15 s/9:16/0.5 MP math tests for `frames`/`size`.
- G2.2 **State-machine tests** (every edge in `03 §2`, illegal edges throw), exactly-one-active invariant under concurrent claim attempts.
- G2.3 **Mock-integration**: single job end-to-end → `Completed`, clip on disk (mp4+poster+sidecars), `OutputClip` has seed/prompt/template version/frozen workflow, thumbnails exist, ffprobe metadata correct (incl. audio stream).
- G2.4 **Batch**: 2 prompts × 3 seeds × 2 assets = 12 jobs, preview count exact, runs strictly 1-at-a-time (emulator asserts max concurrency = 1), order honoured after reorder, pause stops claiming, resume continues.
- G2.5 **Fault matrix** (Mock): `oom` ⇒ `/free` called once then retry/`Failed(Oom)`; `node_error` ⇒ `Failed(Validation)` with no retry; `http500` on submit ⇒ reconcile with **no duplicate prompt** (`__mock/state.prompts` == 1); `ws_drop` mid-run ⇒ job still completes via history poll; `offline 20s` mid-run ⇒ run reconciled, no loss; `hang` ⇒ timeout failure; 3 consecutive failures ⇒ queue auto-paused + `Alert`.
- G2.6 **Crash-recovery**: kill/dispose host while `Running` and while `Ingesting`, restart on same DB+storage ⇒ reconciler converges with **no duplicate clip, no orphan `.part`**.
- G2.7 **Soak**: 200 mocked jobs with 10 % random faults ⇒ queue drains, 0 stuck non-terminal jobs, 0 duplicate `prompt_id`, memory flat (±10 %).
- G2.8 Idempotent uploads (same asset twice ⇒ one upload), cancel in each state, `Failed→retry` creates new `JobRun`.
**Exit:** all above green in CI-style single command.

## M3 — Web Studio UI: batch composer + live SignalR queue
**Deliverables**
1. `web/` Angular (standalone, signals, OnPush, SCSS dark theme, strict TS); OpenAPI-generated client (`npm run api:gen`), `SignalRService` (auto-reconnect, `seq` gap detect → refetch, signals store).
2. Shell + routes: **Compose**, **Queue**, **Library (assets)**, **Templates**, (Gallery stub).
3. **Batch Composer**: template picker (dynamic form generated from descriptor bindings), multi-line prompt variants, seed mode (fixed list / random N), aspect ratio/duration/megapixels/steps controls, asset multi-select → live **count + preview** → enqueue; single-job quick mode; drag-and-drop assets (CDK) onto start/end slots, drop files anywhere to upload.
4. **Asset library**: grid, upload progress, filter by MediaType/tag, thumbnails.
5. **Live Queue dashboard**: server badge (state/latency/VRAM bar), active job with step progress/ETA, pending list with **drag reorder**, pause/resume, cancel/retry/delete, batch rollups, alerts toasts, "Free VRAM".
6. Template import UI (upload workflow + descriptor, validation report, **dry-run diff view**).
**Verification gates**
- G3.1 `npm run lint`, `build` (prod, no budget errors), unit tests (`ng test`/Vitest or Karma per CLI default) for stores/form generation.
- G3.2 **Playwright E2E (Mock backend, `chrome` channel, deterministic cleanup):**
  - E1 upload 2 images → appear in library; E2 import mock templates, dry-run diff shows expected refs; E3 compose 2×3×2 matrix → preview says 12 → enqueue → queue shows 12;
  - E4 live progress bar advances (SignalR) and finishes; E5 drag-reorder changes execution order (assert via completed order); E6 pause/resume; E7 cancel running + retry failed;
  - E8 inject `[[mock:oom]]` ⇒ alert toast + retry visible; E9 `[[mock:ws_drop@5]]`/offline ⇒ badge flips `Disconnected→Connected` and job completes; E10 reload page mid-run ⇒ state restored.
- G3.3 axe-core accessibility smoke on Compose & Queue (no critical violations).
- G3.4 `check-clean.ps1` passes after E2E (**zero leftover scratch/temp files or processes**).

## M4 — Brainstorming gallery + triage + re-seed / frame-extract loop
**Deliverables**
1. **Gallery**: virtual-scrolled responsive grid, muted looping auto-play of **visible** clips only (IntersectionObserver, max ~6 concurrent, `preload=metadata`, poster first), keyset infinite scroll, filters (status, tag, collection, project, text search, template), sort (newest, status change).
2. **Rapid triage**: full-screen "theatre" view; keyboard map — `←/→ j/k` navigate, `Space` play/pause, `s` Star, `a` Approve, `p` Published, `x` Archive, `i` Inbox, `t` tag, `c` collection, `r` re-run new seed, `f` extract frame at current time, `z` undo, `?` help; bulk select (`shift`-click) actions; status counters tabs (Inbox/Starred/Approved/Published/Archived).
3. **Provenance panel**: prompt, seed, template+version, inputs (thumbnails), metrics (queue wait/exec), frozen workflow download.
4. **One-click loops**: *Re-run with new seed* (→ new Job with `ParentClipId`, appears in queue), *Extract frame as new input asset* (scrubber → asset library, "use as start frame" shortcut into Composer), lineage view (parent/children).
5. Tags, collections (drag clips into collections), published URL/note fields.
**Verification gates**
- G4.1 Integration tests: keyset pagination stability, bulk status, provenance completeness (every clip resolves params+frozen workflow+assets), rerun lineage, extract-frame ⇒ Image asset with `DerivedFromClipId` and correct dimensions, soft delete behaviours.
- G4.2 **Playwright E2E**: E11 gallery loads clips from a seeded Mock batch, only visible videos play (assert `paused` state of off-screen), E12 keyboard triage across 10 clips ⇒ statuses persisted after reload, `z` undo, E13 re-run new seed ⇒ new job shows in queue with different seed and completes ⇒ new clip with `ParentClipId`, E14 extract frame ⇒ asset appears in library and is selectable in Composer, E15 tag/collection filtering, E16 provenance panel matches DB.
- G4.3 Performance: gallery with 2 000 seeded clips scrolls at ≥ 50 fps equivalent (no long tasks > 100 ms in trace), API list p95 < 100 ms (local).
- G4.4 `check-clean.ps1` passes.

## M5 — Live remote cutover, hardening & Phase-2 R2V readiness (**requires server online**)
**Pre-reqs:** `05_REMOTE_SERVER_CHECKLIST.md` results (R01–R19) pasted in; workflows exported to `workflows/_incoming/`.
**Deliverables**
1. Fill capability flags (R11/R12) from facts; configure `appsettings.RemoteLan.json` with the real `BaseUrl` (user-provided).
2. Generate/confirm **real template descriptors** from exports (agent drafts, you approve via dry-run diff); `check-server` ⇒ all `class_type`s present.
3. Adjust only **data**: output selectors, constraints, timeouts, `Free:*` policy from VRAM/runtime facts.
4. Topology B packaging: `dotnet publish` self-contained + Angular in `wwwroot`, Windows Service install script (`scripts/Install-Service.ps1`, **runs only on your explicit instruction**), `appsettings.CoLocated.json`, optional `Auth:ApiKey`.
5. Phase-2 readiness: `SharedPathStrategy` implemented & validated; upload of a large test video; `r2v` template (if exported) imports with `reference_video`/`reference_audio` bindings; asset library video/audio previews.
6. Ops: log rotation verified, backup/restore drill, README runbook.
**Verification gates (Live — user-supervised)**
- **L0 Read-only contract** (`Category=Live`, auto): `system_stats`, `object_info`, `queue`, `history` parse into DTOs; heartbeat ⇒ `Connected` with real VRAM numbers.
- **L1 Template validation**: both real templates pass V1–V9 + `check-server`; dry-run diffs reviewed by you.
- **L2 Live smoke (cheapest settings)**: t2v job (~short duration, low steps) ⇒ WS progress visible in UI ⇒ ingest ⇒ MP4 plays in gallery with audio, poster, correct ffprobe metadata, provenance complete.
- **L3 i2v smoke** with uploaded start (and end) image ⇒ same assertions; upload cached on second run.
- **L4 Queue continuity**: enqueue 5 mixed jobs ⇒ GPU never idle between jobs (gap between `execution_success` of N and `execution_start` of N+1 < 5 s) — measured from `JobRun` timestamps.
- **L5 Resilience drills (you trigger, we observe):** (a) unplug LAN / disable NIC 30 s mid-run, (b) `wsl --shutdown` is **not** part of the test unless you choose to — otherwise simulate by Mock; (c) restart backend mid-run ⇒ reconciler converges; no duplicate prompts in ComfyUI `/history`.
- **L6 VRAM hygiene**: manual "Free VRAM" and idle-free confirmed via `system_stats` before/after.
- **L7 Phase-2 probe**: large video upload via Http vs SharedPath timing; `r2v` dry-run.
- **L8 Cleanup:** Playwright live-smoke spec (`@live`, opt-in) leaves no scratch files; test clips tagged `live-smoke` and archived/deleted by test fixture (remote ComfyUI `output/` files are **not** deleted — policy: backend never deletes remote files).
**Exit:** you sign off on L0–L8; tag `v1.0.0`.

---

## Suggested timeline for "today"
Now → server online: **M0 → M1 → M2** (fully mocked). When the server is reachable: run checklist (`05`) in parallel to M3/M4 (UI work doesn't need it). Finish with M5 once exports are in `workflows/_incoming/`.

## Risk register
| Risk | Mitigation |
|---|---|
| Real ComfyUI diverges from Mock | Contract-test suite is protocol-faithful and reused live (L0); capability flags default conservative |
| Duplicate submission on ambiguous POST | write-ahead `JobRun`, client `prompt_id` when supported, `extra_data` tag + `/queue` reconcile |
| WSL2 idles/dies | heartbeat + reconcile + auto-pause; ops checklist §A5/§B6 |
| 27.8 GB free on dev C: | media root configurable, dev tests use tiny fixtures; soak runs delete their temp dirs |
| Browser H.264 playback in tests | use Chrome/Edge channel |
| SQLite single writer | short transactions, WAL, one worker; load-tested in G2.7 |
