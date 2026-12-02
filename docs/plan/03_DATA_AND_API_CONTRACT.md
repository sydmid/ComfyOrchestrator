# 03 — Data & API Contract

Conventions: IDs = **GUIDv7** (TEXT). Times = UTC ISO-8601 TEXT. Enums = strings. JSON columns = TEXT (validated in code). Soft delete via `DeletedAt` on Assets/Clips. SQLite pragmas per `02 §2`.

## 1. Relational schema

```mermaid
erDiagram
  Project ||--o{ Collection : has
  Project ||--o{ Job : has
  Project ||--o{ Batch : has
  Collection ||--o{ CollectionClip : contains
  OutputClip ||--o{ CollectionClip : in
  WorkflowTemplate ||--o{ Job : "used by (pinned version)"
  Batch ||--o{ Job : expands
  Job ||--o{ JobAsset : inputs
  Asset ||--o{ JobAsset : used
  Asset ||--o{ AssetRemoteCopy : "uploaded to"
  Job ||--o{ JobRun : attempts
  JobRun ||--o| OutputClip : produces
  OutputClip ||--o{ OutputClip : "rerun lineage (ParentClipId)"
  OutputClip ||--o{ Asset : "extracted frame (DerivedFromClipId)"
  OutputClip ||--o{ ClipTag : tagged
  Tag ||--o{ ClipTag : ""
  Asset ||--o{ AssetTag : tagged
  Tag ||--o{ AssetTag : ""
```

| Table | Columns (PK **bold**, FK →, notable indexes) |
|---|---|
| **Project** | **Id**, Name, Description?, CreatedAt, ArchivedAt? |
| **Collection** | **Id**, ProjectId→, Name, Description?, SortOrder, CreatedAt · UQ(ProjectId, Name) |
| **CollectionClip** | **(CollectionId→, ClipId→)**, SortOrder, AddedAt |
| **Asset** | **Id**, ProjectId? (null = global library), `MediaType` (`Image\|Video\|Audio`), OriginalFileName, StoragePath (relative), Sha256, SizeBytes, MimeType, Width?, Height?, DurationMs?, Fps?, HasAudio?, AudioChannels?, ProbeJson?, ThumbPath?, `Origin` (`Upload\|ExtractedFromClip\|Generated`), DerivedFromClipId?→OutputClip, DerivedAtMs?, Label?, CreatedAt, DeletedAt? · UQ(Sha256) (dedupe), IX(MediaType, CreatedAt) |
| **AssetRemoteCopy** | **(AssetId→, ServerKey)**, RemoteName, RemoteSubfolder, RemoteType (`input`), Transfer (`Http\|SharedPath`), UploadedAt, VerifiedAt? — `ServerKey` = hash(BaseUrl) so Mock/real servers don't collide |
| **WorkflowTemplate** | **Id**, Key, Version, Kind (`t2v\|i2v\|r2v\|other`), DisplayName, WorkflowJson (frozen **API-format**), WorkflowSha256, DescriptorJson (bindings, §4), DescriptorSchemaVersion, IsActive, Notes?, CreatedAt · UQ(Key, Version). **Immutable**: edits ⇒ new Version; at most one active version per Key |
| **Batch** | **Id**, ProjectId→, Name, TemplateId→, MatrixJson (axes + mode as submitted), JobCount, CreatedAt |
| **Job** | **Id**, ProjectId→, BatchId?→, TemplateId→ (pinned version), `ParamsJson` (fully resolved logical params **incl. concrete seed**), Label?, `State`, QueueOrder (long, gap 1024), AttemptCount, MaxAttempts, CancelRequested, ParentClipId?→OutputClip, FailureKind? (`Validation\|Oom\|Timeout\|Lost\|Transient\|Ingest\|Unknown`), LastError?, CreatedAt, UpdatedAt, StartedAt?, CompletedAt? · IX(State, QueueOrder), IX(BatchId) |
| **JobAsset** | **(JobId→, Role, Ordinal)**, AssetId→ — Role = logical binding name (`start_image`, `end_image`, `reference_video`, …) |
| **JobRun** | **Id**, JobId→, AttemptNo, ServerKey, ClientId, PromptId (UQ), `State` (`Preparing\|Submitted\|Running\|Succeeded\|Failed\|Interrupted\|Lost`), `ResolvedWorkflowJson` (exact graph POSTed), SubmittedAt?, StartedAt?, FinishedAt?, QueueWaitMs?, ExecMs?, PeakVramBytes?, NodeErrorsJson?, ErrorType?, ErrorMessage?, TracebackTrunc?, HistoryJson? (raw `/history/{id}` entry), ComfyVersion?, FreeCalled · UQ(JobId, AttemptNo) |
| **OutputClip** | **Id**, JobRunId→ (UQ), JobId→, ProjectId→, `Status` (`Inbox\|Starred\|Approved\|Published\|Archived`), StatusChangedAt, Note?, PublishedAt?, PublishedUrl?, StoragePath, PosterPath, Sha256, SizeBytes, DurationMs, Width, Height, Fps, VideoCodec, HasAudio, AudioCodec?, AudioChannels?, ProbeJson, Prompt (denormalised, for search), Seed, TemplateKey, TemplateVersion, SourceFile (remote filename), ParentClipId?→, IngestedAt, DeletedAt? · IX(Status, IngestedAt DESC), IX(ProjectId, IngestedAt) |
| **Tag** | **Id**, Name (UQ NOCASE), Color? |
| **ClipTag** / **AssetTag** | **(ClipId\|AssetId→, TagId→)** |
| **Setting** | **Key**, Value — `queue.paused`, `queue.pausedReason`, `comfy.clientId` (stable across restarts) |
| **ConnectionEvent** | **Id**, At, State, Detail, LatencyMs? (ring-trimmed to last 1000) |

