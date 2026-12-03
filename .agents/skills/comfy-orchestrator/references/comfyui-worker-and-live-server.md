# ComfyUI Worker, Template Binder & Live Server

## `IComfyUiClient` & `MockComfy` Emulator
- **Real Client:** `HttpComfyUiClient` (`src/ComfyOrchestrator.Comfy/HttpComfyUiClient.cs`) uses `ComfyIdempotent` (resilient GETs) and `ComfyNonIdempotent` (**no auto-retry on `POST /prompt`**).
- **Mock Emulator:** `src/ComfyOrchestrator.MockComfy/Program.cs` (port `8189` standalone, or in-proc via `MockComfyServerHandle` in integration tests).
  - Supports `/system_stats`, `/object_info`, `/upload/image`, `/prompt`, `/history`, `/queue`, `/interrupt`, `/free`, `/view` (Range), `/ws?clientId=`.
  - Deterministic fault markers in prompt text: `[[mock:oom]]`, `[[mock:node_error]]`, `[[mock:slow]]`, `[[mock:ws_drop@5]]`, `[[mock:http500]]`, `[[mock:hang]]`.
  - Admin routes: `POST /__mock/faults`, `GET /__mock/state`, `POST /__mock/reset`, `POST /__mock/offline?seconds=N`.

## `GpuWorker` & `IngestPipeline` (`Features/Queue/`)
1. **Claim:** Single active job (`PreparingAssets | Submitted | Running`); depth `1` on ComfyUI.
2. **Prepare & Bind:** Uploads missing assets via `IAssetTransferStrategy` (`HttpUploadStrategy`), binds frozen workflow via `TemplateBinder.Bind(...)`, stores `JobRun.ResolvedWorkflowJson`.
3. **Submit & Track:** `POST /prompt` with `client_id` and `extra_data.orchestrator = { jobId, jobRunId }`. Listens on `/ws?clientId=` + falls back to `/history/{prompt_id}` polling if WS drops.
4. **Failure & Reconcile:**
   - Network error on `POST /prompt` -> reconciles via `/history` and `/queue` before re-submitting.
   - `400 node_errors` -> `Failed (Validation)`, no retry.
   - OOM -> calls `POST /free`, retries up to `MaxOomRetries`.
   - `AutoPauseAfterConsecutiveFailures` -> pauses queue and emits `Alert`.
5. **Ingest (`IngestPipeline.cs`):** Downloads output via `GET /view` to `tmp/*.part`, probes with `ffprobe`, generates `poster.jpg` with `ffmpeg`, writes `clips/{yyyy}/{MM}/{clipId}/`, commits `OutputClip` (propagating `MaterialKitId`, `ShotArchetype`, `VisualCueSummary` from `Job`), emits `ClipReady` + `JobChanged`.

## Declarative Template Binding (`Features/Templates/`)
- Workflows must be **API format** (flat node-ID dictionary; UI format with `nodes`/`links` is rejected).
- `WorkflowTemplateDescriptor` (`schemaVersion: 1`) targets literal inputs via `ref` (`"{nodeId}.{inputKey}"`) or `jsonPath`. Linked inputs (`["12", 0]`) are rejected.
- Supports `constants`, `bindings` (`string|text|int|float|bool|enum|seed|media`), `computed` (`size|frames|format`), `transforms` (`scale|offset|round|floor|ceil|clamp|snap|map|format|...`), and `outputs[]` (`historyKeys`, `extensions`, `pick`).
- `POST /api/templates/{id}/dry-run` previews resolved JSON; `POST /api/templates/{id}/check-server` checks node `class_type`s against `/object_info`.

## Live Remote Server (`192.168.1.156:8188`) Verified Facts
- **Host:** Linux/WSL2 (`--listen 0.0.0.0`), `ComfyUI 0.39.0`, `PyTorch 2.14.1+cu130`, `NVIDIA GeForce RTX 3080 Ti` (`12,884,377,600` bytes VRAM).
- **Installed MiniMax H3 Stack:**
  - UNET: `minimax_h3_fl2va_pruned_int8_convrot.safetensors`
  - LoRA: `minimax_h3_fl2v_turbo_8step_v1.0_comfyui_bf16.safetensors` (8-step Turbo)
  - CLIP (`type: "minimax"`): `qwen3vl_32b_minimax_h3_nvfp4_awq.safetensors`
  - Video VAE: `minimax_h3_video_vae_int8_convrot.safetensors`
  - Key Nodes: `EmptyMiniMaxH3LatentAV` (`length` on `17k+5` grid at 24fps: `22`=0.9s, `73`=3.04s), `MiniMaxLowVRAMAttention` (`head_chunks: 4`), `MiniMaxH3SigmaShift`, `LTXVSeparateAVLatent` -> `VAEDecode` -> `VHS_VideoCombine` (`video/h264-mp4`).
- **Battle-Tested Limits:** At `384×672`, `73` frames, `8` steps: cold start `179.4s`, warm average `~143.4s/clip`, peak VRAM `11.39 / 12.0 GB`.
- **Guardrail:** Never modify ComfyUI, models, custom nodes, or WSL2 config on `192.168.1.156`.
