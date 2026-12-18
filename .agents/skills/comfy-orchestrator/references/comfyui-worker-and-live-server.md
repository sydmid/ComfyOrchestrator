# ComfyUI Worker, Deep Validator, Smoke Tests & Live Server

## `IComfyUiClient` & `MockComfy` Emulator
- **Real Client:** `HttpComfyUiClient` (`src/ComfyOrchestrator.Comfy/HttpComfyUiClient.cs`) uses `ComfyIdempotent` (resilient GETs) and `ComfyNonIdempotent` (**no auto-retry on `POST /prompt`**).
- **Mock Emulator:** `src/ComfyOrchestrator.MockComfy/Program.cs` (port `8189` standalone, `:8191` in Playwright E2E, or in-proc via `MockComfyServerHandle` in integration tests).
  - Supports `/system_stats`, `/object_info` (returns an explicit `Dictionary<string, object>` preserving exact PascalCase node class names like `MockSampler`, `MockUNETLoader`, and `MockDecodeAndSaveVideo` with `COMFY_DYNAMICCOMBO_V3` option schemas), `/upload/image`, `/prompt`, `/history`, `/queue`, `/interrupt`, `/free`, `/view` (Range), `/ws?clientId=`.
  - Deterministic fault markers in prompt text: `[[mock:oom]]`, `[[mock:node_error]]`, `[[mock:slow]]`, `[[mock:ws_drop@5]]`, `[[mock:http500]]`, `[[mock:hang]]`.
  - Admin routes: `POST /__mock/faults`, `GET /__mock/state`, `POST /__mock/reset`, `POST /__mock/offline?seconds=N`.

## `GpuWorker`, Auto-Pause Diagnostics & `IngestPipeline` (`Infrastructure/Queue/`)
1. **Claim:** `GpuWorker` (`src/ComfyOrchestrator.Infrastructure/Queue/GpuWorker.cs`) claims a single active job (`PreparingAssets | Submitted | Running`), keeping ComfyUI internal queue depth at `1`.
2. **Prepare & Bind:** Uploads missing `JobAsset`s via `IAssetTransferStrategy` (`HttpUploadStrategy`), binds frozen workflow via `TemplateBinder.Bind(...)`, saves `JobRun.ResolvedWorkflowJson`.
3. **Submit, Progress & Step-Based ETA:**
   - Submits `POST /prompt` with `client_id` and `extra_data.orchestrator = { jobId, jobRunId }`.
   - Listens on `/ws?clientId=` + falls back to `/history/{prompt_id}` polling if WS drops.
   - Computes real step-based `etaSec` from elapsed execution time (`elapsedSec / step * (maxStep - step)`) and broadcasts `JobProgress` over SignalR including `etaSec`, `sceneBoardId`, and `shotCode`.
4. **Failure, Auto-Pause Metadata & Resume Counter Reset:**
   - Network error on `POST /prompt` -> reconciles via `/history` and `/queue` before re-submitting.
   - `400 node_errors` -> `Failed (Validation)`, no retry.
   - OOM -> calls `POST /free`, retries up to `MaxOomRetries`.
   - `AutoPauseAfterConsecutiveFailures` -> sets `queue.paused = "true"`, `queue.pausedReason`, and persists structured JSON `queue.pausedMetaJson` (`QueuePauseDetailsDto`: `failedJobId`, `templateId`, `templateKey`, `sceneBoardId`, `shotCode`, `failureKind`, `lastError`, `consecutiveFailures`, `pausedAtUtc`), broadcasting `QueueState` + `Alert`.
   - **Resume Hygiene:** Both `QueueService.SetPausedAsync(false)` (`POST /api/queue/resume`) and `QueueService.RetryAndResumeAsync` (`POST /api/queue/retry-and-resume`) clear `queue.pausedMetaJson` and invoke `IQueueWakeupSignal.RequestFailureCounterReset()` (`QueueWakeupSignal.ConsumeFailureCounterReset()` in `GpuWorker`), resetting `_consecutiveFailures = 0` so a single later failure never re-triggers an immediate auto-pause.
