#!/usr/bin/env bash
set -euo pipefail

# ==============================================================================
# ComfyOrchestrator Ubuntu Server - Atomic Pull, Symlink Swap, systemd & Health
# ==============================================================================
# Installed at: /data/comfy-orchestrator/deploy-comfy.sh
#
# Usage:
#   /data/comfy-orchestrator/deploy-comfy.sh                         # Pulls & deploys 'latest' from Gitea
#   /data/comfy-orchestrator/deploy-comfy.sh v1.0.0                  # Deploys (or rolls back to) v1.0.0
#   /data/comfy-orchestrator/deploy-comfy.sh 20261213-160000-a1b2c3d # Instant rollback if cached locally
#   /data/comfy-orchestrator/deploy-comfy.sh v1.0.0 --force-download # Re-download even if cached locally
# ==============================================================================

APP_ROOT="${APP_ROOT:-/data/comfy-orchestrator}"
RELEASES_DIR="${APP_ROOT}/releases"
SHARED_DIR="${APP_ROOT}/shared"
DATA_DIR="${SHARED_DIR}/data"
CURRENT_LINK="${APP_ROOT}/current"
DEPLOY_ENV="${APP_ROOT}/deploy.env"
APP_ENV="${SHARED_DIR}/app.env"

VERSION="${1:-latest}"
FORCE_DOWNLOAD="false"
if [[ "${2:-}" == "--force-download" ]]; then
    FORCE_DOWNLOAD="true"
fi

if [[ ! -f "$DEPLOY_ENV" ]]; then
    echo "Error: Missing $DEPLOY_ENV. Copy deploy.env.example to $DEPLOY_ENV and set GITEA_URL, GITEA_OWNER, and GITEA_TOKEN." >&2
    exit 1
fi

if [[ ! -f "$APP_ENV" ]]; then
    echo "Error: Missing persistent runtime config $APP_ENV. Copy app.env.example to $APP_ENV." >&2
    exit 1
fi

# shellcheck disable=SC1090
source "$DEPLOY_ENV"

PACKAGE_NAME="${PACKAGE_NAME:-comfy-orchestrator-ubuntu}"
SERVICE_NAME="${SERVICE_NAME:-comfy-orchestrator}"
KEEP_RELEASES="${KEEP_RELEASES:-5}"
HEALTH_TIMEOUT_SEC="${HEALTH_TIMEOUT_SEC:-45}"

# Parse key runtime settings from systemd EnvironmentFile (KEY=VALUE)
read_env_value() {
    local key="$1"
    local file="$2"
    local val
    val="$(grep -E "^${key}=" "$file" | tail -n 1 | cut -d'=' -f2- || true)"
    val="${val%\"}"
    val="${val#\"}"
    val="${val%\'}"
    val="${val#\'}"
    printf '%s' "$val"
}

MEDIA_ROOT="$(read_env_value "Storage__MediaRoot" "$APP_ENV")"
if [[ -z "$MEDIA_ROOT" || "$MEDIA_ROOT" == *\\* || "$MEDIA_ROOT" == *:* ]]; then
    echo "Error: Storage__MediaRoot in $APP_ENV must be a valid Linux path (e.g. /data/comfy-orchestrator/shared/data). Got: '${MEDIA_ROOT}'" >&2
    exit 1
fi

ASPNET_URLS="$(read_env_value "ASPNETCORE_URLS" "$APP_ENV")"
HEALTH_PORT="5080"
if [[ "$ASPNET_URLS" =~ :([0-9]+) ]]; then
    HEALTH_PORT="${BASH_REMATCH[1]}"
fi

COMFY_BASE_URL="$(read_env_value "ComfyUi__BaseUrl" "$APP_ENV")"

mkdir -p "$RELEASES_DIR" "$DATA_DIR" "$MEDIA_ROOT"

# Prerequisite check: ffmpeg & ffprobe (warn with install guidance if missing)
if ! command -v ffmpeg >/dev/null 2>&1 || ! command -v ffprobe >/dev/null 2>&1; then
    echo "  [WARN] ffmpeg and/or ffprobe not found in PATH. Reel assembly and probing will fail until installed:" >&2
    echo "         sudo apt-get update && sudo apt-get install -y ffmpeg" >&2
fi

PREVIOUS_TARGET=""
if [[ -L "$CURRENT_LINK" && -d "$CURRENT_LINK" ]]; then
    PREVIOUS_TARGET="$(readlink -f "$CURRENT_LINK")"
fi

TARGET_DIR=""