**Provenance guarantee:** `OutputClip → JobRun.ResolvedWorkflowJson + HistoryJson`, `Job.ParamsJson`, `JobAsset → Asset(sha256)`, `JobRun` metrics — plus on-disk sidecars (`provenance.json`, `workflow.frozen.json`).
**Phase-2 safe:** new media roles/types/templates/descriptor ops need **no** schema migration (strings + JSON).

## 2. Job state machine

```mermaid
stateDiagram-v2
  [*] --> Pending
  Pending --> PreparingAssets: worker claims head (queue not paused, server Connected)
  PreparingAssets --> Submitted: assets on server + bind OK + POST /prompt accepted
  Submitted --> Running: WS execution_start / queue shows running
  Running --> Ingesting: execution_success / history has outputs
  Ingesting --> Completed: clip stored + OutputClip committed
  PreparingAssets --> Failed: upload/bind error (permanent)
  Submitted --> Failed: node_errors / validation
  Running --> Failed: execution_error (non-OOM or OOM retries exhausted) / timeout
  Ingesting --> Failed: ingest retries exhausted
  PreparingAssets --> Pending: transient / Lost (AttemptCount++ < MaxAttempts)
  Submitted --> Pending: Lost / reconcile finds nothing
  Running --> Pending: OOM (after POST /free, ≤ MaxOomRetries) / Lost
  Failed --> Pending: user Retry (new JobRun)
  Pending --> Cancelled: user cancel
  PreparingAssets --> Cancelled: cancel
  Submitted --> Cancelled: cancel (POST /queue delete)
  Running --> Cancelled: cancel (POST /interrupt)
  Cancelled --> [*]
  Completed --> [*]
```
Rules: every transition is a **single DB transaction** that also appends the SignalR notification to an in-process outbox flushed after commit. Exactly **one** job in `PreparingAssets|Submitted|Running` at a time (enforced by claim query + partial unique index emulation: `SELECT … WHERE NOT EXISTS (active)` inside `BEGIN IMMEDIATE`). **Queue-level** `paused` flag (not a job state): pause stops *claiming*; the running job finishes unless user cancels. `Failed → Pending` and "Re-run" create a **new `JobRun`** / new `Job` respectively; terminal rows are never mutated except `CancelRequested`.
**Reconciler (startup + on reconnect):** for each job in `PreparingAssets|Submitted|Running|Ingesting`: has `JobRun.PromptId` → `GET /history/{id}` (done ⇒ `Ingesting`; `status_str=error` ⇒ failure path) → else `GET /queue` (present ⇒ resume WS tracking) → else mark run `Lost`, job → `Pending`. `Ingesting` with partial files ⇒ restart ingest (idempotent).

