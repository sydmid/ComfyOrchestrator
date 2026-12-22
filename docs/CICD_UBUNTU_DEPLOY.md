# Dual-Origin Git Push, Gitea CI/CD & Atomic Ubuntu Deployment

This document describes the automated build, Gitea Generic Package publishing, and atomic `systemd` deployment pipeline targeting Ubuntu (`192.168.1.21`), co-existing with Rasta's Gitea + `act_runner` + Caddy stack.

---

## 1. Dual-Origin Git Push (GitHub + Local Gitea)

Configure `origin` so `git push` updates GitHub first and your local Gitea mirror second:

```powershell
.\cicd\setup-dual-remote.ps1
```

Defaults:
- **Fetch & Push #1 (GitHub):** `https://github.com/sydmid/ComfyOrchestrator.git`
- **Push #2 (Local Gitea):** `http://192.168.1.21:3000/admin/ComfyOrchestrator.git`

Push current branch (or release tag) to both remotes at once:

```powershell
git push origin HEAD:main --follow-tags
# Or push the active feature branch:
git push origin HEAD --follow-tags
```

Verify with `git remote -v`.

---

## 2. Gitea Repository Secrets (`.gitea/workflows/build-and-deploy.yml`)

Configure these secrets in your Gitea repository (`Settings -> Actions -> Secrets`):

| Secret | Required | Description |
|---|---|---|
| `PACKAGE_TOKEN` | Yes (recommended) | Gitea PAT with `package:write` (and `repo:read` if private) for uploading `comfy-orchestrator-ubuntu` packages |
| `UBUNTU_SSH_KEY` | Yes | Private SSH key authorized for `UBUNTU_USER@UBUNTU_HOST` |
| `UBUNTU_HOST` | Yes | Ubuntu target host (`192.168.1.21`) |
| `UBUNTU_USER` | Yes | SSH deploy user on Ubuntu (must match `APP_USER` used during bootstrap) |
| `UBUNTU_SSH_PORT` | No | SSH port (defaults to `22`) |
| `UBUNTU_DEPLOY_SCRIPT` | No | Override deploy script path (defaults to `/data/comfy-orchestrator/deploy-comfy.sh`) |

### Workflow Triggers & Manual Dispatch Inputs
- **Auto-triggers:** pushes to `main`, `release/*`, or `v*` tags.
- **Manual (`workflow_dispatch`):**
  - `self_contained` (`false` default): bundle .NET 10 runtime into the release (`linux-x64`).
  - `skip_tests` (`false` default): skip Angular lint + `dotnet test ComfyOrchestrator.slnx` (emergency only).
  - `deploy_to_server` (`true` default): run SSH atomic deploy after publishing package.

---

## 3. One-Time Ubuntu Server Bootstrap (`192.168.1.21`)

Copy `cicd/ubuntu/` to the server (or clone the repo on the server) and run `bootstrap-ubuntu.sh` as `root`:

```bash
sudo APP_USER=<deploy-user> bash cicd/ubuntu/bootstrap-ubuntu.sh
```

This creates `/data/comfy-orchestrator` (off the `/` partition):

```text
/data/comfy-orchestrator/
├── current -> releases/<version>      # Atomic relative symlink
├── deploy-comfy.sh                    # Pulls, verifies SHA256, swaps symlink, restarts systemd
├── deploy.env                         # Gitea URL, owner, PAT (package:read) [chmod 600]
├── releases/
│   └── <version>/
│       ├── VERSION
│       ├── release-meta.json
│       ├── run-app.sh
│       └── app/                       # Published API + Angular wwwroot
└── shared/
    ├── app.env                        # systemd EnvironmentFile [chmod 600]
    └── data/                          # Persistent Storage__MediaRoot (db/studio.db, logs/, media)
```

### Post-Bootstrap Configuration
1. Edit `/data/comfy-orchestrator/deploy.env` and set `GITEA_OWNER` and `GITEA_TOKEN` (PAT with `package:read`).
2. Review `/data/comfy-orchestrator/shared/app.env`:
   - `ASPNETCORE_URLS=http://0.0.0.0:5080`
   - `Storage__MediaRoot=/data/comfy-orchestrator/shared/data`
   - `ComfyUi__BaseUrl=http://192.168.1.156:8188`
   - `Media__FfmpegPath=ffmpeg` and `Media__FfprobePath=ffprobe`
   - `Security__ApiKey=` (empty until the Angular UI sends `X-Api-Key`)
3. Install runtime prerequisites if missing:
   - `.NET 10 ASP.NET Core Runtime` (for default `framework-dependent` deploys)
   - `sudo apt-get update && sudo apt-get install -y ffmpeg`
4. Optional LAN-scoped UFW firewall rule (does not alter existing Rasta ports):
   ```bash
   sudo ufw allow from 192.168.1.0/24 to any port 5080 proto tcp comment 'ComfyOrchestrator LAN HTTP'
   ```