# Fast-path local rollback if exact version is already unpacked in releases/
if [[ "$VERSION" != "latest" && "$FORCE_DOWNLOAD" == "false" && -d "${RELEASES_DIR}/${VERSION}" ]]; then
    TARGET_DIR="${RELEASES_DIR}/${VERSION}"
    echo "Using locally cached release for '${VERSION}': ${TARGET_DIR}"
elif [[ "$VERSION" != "latest" && "$FORCE_DOWNLOAD" == "false" && -d "${RELEASES_DIR}/comfy-orchestrator-ubuntu-${VERSION}" ]]; then
    TARGET_DIR="${RELEASES_DIR}/comfy-orchestrator-ubuntu-${VERSION}"
    echo "Using locally cached release for '${VERSION}': ${TARGET_DIR}"
else
    : "${GITEA_URL:?GITEA_URL must be set in $DEPLOY_ENV}"
    : "${GITEA_OWNER:?GITEA_OWNER must be set in $DEPLOY_ENV}"
    : "${GITEA_TOKEN:?GITEA_TOKEN must be set in $DEPLOY_ENV}"

    TMP_DIR="$(mktemp -d /tmp/comfy-deploy-XXXXXX)"
    cleanup() {
        rm -rf "$TMP_DIR"
    }
    trap cleanup EXIT

    TMP_TAR="${TMP_DIR}/comfy-orchestrator-ubuntu.tar.gz"
    TMP_SHA="${TMP_DIR}/SHA256SUMS"
    TMP_EXTRACT="${TMP_DIR}/extract"
    mkdir -p "$TMP_EXTRACT"

    BASE_PKG_URL="${GITEA_URL%/}/api/packages/${GITEA_OWNER}/generic/${PACKAGE_NAME}/${VERSION}"
    DOWNLOAD_URL="${BASE_PKG_URL}/comfy-orchestrator-ubuntu.tar.gz"
    SHA_URL="${BASE_PKG_URL}/SHA256SUMS"

    echo "Downloading ComfyOrchestrator release '${VERSION}' from ${DOWNLOAD_URL}..."
    curl --fail-with-body -sSL \
        -H "Authorization: token ${GITEA_TOKEN}" \
        -o "$TMP_TAR" \
        "$DOWNLOAD_URL"

    if curl -sfL -H "Authorization: token ${GITEA_TOKEN}" -o "$TMP_SHA" "$SHA_URL"; then
        echo "Verifying SHA256 checksum..."
        (
            cd "$TMP_DIR"
            grep 'comfy-orchestrator-ubuntu.tar.gz' "$TMP_SHA" | sha256sum -c -
        )
    else
        echo "  [WARN] SHA256SUMS not found at ${SHA_URL}; skipping checksum verification." >&2
    fi

    echo "Extracting release archive..."
    tar -xzf "$TMP_TAR" -C "$TMP_EXTRACT"

    EXTRACTED_DIR="$(find "$TMP_EXTRACT" -mindepth 1 -maxdepth 1 -type d | head -n 1)"
    if [[ -z "$EXTRACTED_DIR" ]]; then
        echo "Error: Archive did not contain a release folder." >&2
        exit 1
    fi

    if [[ -f "$EXTRACTED_DIR/VERSION" ]]; then
        RESOLVED_VER="$(tr -d '\r\n' < "$EXTRACTED_DIR/VERSION")"
    elif [[ "$VERSION" != "latest" ]]; then
        RESOLVED_VER="$VERSION"
    else
        RESOLVED_VER="$(basename "$EXTRACTED_DIR")"
    fi

    TARGET_DIR="${RELEASES_DIR}/${RESOLVED_VER}"
    rm -rf "$TARGET_DIR"
    mv "$EXTRACTED_DIR" "$TARGET_DIR"
fi

chmod +x "$TARGET_DIR/run-app.sh" 2>/dev/null || true
chmod +x "$TARGET_DIR/app/ComfyOrchestrator.Api" 2>/dev/null || true

if [[ ! -d "$TARGET_DIR/app/wwwroot" || ! -f "$TARGET_DIR/app/wwwroot/index.html" ]]; then
    echo "  [WARN] Angular SPA wwwroot/index.html missing in ${TARGET_DIR}/app/wwwroot" >&2
fi

# Atomic relative symlink swap (releases/<ver>)
if [[ "$TARGET_DIR" == "$RELEASES_DIR/"* ]]; then
    ln -sfn "releases/${TARGET_DIR#"$RELEASES_DIR/"}" "$CURRENT_LINK"
else
    ln -sfn "$TARGET_DIR" "$CURRENT_LINK"