## 3. REST API (`/api`, JSON, OpenAPI at `/openapi/v1.json`; errors = RFC 7807 problem+json)

| Group | Endpoint | Notes |
|---|---|---|
| Server | `GET /server/status` | state, latency, VRAM, version, capabilities, mode, queue paused |
| | `POST /server/free` | manual `POST /free` |
| | `GET /healthz`, `GET /readyz` | liveness / DB+storage ok |
| Queue | `GET /queue?state=&batchId=&cursor=` | ordered jobs w/ progress |
| | `POST /queue/pause` · `POST /queue/resume` | persisted flag |
| | `POST /queue/reorder` `{jobId, beforeJobId?\|afterJobId?}` | gap-based `QueueOrder`; rebalance when gap < 2 |
| | `POST /queue/clear-pending` | cancels all `Pending` (confirm in UI) |
| Jobs | `POST /jobs` `{templateId, params, assets:{role:[assetId]}, projectId}` | seed resolved at enqueue |
| | `GET /jobs/{id}` (runs, metrics, errors) · `POST /jobs/{id}/cancel` · `POST /jobs/{id}/retry` · `DELETE /jobs/{id}` (non-active only) | |
| Batches | `POST /batches/preview` `{matrix}` → `{count, jobs[≤50 sample], warnings}` | cap `Queue:MaxBatchSize` (default 500) |
| | `POST /batches` `{matrix}` → creates N jobs atomically · `GET /batches/{id}` (progress rollup) · `POST /batches/{id}/cancel` | |
| Assets | `POST /assets` (multipart, **streamed**, sha-dedupe, ffprobe) · `GET /assets?mediaType=&q=&tag=&cursor=` · `GET /assets/{id}` · `PATCH /assets/{id}` (label, tags) · `DELETE /assets/{id}` (soft; blocked if queued) | |
| | `GET /assets/{id}/content` (Range) · `GET /assets/{id}/thumb` | |
| | `POST /assets/from-clip` `{clipId, atMs}` | extract frame → new Image asset |
| Templates | `GET /templates/schema` (descriptor JSON Schema) · `POST /templates/validate` · `POST /templates/import` (workflow JSON + descriptor) · `GET /templates`, `GET /templates/{id}` · `POST /templates/{id}/activate` · `POST /templates/{id}/dry-run` `{params, assets}` → resolved workflow + write-diff (**no submission**) · `POST /templates/{id}/check-server` (compare `class_type`s with `/object_info`) | |
| Clips | `GET /clips?status=&tag=&collection=&project=&q=&sort=&cursor=` (keyset pagination) · `GET /clips/{id}` · `PATCH /clips/{id}` `{status?,note?,publishedUrl?,tags?}` · `POST /clips/bulk` `{ids, status\|addTag\|collection}` · `DELETE /clips/{id}` (soft) | |
| | `GET /clips/{id}/video` (Range) · `/poster` · `/provenance` (params, frozen workflow, metrics, input assets) | |
| | `POST /clips/{id}/rerun` `{seed:"new"\|<n>, overrides?}` → new Job (ParentClipId) · `POST /clips/{id}/extract-frame` `{atMs}` | |
| Organisation | CRUD: `/projects`, `/collections`, `/tags` | |
| Test-only | `POST /__test/reset` — **exists only when `ASPNETCORE_ENVIRONMENT=Testing`** | E2E data cleanup |

Cross-cutting: keyset pagination everywhere; `ETag` for media; optional `X-Api-Key`; request size limit raised only on `POST /assets`.

## 4. SignalR hub `/hubs/studio`

Server → client (all payloads small, versioned DTOs; every event carries `seq` so UI can detect gaps and refetch):

