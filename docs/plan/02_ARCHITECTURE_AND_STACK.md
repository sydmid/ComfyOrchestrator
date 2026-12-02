# 02 — Architecture & Stack

## 1. Stack selection (lean, home-lab, `net10.0` LTS)

| Concern | Choice | Justification / rejected |
|---|---|---|
| Runtime | **.NET 10 (LTS)**, SDK 10.0.103 installed | Latest LTS; C# 14; `Guid.CreateVersion7()`; built-in OpenAPI |
| API style | **ASP.NET Core Minimal APIs** + `MapGroup` per feature + endpoint filters | Less ceremony than Controllers; no MVC pipeline needed; one file per slice endpoint set. Controllers rejected: filters/model-binding features unused |
| Architecture | **Vertical Slice modular monolith** (`Features/<Slice>/` holds endpoints, handler, DTOs, validators, EF config) | Changes stay local; no MediatR (commercial licence now) — slices are plain classes/static handlers injected via DI. No Clean-Architecture layer cake |
| Worker | **`BackgroundService` (`GpuWorker`)** + `System.Threading.Channels` as **wake-up signal only**; **DB is the source of truth** | Channel is volatile; the persistent queue is the table. Channel just avoids polling latency (plus 5 s safety timer) |
| Real-time | **SignalR** (`/hubs/studio`) | Native, auto-reconnect JS client, groups, MessagePack optional |
| HTTP resilience | `IHttpClientFactory` + **`Microsoft.Extensions.Http.Resilience`** (Polly v8) | Standard handler for **idempotent GETs** only; **no auto-retry on `POST /prompt`** (see §5) |
| Persistence | **EF Core 10 + SQLite (WAL)** | See matrix §2 |
| WS client | `System.Net.WebSockets.ClientWebSocket` in a `ComfyWsListener` hosted service w/ jittered exponential backoff | No extra dependency |
| JSON | `System.Text.Json` + `JsonNode` (editing workflow graphs); optional `JsonPath.Net` for advanced `jsonPath` bindings | `{nodeId}.{inputKey}` refs need no library |
| Media | `ffmpeg`/`ffprobe` via thin `Process` wrapper (`IMediaTool`) | no wrapper NuGet needed |
| Logging | `Microsoft.Extensions.Logging` + **Serilog** file sink (rolling) | 24/7 service needs durable logs |
| API contract | `Microsoft.AspNetCore.OpenApi` → `/openapi/v1.json` → generated TS client | typed UI ↔ API |
| Hosting | `UseWindowsService()` for Co-Located prod; Kestrel; Angular build served from `wwwroot` (single deployable) | no IIS, no Docker |
| Unit/integration tests | **xUnit v3**, `WebApplicationFactory`, **Shouldly** (FluentAssertions v8 is paid) | |
| E2E | **Playwright (`@playwright/test`, TypeScript)** against Chrome/Edge channel | H.264 playback works |
| Packages policy | `Directory.Packages.props` (central versions). **Versions resolved at M1 with `dotnet package search`/`npm view`, then pinned** — no version numbers are assumed in this plan | |

### 1.1 Backend slices
`Assets`, `Templates` (+ `TemplateBinder`), `Jobs`, `Batches`, `Queue` (worker, state machine, reconciler), `Clips`, `Collections/Tags`, `Server` (health, heartbeat, VRAM), `Hub`. Cross-cutting infra: `Persistence`, `Storage`, `Media`, `Comfy` (client), `Options`.

### 1.2 Frontend decision: **Angular (standalone components + Signals)** vs Blazor

| Criterion (media-heavy studio) | Angular | Blazor (Interactive Auto/Server/WASM) | Winner |
|---|---|---|---|
| Video gallery: many `<video>` w/ IntersectionObserver play/pause, `preload` control, Range streaming | Direct DOM; CDK virtual scroll; `@defer` | Every observer/play call crosses JS interop; Server mode adds latency per event | Angular |
| Drag-and-drop uploads + reorder queue | `@angular/cdk/drag-drop` mature; native `File`/`DataTransfer` streaming with progress | Needs JS interop or `InputFile` (Server-mode streams over circuit — fragile for 100 MB+ videos) | Angular |
| Keyboard-driven triage (j/k/s/a/x…) | `HostListener`/directives, zero latency | Server mode round-trips each keypress | Angular |
| Live SignalR progress | `@microsoft/signalr` → `toSignal`/signals, throttled | C# client, fine, but circuit + SignalR = 2 realtime channels in Server mode | Angular (slight) |
| Typed contract | OpenAPI → generated TS client | Shared C# DTOs (nice) | Blazor (slight) |
| Toolchain cost | Needs Node (**already installed: v22.17.1**) | Pure .NET | Blazor |
| Reconnect robustness 24/7 | Stateless SPA; reload = recover | Server circuit loss ⇒ UI state loss | Angular |
| Test tooling | Playwright first-class either way | same | tie |

