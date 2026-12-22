# ComfyOrchestrator — Easy Home Lab Deployment Guide (`192.168.1.21`)

Modelled after `rasta-project-management`'s Ubuntu deployment style, tailored to co-exist cleanly with your existing `~/rasta/` stack and Gitea instance on **`192.168.1.21`**.

---

## 1. Co-Existence Port & Path Matrix (`192.168.1.21`)

> **Important catch from inspecting `~/rasta/`:** Rasta already runs **SeaweedFS** on host ports **`8333` (S3), `8888` (Filer), `9333` (Master), and `8080` (Volume)**. Do **not** bind a second SeaweedFS to `8333`.

| Stack | Host Path | Service / Container | Host Port | Notes |
| :--- | :--- | :--- | :---: | :--- |
| **Rasta** (existing) | `~/rasta/` | Native `.NET 10` / Node (TMUX) | `4010`, `5001`, `5005`, `7123`, `7125`, `7126`, `7130`, `44166` | Do not modify |
| **Rasta** (existing) | Docker volumes | `mssql-codefirst` | `14330` | SQL Server |
| **Rasta** (existing) | Docker volumes | `rabbitmq` | `5672`, `15672` | RabbitMQ |
| **Rasta** (existing) | Docker volumes | `seaweedfs` | `8333`, `8888`, `9333`, `8080` | **Option A:** reuse `:8333` with bucket `comfy-orchestrator` |
| **Rasta** (existing) | `cicd/edge/` | `rasta-edge-caddy` | `80`, `443` | Edge TLS |
| **Gitea** (existing) | LAN | Gitea + `act_runner` | `3000`, `2222` | CI/CD & Package Registry |
| **ComfyOrchestrator** | `/data/comfy-orchestrator/` | `comfy-orchestrator.service` (systemd) | `5080` | API + Angular SPA |
| **ComfyOrchestrator** | `/data/comfy-orchestrator/postgres` | `comfy-postgres` (Docker) | `5432` | PostgreSQL 16 |
| **ComfyOrchestrator** | `/data/comfy-orchestrator/seaweedfs` | `comfy-seaweed-*` (Docker, *Option B only*) | `8334` | Only if you want isolated SeaweedFS |
| **ComfyUI GPU** | `192.168.1.156` | Remote GPU workstation | `8188` | RTX 3080 Ti |

---

## 2. Host Directory Layout (`/data/comfy-orchestrator`)

Just like `~/rasta/` keeps mutable state outside `releases/`, ComfyOrchestrator does the same:

```text
/data/comfy-orchestrator/
├── current -> releases/<version>      # Atomic symlink (rollback in 1 sec)
├── deploy-comfy.sh                    # Pulls Gitea package, swaps symlink, restarts systemd
├── deploy.env                         # Gitea URL, owner, PAT (package:read) [chmod 600]
├── releases/<version>/
│   ├── VERSION
│   ├── run-app.sh
│   └── app/                           # Published .NET 10 API + Angular wwwroot
├── infra/                             # Copied from repo infra/
│   ├── docker-compose.infra.yml
│   ├── .env                           # Postgres / S3 secrets [chmod 600]
│   ├── backup-postgres.sh
│   └── seaweedfs/s3.json              # Only for Option B (isolated SeaweedFS)
├── postgres/                          # Persistent PostgreSQL 16 data
├── seaweedfs/                         # Only for Option B (isolated SeaweedFS)
├── backups/postgres/                  # Nightly pg_dump .sql.gz (7 days kept)
└── shared/
    ├── app.env                        # systemd EnvironmentFile [chmod 600]
    └── data/                          # Local scratch cache (tmp/, logs/) + SQLite fallback
```

---

## 3. Step-by-Step First-Time Setup (Ubuntu `192.168.1.21`)

### Step A — Pick Your SeaweedFS Mode

- **Option A (Recommended — Zero Extra SeaweedFS RAM/Disk):** Reuse Rasta's running SeaweedFS on `192.168.1.21:8333`, with ComfyOrchestrator using its own bucket `comfy-orchestrator` and Rasta's S3 access/secret key.
- **Option B (Fully Isolated):** Run ComfyOrchestrator's own SeaweedFS on host port **`8334`** (already the default in `infra/.env.example`).

### Step B — Start Stateful Infra (Docker Compose)

On Ubuntu (`192.168.1.21`):