| Event | Payload |
|---|---|
| `ServerStatus` | `{state, latencyMs, vramTotal, vramFree, comfyVersion, mode, ts}` |
| `QueueState` | `{paused, reason?, pending, active, failedRecent}` |
| `JobChanged` | `{jobId, batchId?, state, attempt, failureKind?, error?, queueOrder}` |
| `JobProgress` | `{jobId, runId, node, step, maxStep, overallPct, etaSec?}` (throttled ≤ 4 Hz) |
| `QueueReordered` | `{orderedPendingIds}` |
| `ClipReady` | `{clipId, jobId, posterUrl}` |
| `Alert` | `{level, code, message}` (auto-pause, OOM, disconnect, template mismatch) |
Client → server: `RequestSnapshot()` → returns `{server, queue, active}`; UI also does REST refetch on (re)connect and on `seq` gap. Auth: `access_token` query when `Auth:ApiKey` set.

## 5. Workflow Template Descriptor — Parameter-Binding JSON Schema (v1)

A **template = frozen API-format workflow JSON + descriptor JSON**. The descriptor is the *only* place node ids appear; code never contains them. Logical names are free `snake_case`; standard names the UI recognises: `prompt`, `negative_prompt`, `start_image`, `end_image`, `seed`, `duration`, `aspect_ratio`, `megapixels`, `steps` (+ `reference_video`, `reference_audio` for r2v).

Target addressing:
- **`ref`**: `"{nodeId}.{inputKey}"` — split at the **first** `.`; `nodeId` may contain `:` (subgraph ids).
- **`jsonPath`** (advanced, RFC 9535) rooted at the workflow object, e.g. `$['<NODE_ID>'].inputs['<INPUT_KEY>']`; must resolve to **exactly one** node.
- Only **literal** inputs may be targeted; an input currently holding a link (`["12", 0]`) is rejected at import.