**Pick: Angular** (current stable at M3; project-local CLI via `npx`, `npm`, SCSS, standalone, signals, zoneless-ready, `ChangeDetectionStrategy.OnPush`). UI libs: Angular CDK only + hand-rolled CSS (dark theme) — no heavy component suite.

## 2. Database decision matrix (single-user home lab)

| Criterion (weight) | SQLite WAL | PostgreSQL | SQL Server |
|---|---|---|---|
| Ops burden (×3) | **5** — one file, nothing to run | 2 — service + backups | 2 — not installed locally (client only) |
| Fits dev machine today (×3) | **5** — zero install | 1 — absent | 1 — no engine found |
| Co-located on Win11 server (×2) | **5** | 3 | 3 |
| Concurrency for 1 worker + few UI users (×2) | 4 — single writer, WAL + `busy_timeout` plenty | 5 | 5 |
| Backup/portability (×2) | **5** — `VACUUM INTO` / file copy | 4 | 3 |
| Query features (FTS, JSON) (×1) | 4 — FTS5 + JSON1 | 5 | 4 |
| **Weighted (max 65)** | **62** | 38 | 35 |

Escape hatch (unscored): EF Core provider swap to PostgreSQL stays possible because no provider-specific SQL is used apart from an optional FTS5 migration.