5. Future HTTPS via Caddy: see [`cicd/ubuntu/Caddyfile.snippet`](../cicd/ubuntu/Caddyfile.snippet) (do not modify Rasta's live Caddy config until ready to switch `ASPNETCORE_URLS` to `http://127.0.0.1:5080`).

### Narrow Passwordless `sudoers` Rule
`bootstrap-ubuntu.sh` installs `/etc/sudoers.d/comfy-orchestrator` (`chmod 0440`, validated with `visudo -cf`), permitting `$APP_USER` to run only `systemctl {restart,start,stop,is-active,status} comfy-orchestrator` without a password prompt.

---

## 4. Manual Build & Export

From Windows PowerShell:
```powershell
.\build-and-export-ubuntu.ps1
# Optional Gitea upload:
.\build-and-export-ubuntu.ps1 -UploadToGitea -GiteaUrl "http://192.168.1.21:3000" -GiteaOwner "admin" -GiteaToken "<PAT>"
```

From Linux/macOS bash:
```bash
./build-and-export-ubuntu.sh
```

Both produce `dist-ubuntu-release/comfy-orchestrator-ubuntu-<version>.tar.gz` and `SHA256SUMS` (with `appsettings.Development.json` stripped and `web/dist/web/browser/*` bundled into `app/wwwroot`).

---

## 5. Health Checks & Instant Rollback

Every deployment via `deploy-comfy.sh`:
1. Verifies `SHA256SUMS` for `comfy-orchestrator-ubuntu.tar.gz` before extraction.
2. Swaps `/data/comfy-orchestrator/current` atomically to `releases/<version>` and restarts `comfy-orchestrator.service`.
3. Polls `http://127.0.0.1:5080/api/healthz` and `http://127.0.0.1:5080/api/readyz` (checking SQLite + `Storage__MediaRoot`).
4. Runs a **non-blocking** probe against `ComfyUi__BaseUrl/system_stats` (warns if the GPU workstation is powered off).
5. Retains the latest `KEEP_RELEASES` (`5`) releases without pruning the active target.

**Rollback to a cached local release:**
```bash
/data/comfy-orchestrator/deploy-comfy.sh <previous-version>
```

**Force re-download from Gitea Package Registry:**
```bash
/data/comfy-orchestrator/deploy-comfy.sh <version> --force-download
```

**Inspect service logs:**
```bash
sudo journalctl -u comfy-orchestrator -n 100 --no-pager
```

---

## 6. Shared Data Infrastructure (PostgreSQL + SeaweedFS S3)

To share the database and media blobs safely between the Ubuntu lab server (`192.168.1.21`) and local Windows dev builds (without sharing SQLite over SMB/NFS):

1. **Bootstrap Compose stack on `192.168.1.21`:**
   ```bash
   cp infra/.env.example infra/.env
   cp infra/seaweedfs/s3.json.template infra/seaweedfs/s3.json
   # Edit infra/.env and infra/seaweedfs/s3.json with strong secrets
   docker compose -f infra/docker-compose.infra.yml --env-file infra/.env up -d
   ```
2. **Optional LAN-scoped UFW rules:**
   ```bash
   sudo ufw allow from 192.168.1.0/24 to any port 5432 proto tcp comment 'ComfyOrchestrator Postgres LAN'
   sudo ufw allow from 192.168.1.0/24 to any port 8333 proto tcp comment 'ComfyOrchestrator SeaweedFS S3 LAN'
   ```
3. **Run the idempotent migrator (`--dry-run` first, then live):**
   ```bash
   dotnet run --project tools/ComfyOrchestrator.Migrator -- \
     --media-root /data/comfy-orchestrator/shared/data \
     --postgres "Host=192.168.1.21;Port=5432;Database=comfy_orchestrator;Username=comfy;Password=<SECRET>" \
     --s3-url "http://192.168.1.21:8333" \
     --s3-bucket "comfy-orchestrator" \
     --s3-access-key "<ACCESS_KEY>" \
     --s3-secret-key "<SECRET_KEY>" \
     --dry-run
   ```
4. **Update `/data/comfy-orchestrator/shared/app.env` on the lab server:**
   - `Database__Provider=Postgres`
   - `Database__ConnectionString=Host=127.0.0.1;Port=5432;Database=comfy_orchestrator;Username=comfy;Password=<SECRET>`
   - `Storage__Provider=SeaweedS3`
   - `Storage__LocalCacheRoot=/data/comfy-orchestrator/shared/data` *(keeps `logs/` and `tmp/` local)*
   - `Storage__S3__ServiceURL=http://127.0.0.1:8333`
   - `Storage__S3__Bucket=comfy-orchestrator`
   - `Storage__S3__AccessKey=<ACCESS_KEY>`
   - `Storage__S3__SecretKey=<SECRET_KEY>`
   - `Storage__S3__ForcePathStyle=true`
   - `Queue__WorkerEnabled=true`
5. **Connect local Windows dev build to the lab server:**
   - Copy `src/ComfyOrchestrator.Api/appsettings.LabDev.example.json` to `appsettings.Development.local.json` (or use `dotnet user-secrets`) with **`Queue:WorkerEnabled: false`** so your dev instance does not compete with the lab server's `GpuWorker`.
6. **Nightly Postgres backup cron:**
   ```bash
   0 3 * * * /data/comfy-orchestrator/infra/backup-postgres.sh >> /var/log/comfy-pg-backup.log 2>&1
   ```