```json
{
  "$schema": "https://json-schema.org/draft/2020-12/schema",
  "$id": "https://comfyorchestrator.local/schemas/template-descriptor.v1.json",
  "title": "WorkflowTemplateDescriptor",
  "type": "object",
  "required": ["schemaVersion", "key", "kind", "bindings", "outputs"],
  "additionalProperties": false,
  "properties": {
    "schemaVersion": { "const": 1 },
    "key": { "type": "string", "pattern": "^[a-z0-9][a-z0-9-]{1,62}$" },
    "kind": { "enum": ["t2v", "i2v", "r2v", "other"] },
    "displayName": { "type": "string", "maxLength": 100 },
    "mediaRefFormat": { "enum": ["name", "subfolder/name"], "default": "name" },
    "constants": { "type": "array", "items": { "$ref": "#/$defs/constant" } },
    "bindings": { "type": "array", "minItems": 1, "items": { "$ref": "#/$defs/binding" } },
    "computed": { "type": "array", "items": { "$ref": "#/$defs/computed" } },
    "outputs": { "type": "array", "minItems": 1, "items": { "$ref": "#/$defs/output" } },
    "progress": {
      "type": "object", "additionalProperties": false,
      "properties": { "primaryNodes": { "type": "array", "items": { "type": "string" } } }
    },
    "defaultsSource": { "enum": ["workflow", "descriptor"], "default": "workflow",
      "description": "Unspecified optional params leave the exported workflow value untouched." }
  },
  "$defs": {
    "address": {
      "type": "object",
      "oneOf": [ { "required": ["ref"] }, { "required": ["jsonPath"] } ],
      "properties": {
        "ref": { "type": "string", "pattern": "^[^.\\s]+\\.\\S+$" },
        "jsonPath": { "type": "string", "pattern": "^\\$" }
      }
    },
    "constant": {
      "allOf": [ { "$ref": "#/$defs/address" } ],
      "required": ["value"],
      "properties": { "value": {} }
    },
    "target": {
      "allOf": [ { "$ref": "#/$defs/address" } ],
      "properties": {
        "from": { "type": "string", "description": "Output name of a computed op (e.g. width|height|frames). Omit for plain bindings." },
        "transforms": { "type": "array", "items": { "$ref": "#/$defs/transform" } }
      }
    },
    "transform": {
      "type": "object", "required": ["op"],
      "properties": {
        "op": { "enum": ["scale", "offset", "round", "floor", "ceil", "clamp", "snap", "map", "format", "toString", "toInt", "toFloat", "toBool"] },
        "args": { "type": "object" }
      },
      "$comment": "scale{by} offset{by} clamp{min,max} snap{multipleOf,mode,plus} map{table,default?} format{template:'{value}'}"
    },
    "binding": {
      "type": "object",
      "required": ["name", "type", "targets"],
      "additionalProperties": false,
      "properties": {
        "name": { "type": "string", "pattern": "^[a-z][a-z0-9_]{0,40}$" },
        "label": { "type": "string" },
        "type": { "enum": ["string", "text", "int", "float", "bool", "enum", "seed", "media"] },
        "required": { "type": "boolean", "default": false },
        "default": {},
        "constraints": {
          "type": "object", "additionalProperties": false,
          "properties": {
            "min": { "type": "number" }, "max": { "type": "number" }, "step": { "type": "number" },
            "maxLength": { "type": "integer" }, "values": { "type": "array" }, "pattern": { "type": "string" }
          }
        },
        "media": {
          "type": "object", "additionalProperties": false,
          "properties": {
            "accepts": { "type": "array", "items": { "enum": ["Image", "Video", "Audio"] }, "minItems": 1 },
            "cardinality": { "type": "object", "properties": { "min": { "type": "integer", "minimum": 0 }, "max": { "type": "integer", "minimum": 1 } } }
          },
          "required": ["accepts"]
        },
        "targets": { "type": "array", "minItems": 1, "items": { "$ref": "#/$defs/target" },
          "description": "For media with max>1, a target may add 'index' to pick the Nth asset." },
        "ui": { "type": "object", "properties": { "group": {"type":"string"}, "order": {"type":"integer"}, "multiline": {"type":"boolean"}, "unit": {"type":"string"} } }
      }
    },
    "computed": {
      "type": "object", "required": ["name", "op", "inputs", "targets"],
      "properties": {
        "name": { "type": "string" },
        "op": { "enum": ["size", "frames", "format"] },
        "inputs": { "type": "object", "description": "Maps op arguments to logical binding names or constants, e.g. {aspect:'aspect_ratio', megapixels:'megapixels'}" },
        "args": { "type": "object", "description": "size{multipleOf} frames{fps,snapMultiple,plus} format{template}" },
        "targets": { "type": "array", "minItems": 1, "items": { "$ref": "#/$defs/target" } }
      },
      "$comment": "Ops are generic math, never model-specific. New ops are additive (descriptor schemaVersion stays 1)."
    },
    "output": {
      "type": "object", "required": ["name", "mediaType"],
      "properties": {
        "name": { "type": "string" },
        "mediaType": { "enum": ["Video", "Audio", "Image"] },
        "node": {
          "type": "object", "description": "Selector; at least one field. Never hardcoded in code.",
          "properties": { "id": { "type": "string" }, "classType": { "type": "string" }, "title": { "type": "string" } }
        },
        "historyKeys": { "type": "array", "items": { "type": "string" }, "default": ["videos", "images", "gifs", "audio"] },
        "extensions": { "type": "array", "items": { "type": "string" }, "default": [".mp4", ".webm", ".mov"] },
        "type": { "enum": ["output", "temp"], "default": "output" },
        "pick": { "enum": ["first", "last", "all"], "default": "last" },
        "primary": { "type": "boolean", "default": true }
      }
    }
  }
}
```