**Pick: SQLite (WAL).** Pragmas at connection: `journal_mode=WAL; synchronous=NORMAL; busy_timeout=5000; foreign_keys=ON`. Rules: single writer discipline (short transactions), DateTimes stored as UTC ISO-8601 TEXT / `DateTimeOffset` via value converter (SQLite can't order `DateTimeOffset` natively), enums as strings, IDs = GUIDv7 (sortable). Nightly `VACUUM INTO backups/…` (keep 7). Postgres remains a config-level swap if ever needed.

## 3. Component diagram

```mermaid
flowchart LR
  subgraph Browser
    UI[Angular Studio UI\nsignals + CDK + SignalR client]
  end
  subgraph Backend["ComfyOrchestrator.Api (single process)"]
    API[Minimal API slices]
    HUB[SignalR StudioHub]
    W[GpuWorker\nBackgroundService]
    REC[Reconciler]
    HB[HeartbeatService\n/system_stats]
    WS[ComfyWsListener\n/ws?clientId]
    ING[IngestPipeline\n/view → ffprobe/ffmpeg]
    BIND[TemplateBinder\npure function]
    DB[(SQLite WAL)]
    FS[(Storage Root\nassets · clips · tmp)]
    CH{{Channel wake-up}}
  end
  subgraph Comfy["IComfyUiClient"]
    HTTP[HttpComfyUiClient\nIHttpClientFactory+Resilience]
    MOCK[MockComfy Emulator\nHTTP+WS, port 8189]
  end
  REAL[(Real ComfyUI\nWin11 + WSL2)]
  UI <-->|REST + media Range| API
  UI <-->|events| HUB
  API --> DB
  API -->|enqueue| CH --> W
  W --> DB
  W --> BIND --> HTTP
  W --> ING --> FS
  REC --> DB
  HB --> HTTP
  WS -->|progress| HUB
  WS --> W
  HTTP -->|Provider=Http| REAL
  HTTP -.->|BaseUrl=mock| MOCK
```

`ComfyUi:Provider = Http` (real or emulator via `BaseUrl`) | `InMemoryFake` (pure unit tests). The emulator speaks the **real wire protocol**, so `HttpComfyUiClient` is exercised identically in dev, CI and live.

## 4. Deployment topologies (identical code, different config)

```mermaid
flowchart TB
  subgraph A["(A) Remote-LAN — dev / split host"]
    direction LR
    A1[Dev PC or LAN box\nAPI + Angular] -- "LAN HTTP/WS\nComfyUi:BaseUrl=http://&lt;TBD&gt;:8188" --> A2[Win11 server\nWSL2 ComfyUI\n--listen exposed on LAN]
  end
  subgraph B["(B) Co-Located — prod on ComfyUI server"]
    direction LR
    B0[Browsers on LAN] -- "https/http :5080\n(only exposed surface)" --> B1
    subgraph B1[Win11 server]
      B2[API + Angular\nWindows Service] -- "127.0.0.1:8188" --> B3[WSL2 ComfyUI\nbound to localhost only]
    end
  end
```

| | (A) Remote-LAN | (B) Co-Located |
|---|---|---|
| `ComfyUi:BaseUrl` | `http://<TBD LAN host>:<port>` | `http://127.0.0.1:8188` |
| ComfyUI exposure | Must be LAN-reachable (portproxy/`--listen`) → **unauthenticated `/view`, `/prompt` exposed to the LAN**; restrict firewall rule to the dev PC's IP only | **Stays loopback-only**; nothing of ComfyUI on LAN |
| Media to browser | Always via **our API** (`/api/clips/{id}/video`, Range-enabled) — UI never talks to ComfyUI | same |
| Asset transfer | HTTP upload (default) | HTTP upload to localhost, or SharedPath (Phase 2) |
| Latency/failure surface | LAN blips, WSL restarts, server sleep | Only WSL restarts/OOM |
| Kestrel bind | `http://localhost:5080` | `http://0.0.0.0:5080` + `Auth:ApiKey` (+ optional HTTPS cert) |
| Config files | `appsettings.RemoteLan.json` | `appsettings.CoLocated.json` |

Switching = change `appsettings.*.json`/env vars only. **Rule:** no code branch on topology; the optional `ComfyUi:Mode` is purely informational (UI badge, warnings such as "ComfyUI is exposed on LAN").

### Config surface (all values below are *keys*; no real hosts/IDs shipped)
```jsonc
{
  "ComfyUi": {
    "Provider": "Http",                   // Http | InMemoryFake
    "BaseUrl": "http://127.0.0.1:8189",  // dev default = Mock emulator. REAL URL set by you later (R01)
    "Headers": {},                        // optional (reverse proxy auth)
    "HeartbeatSeconds": 10,
    "RequestTimeoutSeconds": 30,
    "AssetTransfer": "Http",              // Http | SharedPath
    "InputSharePath": null,               // R13
    "Capabilities": { "SupportsClientPromptId": false, "InterruptIsScoped": false }, // R11/R12 (overridable; auto-probed later)
    "Free": { "Policy": "OnOomAndIdle", "IdleMinutes": 10 }  // Never|OnOom|OnOomAndIdle|AfterEachJob
  },
  "Queue": { "MaxOomRetries": 1, "MaxAttempts": 3, "JobTimeoutMinutes": 30, "AutoPauseAfterConsecutiveFailures": 3 },
  "Storage": { "Root": "./.data" },
  "Media": { "FfmpegPath": "ffmpeg", "FfprobePath": "ffprobe" },
  "Auth": { "ApiKey": null }
}
```

## 5. Resilience & GPU feeding design

**Worker loop (single GPU ⇒ concurrency 1):**
1. Wait for wake-up (channel / 5 s timer). Skip if `queue.paused` or `ConnectionState != Connected`.
2. Claim head `Pending` job by `(QueueOrder asc)` in one transaction → `PreparingAssets` (writes `JobRun` row **before** any network call = write-ahead).
3. Ensure inputs on server (`AssetRemoteCopy`; upload via `POST /upload/image`, content-hash filenames ⇒ idempotent, `overwrite=true`).
4. `TemplateBinder.Bind()` → frozen workflow stored in `JobRun.ResolvedWorkflowJson`.
5. `POST /prompt` with `client_id`, our `prompt_id` (if `SupportsClientPromptId`) and `extra_data.orchestrator = {jobRunId}` → `Submitted`.
6. WS `execution_start`→`Running`; `progress`/`executing`/`executed` → SignalR (throttled ≤ 4 Hz/job). `execution_success` or history poll → `Ingesting`.
7. Ingest (see §6) → `Completed`; wake-up immediately for the next job (see overlap rule below, so the GPU never waits on ingest).

**Keep-the-GPU-fed refinement ("1 job at a time" honoured):** the worker may submit job N+1 to ComfyUI's own queue **only after** N reaches `Ingesting` (i.e. ComfyUI has finished N) — ingest of N then overlaps GPU execution of N+1. State machine remains one-active-GPU-job. Implemented as: `Ingesting` runs in a separate `IngestWorker` task; GPU dispatcher proceeds as soon as the previous run leaves `Running`.

**Failure taxonomy & handling**

| Kind | Detect | Action |
|---|---|---|
| Network blip / timeout / 5xx on GET | Resilience handler (retry ×3 w/ jitter, circuit breaker) | transparent |
| `POST /prompt` network error (**ambiguous** whether accepted) | exception | **No blind retry.** Reconcile: `GET /history/{prompt_id}` / `GET /queue` (match `prompt_id` or `extra_data.orchestrator.jobRunId`); accepted ⇒ continue, absent ⇒ safe re-POST |
| `POST /prompt` 400 `node_errors` | HTTP 400 | `Failed` (`FailureKind=Validation`), **no retry**, errors stored, UI shows offending node |
| WS drop | socket close/exception | reconnect w/ same `clientId`, backoff 1→30 s + jitter; meanwhile **poll `/history/{prompt_id}`** every 5 s — job correctness never depends on WS |
| Server offline / WSL restart | heartbeat fails ×2 → `Disconnected` | worker idles; active run → reconcile on reconnect: history has result ⇒ `Ingesting`; not in queue/history ⇒ run `Lost` → job back to `Pending` (`AttemptCount++`, `MaxAttempts`) |
| OOM (`execution_error`, exception text matches CUDA/`OutOfMemory`/allocation) | WS/history | `POST /free {unload_models,free_memory}` → retry ≤ `MaxOomRetries`; then `Failed (Oom)` |
| Backend crash/restart | on startup `Reconciler` scans non-terminal jobs | same reconcile as above (idempotent) |
| Repeated failures | `AutoPauseAfterConsecutiveFailures` | queue **auto-paused** with reason, UI alert; user resumes |
| Cancel | user | `Pending`⇒`Cancelled`; `Submitted`⇒`POST /queue {delete:[id]}`; `Running`⇒ `POST /interrupt` (only if our prompt is the running one unless `InterruptIsScoped`) |

**Heartbeat:** `GET /system_stats` every `HeartbeatSeconds` → `ServerStatus {state, latencyMs, vramTotal, vramFree, comfyVersion, lastSeen}` → SignalR `ServerStatus`; state machine `Unknown→Connected⇄Degraded(latency/ vram<5%)→Disconnected`; transitions logged to `ConnectionEvent`.

**VRAM hygiene (`POST /free`):** per `Free:Policy`: after OOM; when queue idle > `IdleMinutes` (releases VRAM for your other work on that GPU); optional after each job (slow: reloads models) — default is **not** per job. UI has manual "Free VRAM" button. Backend **never deletes** anything on the remote server.

## 6. Storage layout & media pipeline

```
{Storage:Root}/
  db/studio.db (+ -wal, -shm)
  backups/studio-YYYYMMDD.db
  assets/{sha[0..2]}/{sha256}.{ext}            # content-addressed originals (dedupe)
  assets/{sha[0..2]}/{sha256}.thumb.jpg
  clips/{yyyy}/{MM}/{clipId}/clip.mp4
                            /poster.jpg
                            /probe.json          # ffprobe -show_format -show_streams
                            /provenance.json     # sidecar: params, seed, template key+version, prompt_id, metrics
                            /workflow.frozen.json# exact workflow submitted
  tmp/                                           # *.part during download; swept on startup
```
Sidecars make the archive **rebuildable** if the DB is lost.

**Ingest steps** (atomic, resumable): resolve output from `/history/{id}.outputs` using template `outputs[]` selector → `GET /view?filename&subfolder&type` streamed to `tmp/{guid}.part` (hash while writing) → `ffprobe` → verify: has video stream, duration within expected ±, non-zero size → `File.Move` into place → poster: `ffmpeg -ss <mid> -i clip.mp4 -frames:v 1 -vf scale=-2:640 -q:v 3 poster.jpg` → write sidecars → single DB transaction creates `OutputClip` (+ `Completed`). Failure ⇒ job stays `Ingesting`, retried (idempotent by `{promptId, sourceFile}`); remote file untouched.
**Extract frame as asset:** `ffmpeg -ss <t> -i clip.mp4 -frames:v 1 frame.png` → `Asset(Origin=ExtractedFromClip, DerivedFromClipId)` (full-res PNG, dedupe by sha).
**Media serving:** `Results.File(..., enableRangeProcessing:true)`, `Cache-Control: immutable` for content-addressed paths; UI never receives ComfyUI URLs.

## 7. Local-first mockability

`IComfyUiClient` (all calls cancellable):
`GetSystemStatsAsync`, `GetObjectInfoAsync`, `UploadAsync(stream,name,type,subfolder,overwrite)`, `SubmitPromptAsync(workflow, clientId, promptId?, extraData)`, `GetHistoryAsync(promptId)`, `GetQueueAsync`, `DeleteQueuedAsync`, `InterruptAsync`, `ViewAsync(file)→Stream`, `FreeAsync`, `ConnectEventsAsync(clientId) → IAsyncEnumerable<ComfyEvent>` (typed events: `Status`, `ExecutionStart`, `Executing(node|null)`, `Progress(node,value,max)`, `Executed(node,output)`, `ExecutionSuccess`, `ExecutionError(...)`, `ExecutionInterrupted`).

**MockComfy Emulator** (`ComfyOrchestrator.MockComfy`: library + standalone exe, port 8189, hostable in-proc by tests):
- Endpoints: `POST /upload/image` · `POST /prompt` (validates flat API-format; rejects UI-format/links to missing nodes with `node_errors`) · `GET /history[/{id}]` · `GET/POST /queue` · `POST /interrupt` · `POST /free` · `GET /system_stats` (simulated `devices[]` with moving VRAM) · `GET /object_info` (fixture) · `GET /view` (serves a bundled sample MP4 with Range) · `GET /ws?clientId=` (messages mimic real event sequence; per-step delay `Mock:StepDelayMs`, `Mock:TimeScale`).
- Fault injection (deterministic): **(1)** magic marker in the *prompt text* `[[mock:oom]]`, `[[mock:node_error]]`, `[[mock:slow]]`, `[[mock:ws_drop@5]]`, `[[mock:http500]]`, `[[mock:hang]]`; **(2)** admin API `POST /__mock/faults`, `GET /__mock/state` (call counts: prompts, frees, uploads), `POST /__mock/reset`, `POST /__mock/offline?seconds=N` (refuse connections / close sockets).
- Fixtures: `tests/fixtures/workflows/mock_t2v.api.json`, `mock_i2v.api.json` use obviously fake `Mock*` node types (**no MiniMax IDs are invented**), and `tests/fixtures/sample.mp4` (tiny, with stereo audio; generated once with ffmpeg and committed).
- Same **contract test suite** runs against Mock now and (read-only subset, `Category=Live`, env-gated) against the real server in M5.

## 8. Security (home lab, minimal)
Co-Located: bind `0.0.0.0:5080`, optional `Auth:ApiKey` (header `X-Api-Key`, enforced by endpoint filter + SignalR access-token query), CORS locked to configured origins, upload size caps/extension sniffing (ffprobe), path traversal-safe storage keys (GUID/sha only, never user filenames). Remote-LAN: if ComfyUI had to be exposed, restrict Windows firewall scope to the dev PC IP.

## 9. Phase-2 (`r2v`, video/audio refs) extension points — all present in the schema from M1
- `Asset.MediaType ∈ {Image, Video, Audio}` + probe metadata columns (duration, fps, channels) populated for all types.
- `JobAsset(JobId, Role, Ordinal)` — roles are free strings (`reference_video`, `reference_audio`, `first_frame`, …) ⇒ no migration for new roles.
- Template binding type `media` with `accepts: [..]` and `cardinality {min,max}` (multi-ref); `TemplateBinder` is media-agnostic: it only substitutes remote filenames (`mediaRefFormat`).
- `IAssetTransferStrategy`: `HttpUploadStrategy` (**streamed** multipart, no buffering, progress events; verify via `/object_info` input list / `/view?type=input`) and `SharedPathStrategy` (write straight into SMB / `\\wsl$\<distro>\…\input`, then verify visibility) selected by `ComfyUi:AssetTransfer`; large-video behaviour validated in M5.
- UI asset library already filters by `MediaType`; upload dropzone accepts video/audio when any active template declares such a role.
- Unknown: whether ComfyUI `/upload/image` accepts non-image files for your loader nodes → verified in live smoke (R13).