```bash
mkdir -p /data/comfy-orchestrator/infra
# Copy repo infra/* into /data/comfy-orchestrator/infra/
cd /data/comfy-orchestrator/infra

cp .env.example .env
nano .env   # Set a strong POSTGRES_PASSWORD
chmod 600 .env

# Option A (recommended: Postgres only, reuse Rasta's SeaweedFS on :8333):
docker compose -f docker-compose.infra.yml --env-file .env up -d postgres

# Option B (isolated Postgres + isolated SeaweedFS on :8334):
# cp seaweedfs/s3.json.template seaweedfs/s3.json && nano seaweedfs/s3.json
# docker compose -f docker-compose.infra.yml --env-file .env up -d
```

Verify containers are healthy:

```bash
docker compose -f docker-compose.infra.yml ps
```

### Step C — Open LAN-Only Firewall Ports (UFW)

Never expose `5432` or `8334` to the public internet—restrict to your LAN (`192.168.1.0/24`), matching Rasta's `setup-firewall.sh` approach:

```bash
sudo ufw allow from 192.168.1.0/24 to any port 5080 proto tcp comment 'ComfyOrchestrator API LAN'
sudo ufw allow from 192.168.1.0/24 to any port 5432 proto tcp comment 'ComfyOrchestrator Postgres LAN'
# Option B only:
# sudo ufw allow from 192.168.1.0/24 to any port 8334 proto tcp comment 'ComfyOrchestrator SeaweedFS LAN'
```

### Step D — One-Time In-Place Data Migration on `192.168.1.21` (SQLite + Disk → Postgres + SeaweedFS)

> **Everything runs directly on `192.168.1.21`** against `/data/comfy-orchestrator/shared/data`. Nothing from your Windows machine is migrated.

1. **Stop the service and snapshot SQLite (instant rollback safety):**
   ```bash
   sudo systemctl stop comfy-orchestrator
   cp -a /data/comfy-orchestrator/shared/data/db /data/comfy-orchestrator/backups/sqlite-pre-migration
   ```
   *(Make sure the SQLite DB has already been migrated to the latest EF Core schema by booting the latest release once before stopping.)*

2. **Publish on Windows (server only has the .NET 10 runtime, not the SDK) and copy to `192.168.1.21`:**
   ```powershell
   dotnet publish tools/ComfyOrchestrator.Migrator/ComfyOrchestrator.Migrator.csproj -c Release -r linux-x64 --no-self-contained -o dist-migrator-linux
   scp -r dist-migrator-linux omid@192.168.1.21:/data/comfy-orchestrator/migrator
   ```

3. **Run the migrator directly on `192.168.1.21` (`--dry-run` first, then remove `--dry-run`):**
   ```bash
   dotnet /data/comfy-orchestrator/migrator/ComfyOrchestrator.Migrator.dll \
     --media-root /data/comfy-orchestrator/shared/data \
     --postgres "Host=127.0.0.1;Port=5432;Database=comfy_orchestrator;Username=comfy;Password=<POSTGRES_PASSWORD>" \
     --s3-url "http://127.0.0.1:8333" \
     --s3-bucket "comfy-orchestrator" \
     --s3-access-key "<S3_ACCESS_KEY>" \
     --s3-secret-key "<S3_SECRET_KEY>" \
     --dry-run
   ```
   *(For Option B, use `http://127.0.0.1:8334`. Runs over local loopback—no LAN transfer needed.)*
   The migrator is **idempotent and resumable**—re-running skips already-migrated rows and S3 objects with matching byte size.

   *Note:* Keep `/data/comfy-orchestrator/shared/data/db` and the old media folders untouched until you have verified the app on Postgres + SeaweedFS.

### Step E — Switch Lab App Config (`/data/comfy-orchestrator/shared/app.env`)

Edit `/data/comfy-orchestrator/shared/app.env` (no `export` keywords, `chmod 600`):

```env
ASPNETCORE_ENVIRONMENT=Production
ASPNETCORE_URLS=http://0.0.0.0:5080

# Shared PostgreSQL on this host
Database__Provider=Postgres
Database__ConnectionString=Host=127.0.0.1;Port=5432;Database=comfy_orchestrator;Username=comfy;Password=<POSTGRES_PASSWORD>

# Shared SeaweedFS S3 (Option A: :8333 / Option B: :8334)
Storage__Provider=SeaweedS3
Storage__LocalCacheRoot=/data/comfy-orchestrator/shared/data
Storage__MediaRoot=/data/comfy-orchestrator/shared/data
Storage__S3__ServiceURL=http://127.0.0.1:8333
Storage__S3__Bucket=comfy-orchestrator
Storage__S3__AccessKey=<S3_ACCESS_KEY>
Storage__S3__SecretKey=<S3_SECRET_KEY>
Storage__S3__ForcePathStyle=true
Storage__S3__UseHttp=true
Storage__S3__AutoCreateBucket=true

# Lab server is the SOLE GPU worker
Queue__WorkerEnabled=true

ComfyUi__BaseUrl=http://192.168.1.156:8188
Media__FfmpegPath=ffmpeg
Media__FfprobePath=ffprobe
```