### Example descriptor (placeholders only — `<…>` ids are obviously not real)
```json
{
  "schemaVersion": 1, "key": "example-i2v", "kind": "i2v", "displayName": "Example I2V (placeholder ids)",
  "mediaRefFormat": "name",
  "constants": [ { "ref": "<SAVE_NODE_ID>.<INPUT_KEY_FILENAME_PREFIX>", "value": "orch" } ],
  "bindings": [
    { "name": "prompt", "type": "text", "required": true, "constraints": { "maxLength": 2000 },
      "targets": [ { "ref": "<TEXT_NODE_ID>.<INPUT_KEY_TEXT>" } ] },
    { "name": "seed", "type": "seed", "required": true,
      "targets": [ { "ref": "<SAMPLER_NODE_ID>.<INPUT_KEY_SEED>" } ] },
    { "name": "steps", "type": "int", "constraints": { "min": 1, "max": 100 },
      "targets": [ { "ref": "<SAMPLER_NODE_ID>.<INPUT_KEY_STEPS>" } ] },
    { "name": "start_image", "type": "media", "required": true,
      "media": { "accepts": ["Image"], "cardinality": { "min": 1, "max": 1 } },
      "targets": [ { "ref": "<LOADIMAGE_A_ID>.<INPUT_KEY_IMAGE>" } ] },
    { "name": "end_image", "type": "media",
      "media": { "accepts": ["Image"], "cardinality": { "min": 0, "max": 1 } },
      "targets": [ { "ref": "<LOADIMAGE_B_ID>.<INPUT_KEY_IMAGE>" } ] },
    { "name": "duration", "type": "float", "default": 5, "constraints": { "min": 1, "max": 15, "step": 0.5 }, "ui": { "unit": "s" },
      "targets": [] },
    { "name": "aspect_ratio", "type": "enum", "default": "9:16", "constraints": { "values": ["9:16", "16:9", "1:1", "4:5"] }, "targets": [] },
    { "name": "megapixels", "type": "float", "default": 0.5, "constraints": { "min": 0.1, "max": 2 }, "targets": [] }
  ],
  "computed": [
    { "name": "frame_count", "op": "frames", "inputs": { "duration": "duration" }, "args": { "fps": 24, "snapMultiple": 8, "plus": 1 },
      "targets": [ { "ref": "<LATENT_NODE_ID>.<INPUT_KEY_LENGTH>", "from": "frames" } ] },
    { "name": "dims", "op": "size", "inputs": { "aspect": "aspect_ratio", "megapixels": "megapixels" }, "args": { "multipleOf": 16 },
      "targets": [ { "ref": "<LATENT_NODE_ID>.<INPUT_KEY_WIDTH>", "from": "width" },
                   { "ref": "<LATENT_NODE_ID>.<INPUT_KEY_HEIGHT>", "from": "height" } ] }
  ],
  "outputs": [ { "name": "video", "mediaType": "Video", "node": { "id": "<SAVE_NODE_ID>" }, "historyKeys": ["videos", "images", "gifs"] } ]
}
```
(`targets: []` is allowed for a binding that only feeds `computed`. If the real graph takes seconds directly, the same `duration` binding gets a direct target instead — **no code change either way**.)

### Import validation (`POST /templates/validate`, run again on import)
V1 workflow is **API format** (flat map, each value has `class_type` + `inputs`; reject if `nodes`/`links` present) · V2 descriptor passes JSON Schema · V3 binding/computed/output names unique · V4 every address resolves to exactly one existing node+input, currently a **literal** · V5 literal's JSON type compatible with binding type (warn on mismatch) · V6 `media` targets/accepts/cardinality consistent · V7 kind sanity: `t2v⇒prompt`; `i2v⇒start_image`; `r2v⇒ ≥1 media ref`; seed binding absent ⇒ warning "not reproducible" · V8 output selector matches ≥ 1 node · V9 size cap (e.g. 5 MB). Plus `check-server`: all `class_type`s exist in live `/object_info`.

### Binder algorithm (`TemplateBinder.Bind`, pure & unit-tested with golden files)
`clone workflow` → apply `constants` → resolve params (defaults, constraints, seed policy: `random` is expanded to a concrete int ≤ 2^53−1 **at enqueue**) → for each binding, for each target, apply `transforms`, write literal (media ⇒ remote filename per `mediaRefFormat`) → evaluate `computed`, write `from` outputs → return `BoundWorkflow {json, writes[{ref, old, new}]}`. Unbound/unknown params are errors; **un-targeted nodes are never touched**. `writes[]` powers the dry-run diff and is stored in provenance.

### Batch matrix (`MatrixJson`)
```json
{ "templateId": "…", "projectId": "…", "mode": "cartesian",
  "base": { "aspect_ratio": "9:16", "duration": 8, "steps": 30 },
  "axes": {
    "prompt": ["…", "…"],
    "seed": { "random": 3 },
    "assets": { "start_image": ["<assetId>", "<assetId>"] } },
  "repeat": 1, "order": "interleave-seeds" }
```
`cartesian` (prompts × seeds × assets) or `zip`; `random: n` seeds materialised once and stored per Job ⇒ perfectly reproducible; preview returns total count + warnings (> cap, missing required asset, estimated duration if historical `ExecMs` known). `order: interleave-seeds` mixes prompts early so you can start curating before the whole batch finishes.
