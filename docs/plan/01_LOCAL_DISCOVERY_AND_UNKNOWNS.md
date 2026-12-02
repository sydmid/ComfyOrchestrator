# 01 — Local Discovery & Remote Unknowns Register

> Scope: **local dev machine only**, read-only commands. Remote ComfyUI server was **not contacted** (offline by design).
> Discovery run: 2026-12-02 ~11:00 (+03:30).

## 1. Verified local toolchain (ground truth)

| Area | Finding | Verdict for plan |
|---|---|---|
| OS | Windows 10 (NT 10.0.19045), 31.9 GB RAM | OK. Windows PowerShell **5.1 only** (`pwsh` absent) → any helper script must be 5.1-compatible |
| .NET SDKs | `6.0.201`, `8.0.417`, **`10.0.103`** (latest `dotnet --version` = 10.0.103) | **Target `net10.0` (LTS)**. Pin with `global.json` (`10.0.103`, `rollForward: latestFeature`) because 3 SDKs coexist |
| .NET runtimes | NETCore.App + AspNetCore.App: 5.0.6, 6.0.3, 6.0.36, 8.0.23, **10.0.3**; WindowsDesktop 6/8/10 | `10.0.3` ASP.NET runtime present → can run published app locally |
| .NET global tools | `dotnet-ef 8.0.4` (**outdated**), `dotnet-reportgenerator-globaltool 5.5.10` | Use a **local tool manifest** (`.config/dotnet-tools.json`) with `dotnet-ef` 10.x; do not touch global |
| Node.js / npm | **Node v22.17.1**, **npm 10.9.2** | Satisfies current Angular (needs ≥ 22.12 on the 22 line). Re-verify against `npm view @angular/cli engines` at M3 |
| pnpm / yarn | not installed | Use **npm** (no extra install) |
| Angular CLI | not installed globally | Use project-local `@angular/cli` via `npx`/devDependency — **no global install needed** |
| Playwright | not installed; no `ms-playwright` browser cache | Install `@playwright/test` as devDependency at M3 |
| Browsers | **Chrome** (`C:\Program Files\Google\Chrome\...`) and **Edge** installed | Playwright `channel: 'chrome'`/`'msedge'` → no browser download **and** H.264 MP4 playback works (Playwright's bundled Chromium has no H.264) |
| ffmpeg / ffprobe | **NOT FOUND** | ❗ Missing prerequisite (needed from M2). Options: `winget install --id Gyan.FFmpeg -e` (winget present) or portable zip into `tools/ffmpeg/` with `Ffmpeg:Path`. **Awaiting your approval** (Phase-1 read-only gate) |
| Git | 2.52.0.windows.1 | OK. **Workspace is not a git repo** → decision D5 |
| Docker / Podman | **NOT on PATH** (local WSL lists `docker-desktop` distro, stopped) | Not required. Plan is Docker-free |
| Local WSL | `WSLService` running; distros `Ubuntu`, `docker-desktop` both Stopped | Irrelevant to the plan; **not touched** (and unrelated to the remote ComfyUI) |
| SQLite CLI | `sqlite3` not found | Not needed (EF Core SQLite bundles native lib). Optional DB Browser for inspection |
| PostgreSQL | `psql` absent, no `postgres*` service/process | Not available locally → reinforces SQLite |
| SQL Server | only `sqlcmd` client (v15.0.1300) found; **no `MSSQL*` service/process** | No local engine → reinforces SQLite |
| Python | 3.13.x (WindowsApps) | Not needed by plan |
| VS Code | `code` on PATH | OK |
| Disk | **C: only — 27.8 GB free** / 210 GB used | Dev media root must be modest; make `Storage:Root` configurable; prod root decided on server (D3) |
| Local ports | 1433, 5432, 5000, 5001, 4200, 5173, 8188 all free | Plan ports: API `5080`, Angular dev `4200`, **Mock ComfyUI `8189`** (deliberately ≠ 8188) |

**Prerequisite gap summary:** only **ffmpeg/ffprobe** is missing for the plan. Everything else needed (SDK 10, Node 22, npm, Git, Chrome/Edge) is installed.

## 2. Workspace state

- Path: `c:\Users\onajmi\Desktop\Projects\ComfyOrchestrator`
- **Empty directory** (0 items before this plan), **not a git repository**, no existing conventions to respect.
- Greenfield layout (details in `02`): `src/`, `tests/`, `web/`, `workflows/`, `scripts/`, `docs/plan/`, root `ComfyOrchestrator.slnx`, `global.json`, `Directory.Build.props`, `Directory.Packages.props`, `.editorconfig`, `.gitignore`.
- Planning artifacts written in this turn are the **only** files created. No solution, no packages, no config changes.

## 3. Remote Server Unknowns Register (all DEFERRED — never guessed)

Each unknown maps to a **configuration key or data record**, so resolving it needs **zero code changes**. "Collect" refers to sections of `05_REMOTE_SERVER_CHECKLIST.md`.

| ID | Unknown | Why it matters | Lands in | Collect | Placeholder until known |
|---|---|---|---|---|---|
| R01 | Server LAN IP / hostname | `ComfyUi:BaseUrl` | config | §A1 | `http://<TBD>:8188` (never defaulted) |
| R02 | WSL2 networking mode (NAT vs mirrored), `.wslconfig` | decides how Windows/LAN reaches ComfyUI | docs/ops | §A3, §B1 | — |
| R03 | Windows `portproxy` rules + firewall rules for ComfyUI port | LAN reachability + exposure risk | ops | §A3 | — |
| R04 | ComfyUI `--listen` address / `--port` / other flags (`--lowvram`, `--output-directory`, `--enable-cors-header`, …) | URL, CORS, VRAM behaviour, output paths | config + docs | §B3 | `127.0.0.1:8188` assumed *only inside Mock* |
| R05 | GPU model, VRAM, driver, CUDA | OOM policy, timeouts, free-policy defaults | `Queue:*`, `ComfyUi:Free:*` | §A2 | generic defaults |
| R06 | ComfyUI + frontend version/commit; Python/torch versions | API behaviours (client `prompt_id`, `/interrupt` body) | docs, capability flags | §B2, §C | capability flags default **conservative** |
| R07 | MiniMax H3 custom-node pack name/commit, **node `class_type`s and input keys** | template bindings | `WorkflowTemplate` records | §B4, §D | **none** — Mock uses clearly fake `Mock*` node names |
| R08 | Exact **API-format JSON exports** (`t2v`, `i2v`; `r2v` later) | the templates | `workflows/` → `/api/templates/import` | §D | `tests/fixtures/workflows/mock_*.api.json` |
| R09 | Output node type + `/history` output key (`images` vs `gifs` vs `videos`) and file extension | ingest selector | template `outputs[]` | §C4, §D | selector tries `videos`,`images`,`gifs` |
| R10 | Real per-job runtime and peak VRAM at your target settings | step timeouts, heartbeat tuning, soak sizing | `Queue:JobTimeoutMinutes` | §C, live smoke | 30 min |
| R11 | Does `POST /prompt` accept client-supplied `prompt_id`? | idempotent submit / crash recovery | capability flag `SupportsClientPromptId` | §B2 | `false` → fallback via `extra_data` tag + `/queue` match |
| R12 | `/interrupt` semantics (global vs `prompt_id`-scoped) | safe cancel of running job | capability flag `InterruptIsScoped` | §B2 | `false` → interrupt only when our prompt is the running one |
| R13 | ComfyUI `input/` dir path; SMB / `\\wsl$` share feasibility | Phase-2 big video upload | `ComfyUi:AssetTransfer`, `ComfyUi:InputSharePath` | §B5 | `Http` |
| R14 | Final deployment host (dev PC / other LAN box / ComfyUI server) and hosting (Windows Service) | topology A vs B | config profile | decision D4 | Remote-LAN |
| R15 | Auth in front of ComfyUI (none expected) and LAN exposure policy | security | `ComfyUi:Headers`, firewall | §A3 | none |
| R16 | Allowed duration / frame-count / resolution limits of MiniMax H3 graph | binding `constraints` | template bindings | §D | none |
| R17 | Is the stereo audio muxed into the output MP4 or a separate output? | ingest + `HasAudio` expectations | template `outputs[]` | §C4 | assume muxed; ffprobe verifies |
| R18 | Server power plan, WSL2 idle shutdown, auto-start of ComfyUI after reboot/update | true 24/7 uptime | ops | §A5, §B6 | — |
| R19 | Prod storage root + capacity on the final host | `Storage:Root` | config | decision D3 | `./.data` (dev) |

## 4. Open decisions (also tracked in `CHECKPOINT.md`)

| ID | Decision | Recommended default |
|---|---|---|
| D1 | Frontend | **Angular** (standalone + Signals) |
| D2 | Database | **SQLite (WAL)** |
| D3 | Media storage root (dev + prod) | dev `./.data` (gitignored); prod: you choose a drive with ≥ 200 GB |
| D4 | Initial deployment mode | **Remote-LAN** on this dev PC; Co-Located later |
| D5 | `git init` in workspace at M1 | **Yes** |
| D6 | Install ffmpeg | **winget** `Gyan.FFmpeg` (or portable under `tools/`) |
| D7 | LAN API protection (home lab) | optional `Auth:ApiKey` header, off in dev |