5. **Ingest (`IngestPipeline.cs`):**
   - Downloads output via `GET /view` to `tmp/*.part`, probes with `ffprobe`, generates `poster.jpg` with `ffmpeg`, writes `clips/{yyyy}/{MM}/{clipId}/`, and commits `OutputClip` (propagating `MaterialKitId`, `ShotArchetype`, `VisualCueSummary`, `SceneBoardId`, `LookbookSubjectId`, `LookbookSubjectIdsJson`, `ShotCode`, `PresetKeysJson`, `CameraMetaJson`).
   - **Smoke-Test Archival Rule:** Jobs whose `Label` starts with `"Smoke Test · "` are ingested with `ClipStatus.Archived` and tagged `"smoke-test"` so validation renders appear inline on `TemplateCardComponent` without polluting the Gallery `Inbox`.
   - Emits `ClipReady` (including `sceneBoardId`, `shotCode`, `mediaType`) + `JobChanged`.

## Declarative Template Binding, `/object_info` Discovery & Smoke Tests (`Application/Features/Templates/`)
- Workflows must be **API format** (flat node-ID dictionary; UI format with `nodes`/`links` is rejected).
- `WorkflowTemplateDescriptor` (`schemaVersion: 1`) targets literal inputs via `ref` (`"{nodeId}.{inputKey}"`) or `jsonPath`. Linked inputs (`["12", 0]`) are rejected.
- Supports `constants`, `bindings` (`string|text|int|float|bool|enum|seed|media`), `computed` (`size|frames|format`), `transforms` (`scale|offset|round|floor|ceil|clamp|snap|map|format|...`), and `outputs[]` (`historyKeys`, `extensions`, `pick`).
- **Server Catalog Introspection (`GET /api/templates/server-catalog`):**
  - Parses `/object_info` (case-insensitive node class lookup) to return installed `unets`, `clips`, `clipTypes`, `vaes`, `checkpoints`, `loras`, `samplers`, `schedulers`, `detectedPipelines` (`MiniMax H3`, `Wan 2.1 / 2.2`, `LTX-Video`, `Flux`, `SDXL / Checkpoint`, `MockComfy`), and `isMockServer`.
- **Deep Server Compatibility Check (`POST /api/templates/{id}/check-server`):**
  - Flags `isMockTemplate` (`Mock*` node classes or `mock-*` key) and `serverMode`.
  - Validates node `class_type` presence (`missingClasses`), required literal/linked inputs (`missingInputs`), **`COMFY_DYNAMICCOMBO_V3`** input shape (rejects plain string where ComfyUI V3 expects `{ ... }` dictionary or invalid sub-option key), and **`COMBO` model filenames** (`missingModels` for `unet_name`, `ckpt_name`, `vae_name`, `clip_name*`, `lora_name` against installed files on the server).
- **1-Click Non-Mutating Smoke Test (`POST /api/templates/{id}/smoke-test`):**
  - Clamps `steps` (to `4`), `frames`/`length` (to minimum valid step/grid), and resolution on an ephemerally bound `Job` (`Label: "Smoke Test · <DisplayName>"`) **without** mutating the saved `WorkflowTemplate`.
  - Schedules at `minPendingQueueOrder - 1024` (front of `Pending` queue) without preempting an in-flight `GpuWorker` job.

## Live Remote Server (`192.168.1.156:8188`) Verified Facts
- **Host:** Linux/WSL2 (`--listen 0.0.0.0`), `ComfyUI 0.39.0`, `PyTorch 2.14.1+cu130`, `NVIDIA GeForce RTX 3080 Ti` (`12,884,377,600` bytes VRAM).
- **Installed MiniMax H3 Stack:**
  - UNET: `minimax_h3_fl2va_pruned_int8_convrot.safetensors`
  - LoRA: `minimax_h3_fl2v_turbo_8step_v1.0_comfyui_bf16.safetensors` (8-step Turbo)
  - CLIP (`type: "minimax"`): `qwen3vl_32b_minimax_h3_nvfp4_awq.safetensors`
  - Video VAE: `minimax_h3_video_vae_int8_convrot.safetensors`
  - Key Nodes: `EmptyMiniMaxH3LatentAV` (`length` on `17k+5` grid at 24fps: `22`=0.9s, `73`=3.04s), `MiniMaxLowVRAMAttention` (`head_chunks: 4`), `MiniMaxH3SigmaShift`, `LTXVSeparateAVLatent` -> `VAEDecode` -> `VHS_VideoCombine` (`video/h264-mp4`) or `LTXVImgToVideoInplace` (`COMFY_DYNAMICCOMBO_V3` decode combos on newer nodes).
- **Battle-Tested Limits:** At `384×672`, `73` frames, `8` steps: cold start `179.4s`, warm average `~143.4s/clip`, peak VRAM `11.39 / 12.0 GB`.
- **Guardrail:** Never modify ComfyUI, models, custom nodes, or WSL2 config on `192.168.1.156`.
