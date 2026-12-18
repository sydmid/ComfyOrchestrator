# ComfyOrchestrator

Local-first `.NET 10` + `Angular 21` + `SQLite WAL` + `FFmpeg` studio workstation for orchestrating ComfyUI image/video inference queues across two first-class production domains:

1. **Film Studio (`/scene-boards`, `/sequences`)** — Aspect-aware (`9:16`, `16:9`, `2.39:1`, `1.85:1`, `1:1`) visual pre-visualization, Multi-Lookbook continuity anchors, Shot-First Beat Sheets (`+10` auto-numbering), external media take import, sticky `Shift+Click` bulk dailies triage, Frame.io-style 2-up lockstep **A/B Take Comparison**, Resolve-style instant client-side Rough-Cut **Program Monitor** + CDK **Magnetic Timeline** + **Clip Inspector**, FFmpeg silent (`-an`) animatics with optional burn-in slate, and `.otio` / CMX 3600 `.edl` / Shot-List JSON NLE handoff.
2. **Reel Factory (`/material-kits`, `/reels`)** — Bilingual EN/FA interior-design material catalog, UTF-8 CSV bulk importer, 12 shot archetypes, 5 rotating recipes, smart showroom-photo I2V auto-binding, selective AI upscaling, silent `1080×1920` 30fps H.264 MP4 assembly, and timecoded ElevenLabs Farsi voiceover cue sheets.
3. **Shared Studio Engine (`/compose`, `/queue`, `/gallery`, `/library`, `/templates`, `/taxonomies`)** — Depth-1 idempotent `GpuWorker` with step-based `ETA` SignalR telemetry and 1-click **Queue Health Banner** auto-pause recovery, `/object_info` **Server Discovery Wizard**, deep `COMFY_DYNAMICCOMBO_V3` & model-filename validation, non-mutating **4-step Template Smoke Tests**, Cartesian/Zip Batch Matrix composer, and DB-backed Dynamic Taxonomies.

---

## Quickstart (Zero-GPU Local Mode via `MockComfy`)

Prerequisites: Windows 10/11 (PowerShell 5.1+), `.NET 10 SDK` (`10.0.103+`), `Node.js 22+` / `npm 10.9+`, `ffmpeg` & `ffprobe` on `PATH` (or `tools/ffmpeg/`), and Google Chrome.

```powershell
# Launch MockComfy (:8189), .NET 10 API (:5080), and Angular 21 UI (:4200)
.\start-dev-session.ps1 -WithMock

# Stop background dev tabs/processes cleanly
.\stop-dev-session.ps1
```

To connect to a live ComfyUI GPU host instead of `MockComfy`:

```powershell
.\start-dev-session.ps1
# (Uses ComfyUi:BaseUrl from appsettings.Development.json or $env:ComfyUi__BaseUrl)
```

---

## Verification Gate (Current Baseline)

| Suite | Command | Verified Count |
|---|---|---|
| **.NET Unit + Integration** | `dotnet test ComfyOrchestrator.slnx --nologo` | **`34/34`** Unit + **`35/35`** Integration (`69/69`) |
| **Angular Lint, Build & Vitest** | `npm --prefix web run lint && npm --prefix web run build && npm --prefix web run test -- --watch=false` | **`20/20`** Vitest (`7` spec files) |
| **Playwright E2E (Chromium)** | `npm --prefix web run e2e && npm --prefix web run e2e:clean` | **`29/29`** E2E (`18` active spec files) |
| **Workspace Hygiene** | `powershell -ExecutionPolicy Bypass -File scripts/check-clean.ps1` | **PASSED** |

---

## Documentation Index

- [**User Manual & Filmmaker/Creator Guide (`docs/USER_MANUAL.md`)**](docs/USER_MANUAL.md) — Step-by-step workflows, UI reference, and NLE keyboard shortcuts.
- [**Developer Onboarding & Architecture Brief (`docs/ONBOARDING_AND_EXTENSION_BRIEF.md`)**](docs/ONBOARDING_AND_EXTENSION_BRIEF.md) — Layer A / B1 / B2 architecture map, invariants, and extension guide.
- [**Ubuntu CI/CD & Atomic Systemd Deployment (`docs/CICD_UBUNTU_DEPLOY.md`)**](docs/CICD_UBUNTU_DEPLOY.md) — Dual-origin Git push, Gitea Actions, and `/data/comfy-orchestrator` deployment.
- [**Project Milestone Checkpoint (`docs/plan/CHECKPOINT.md`)**](docs/plan/CHECKPOINT.md) & [**Film Studio Elevation Checkpoint (`docs/plans/CHECKPOINT.md`)**](docs/plans/CHECKPOINT.md).
- [**Agent Architecture Skill (`.agents/skills/comfy-orchestrator/SKILL.md`)**](.agents/skills/comfy-orchestrator/SKILL.md) — High-density reference routing for coding agents.