fi
echo "Active release symlink updated -> $(readlink "$CURRENT_LINK") ($TARGET_DIR)"

# Restart systemd service using narrow passwordless sudo rule
echo "Restarting systemd service '${SERVICE_NAME}'..."
if ! sudo -n systemctl restart "$SERVICE_NAME"; then
    echo "Error: 'sudo -n systemctl restart ${SERVICE_NAME}' failed." >&2
    echo "Ensure /etc/systemd/system/${SERVICE_NAME}.service and /etc/sudoers.d/${SERVICE_NAME} are installed (see cicd/ubuntu/bootstrap-ubuntu.sh)." >&2
    exit 1
fi

if ! sudo -n systemctl is-active --quiet "$SERVICE_NAME"; then
    echo "Error: Service '${SERVICE_NAME}' is not active after restart." >&2
    journalctl -u "$SERVICE_NAME" -n 40 --no-pager >&2 || true
    exit 1
fi

# Post-deploy HTTP health verification (/api/healthz + /api/readyz)
probe_endpoint() {
    local name="$1"
    local url="$2"
    local deadline=$((SECONDS + HEALTH_TIMEOUT_SEC))
    local code="000"

    while (( SECONDS < deadline )); do
        code="$(curl -s -o /dev/null -w '%{http_code}' --max-time 3 "$url" || echo "000")"
        if [[ "$code" == "200" ]]; then
            printf "  [PASS] %-12s %s -> HTTP 200\n" "$name" "$url"
            return 0
        fi
        sleep 2
    done

    printf "  [FAIL] %-12s %s -> HTTP %s (after %ss)\n" "$name" "$url" "$code" "$HEALTH_TIMEOUT_SEC" >&2
    return 1
}

echo "Running post-deploy health checks on 127.0.0.1:${HEALTH_PORT} (timeout=${HEALTH_TIMEOUT_SEC}s)..."
HEALTH_FAILED=0
probe_endpoint "healthz" "http://127.0.0.1:${HEALTH_PORT}/api/healthz" || HEALTH_FAILED=1
probe_endpoint "readyz" "http://127.0.0.1:${HEALTH_PORT}/api/readyz" || HEALTH_FAILED=1

if [[ "$HEALTH_FAILED" -ne 0 ]]; then
    echo "Health check failed! Recent systemd logs:" >&2
    journalctl -u "$SERVICE_NAME" -n 50 --no-pager >&2 || true
    if [[ -n "$PREVIOUS_TARGET" && "$PREVIOUS_TARGET" != "$TARGET_DIR" ]]; then
        echo "To roll back immediately: ${APP_ROOT}/deploy-comfy.sh $(basename "$PREVIOUS_TARGET")" >&2
    fi
    exit 1
fi

# Non-blocking check against ComfyUI GPU workstation (warn only)
if [[ -n "$COMFY_BASE_URL" ]]; then
    COMFY_URL="${COMFY_BASE_URL%/}/system_stats"
    if curl -sf --max-time 3 "$COMFY_URL" >/dev/null 2>&1; then
        echo "  [OK]   ComfyUI GPU server reachable at ${COMFY_BASE_URL}"
    else
        echo "  [WARN] ComfyUI GPU server unreachable at ${COMFY_BASE_URL} (non-blocking; workstation may be powered off)" >&2
    fi
fi

# Prune old releases beyond KEEP_RELEASES (never prune active symlink target)
echo "Pruning old releases (keeping latest ${KEEP_RELEASES})..."
ACTIVE_REAL="$(readlink -f "$CURRENT_LINK")"
COUNT=0
while IFS= read -r rel_dir; do
    [[ -z "$rel_dir" ]] && continue
    COUNT=$((COUNT + 1))
    if (( COUNT > KEEP_RELEASES )); then
        cand_real="$(readlink -f "$rel_dir" 2>/dev/null || echo "$rel_dir")"
        if [[ "$cand_real" != "$ACTIVE_REAL" ]]; then
            echo "  Removing old release: $(basename "$rel_dir")"
            rm -rf "$rel_dir"
        fi
    fi
done < <(ls -1dt "${RELEASES_DIR}"/* 2>/dev/null || true)

echo "Deployment complete! Active release: ${ACTIVE_REAL}"
if [[ -n "$PREVIOUS_TARGET" && "$PREVIOUS_TARGET" != "$ACTIVE_REAL" ]]; then
    echo "Instant rollback command: ${APP_ROOT}/deploy-comfy.sh $(basename "$PREVIOUS_TARGET")"
fi
