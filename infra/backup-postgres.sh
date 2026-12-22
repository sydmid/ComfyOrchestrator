#!/usr/bin/env bash
set -euo pipefail

# Nightly PostgreSQL backup for ComfyOrchestrator (replaces SQLite VACUUM INTO).
# Example cron entry (03:00 daily):
#   0 3 * * * /data/comfy-orchestrator/infra/backup-postgres.sh >> /var/log/comfy-pg-backup.log 2>&1

BACKUP_DIR="${BACKUP_DIR:-/data/comfy-orchestrator/backups/postgres}"
KEEP_DAYS="${KEEP_DAYS:-7}"
CONTAINER="${POSTGRES_CONTAINER:-comfy-postgres}"
PG_USER="${POSTGRES_USER:-comfy}"
PG_DB="${POSTGRES_DB:-comfy_orchestrator}"

mkdir -p "$BACKUP_DIR"
STAMP="$(date -u +%Y%m%d-%H%M%S)"
OUT_FILE="$BACKUP_DIR/comfy-${STAMP}.sql.gz"

echo "[$(date -u --iso-8601=seconds)] Dumping $PG_DB from $CONTAINER -> $OUT_FILE"
docker exec "$CONTAINER" pg_dump -U "$PG_USER" -d "$PG_DB" --no-owner --no-privileges | gzip > "$OUT_FILE"

echo "[$(date -u --iso-8601=seconds)] Pruning backups older than $KEEP_DAYS days"
find "$BACKUP_DIR" -name 'comfy-*.sql.gz' -type f -mtime "+$KEEP_DAYS" -delete
echo "[$(date -u --iso-8601=seconds)] Done."