Restart and verify:

```bash
sudo systemctl restart comfy-orchestrator
curl -sf http://127.0.0.1:5080/api/healthz && echo
curl -sf http://127.0.0.1:5080/api/readyz && echo
```

### Step F — Enable Nightly Postgres Backups

```bash
chmod +x /data/comfy-orchestrator/infra/backup-postgres.sh
(crontab -l 2>/dev/null; echo "0 3 * * * /data/comfy-orchestrator/infra/backup-postgres.sh >> /var/log/comfy-pg-backup.log 2>&1") | crontab -
```

---

## 4. Connect Your Local Windows Dev Build to the Lab Server

Copy [appsettings.LabDev.example.json](../src/ComfyOrchestrator.Api/appsettings.LabDev.example.json) values into `dotnet user-secrets` (preferred — never committed to Git) so your local dev API shares the lab Postgres + SeaweedFS while keeping `tmp/` and `logs/` local and **never competing with the lab GPU worker**:

```powershell
cd src\ComfyOrchestrator.Api
dotnet user-secrets init
dotnet user-secrets set "Database:Provider" "Postgres"
dotnet user-secrets set "Database:ConnectionString" "Host=192.168.1.21;Port=5432;Database=comfy_orchestrator;Username=comfy;Password=<POSTGRES_PASSWORD>"
dotnet user-secrets set "Storage:Provider" "SeaweedS3"
dotnet user-secrets set "Storage:LocalCacheRoot" "./.data"
dotnet user-secrets set "Storage:S3:ServiceURL" "http://192.168.1.21:8333"
dotnet user-secrets set "Storage:S3:Bucket" "comfy-orchestrator"
dotnet user-secrets set "Storage:S3:AccessKey" "<S3_ACCESS_KEY>"
dotnet user-secrets set "Storage:S3:SecretKey" "<S3_SECRET_KEY>"
dotnet user-secrets set "Queue:WorkerEnabled" "false"
```

*(Automated tests and `just start-dev-mock` are unaffected and continue to use SQLite + Local Disk automatically.)*

---

## 5. Day-to-Day Deploys & Rollback (Gitea CI/CD)

Just like Rasta:
- **Triggers:** pushing to `main`, `release/*`, or `v*` tags triggers `.gitea/workflows/build-and-deploy.yml` (`feat/*` pushes do **not** deploy).
- **Manual dual push (GitHub + Gitea):** `git push origin HEAD:main --follow-tags`
- **Host script sync:** `/data/comfy-orchestrator/deploy-comfy.sh` lives outside `releases/`—copy `cicd/ubuntu/deploy-comfy.sh` whenever it changes in git.
- **Instant rollback:**
  ```bash
  /data/comfy-orchestrator/deploy-comfy.sh <previous-version>
  ```
- **Logs:**
  ```bash
  sudo journalctl -u comfy-orchestrator -n 100 --no-pager
  ```

---

## 6. Quick Troubleshooting

| Symptom | Check / Fix |
| :--- | :--- |
| `port is already allocated: 8333` | Rasta's SeaweedFS already owns `:8333`. Use **Option A** (`up -d postgres`) or set `SEAWEED_S3_PORT=8334` in `infra/.env`. |
| `/api/readyz` returns `503` | Check Postgres (`docker ps`) and SeaweedFS (`curl http://127.0.0.1:8333/status` or bucket creds). |
| Dev build steals jobs from lab server | Ensure `Queue:WorkerEnabled` is `false` in Windows `user-secrets` / dev config. |
| Video scrubbing fails / no `206` | Confirm request hits `/api/clips/{id}/video` (streams via `BlobHttpResults` with `Accept-Ranges: bytes`). |
| Migrator reports pending SQLite migrations | Boot the API once against that SQLite DB so `MigrateAsync()` upgrades its schema first, then re-run migrator. |
| Want to double-check DB row counts | `docker exec comfy-postgres psql -U comfy -d comfy_orchestrator -c "\dt"` |
