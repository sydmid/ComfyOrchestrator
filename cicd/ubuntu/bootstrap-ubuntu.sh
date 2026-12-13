#!/usr/bin/env bash
set -euo pipefail

# ==============================================================================
# ComfyOrchestrator Ubuntu One-Time Bootstrap Script (Run on 192.168.1.21)
# ==============================================================================
# Creates /data/comfy-orchestrator layout, copies env templates, installs
# systemd unit + narrow sudoers rule for passwordless CI/CD restarts, and checks
# .NET 10 runtime & FFmpeg prerequisites.
#
# Usage (from cloned repo or copied cicd/ubuntu directory):
#   sudo bash cicd/ubuntu/bootstrap-ubuntu.sh
#   sudo APP_USER=omid bash cicd/ubuntu/bootstrap-ubuntu.sh
# ==============================================================================

if [[ $EUID -ne 0 ]]; then
    echo "Error: Run this bootstrap script as root (e.g. sudo bash $0)." >&2
    exit 1
fi

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
APP_ROOT="${APP_ROOT:-/data/comfy-orchestrator}"
SERVICE_NAME="${SERVICE_NAME:-comfy-orchestrator}"
APP_USER="${APP_USER:-${SUDO_USER:-omid}}"
APP_GROUP="${APP_GROUP:-$(id -gn "$APP_USER")}"
SYSTEMCTL_BIN="$(command -v systemctl)"

if ! id "$APP_USER" >/dev/null 2>&1; then
    echo "Error: Target user '$APP_USER' does not exist. Override with APP_USER=<user>." >&2
    exit 1
fi

echo "Bootstrapping ComfyOrchestrator on Ubuntu:"
echo "  APP_ROOT:     $APP_ROOT"
echo "  APP_USER:     $APP_USER ($APP_GROUP)"
echo "  SERVICE_NAME: $SERVICE_NAME"
echo ""

mkdir -p "$APP_ROOT/releases" "$APP_ROOT/shared/data"
chown -R "${APP_USER}:${APP_GROUP}" "$APP_ROOT"

install -m 0755 -o "$APP_USER" -g "$APP_GROUP" \
    "$SCRIPT_DIR/deploy-comfy.sh" "$APP_ROOT/deploy-comfy.sh"

if [[ ! -f "$APP_ROOT/deploy.env" ]]; then
    install -m 0600 -o "$APP_USER" -g "$APP_GROUP" \
        "$SCRIPT_DIR/deploy.env.example" "$APP_ROOT/deploy.env"
    echo "  [new] Created $APP_ROOT/deploy.env (edit GITEA_OWNER and GITEA_TOKEN!)"
else
    echo "  [ok]  Preserved existing $APP_ROOT/deploy.env"
fi

if [[ ! -f "$APP_ROOT/shared/app.env" ]]; then
    install -m 0600 -o "$APP_USER" -g "$APP_GROUP" \
        "$SCRIPT_DIR/app.env.example" "$APP_ROOT/shared/app.env"
    echo "  [new] Created $APP_ROOT/shared/app.env"
else
    echo "  [ok]  Preserved existing $APP_ROOT/shared/app.env"
fi

UNIT_DST="/etc/systemd/system/${SERVICE_NAME}.service"
sed \
    -e "s|REPLACE_USER|${APP_USER}|g" \
    -e "s|REPLACE_GROUP|${APP_GROUP}|g" \
    -e "s|/data/comfy-orchestrator|${APP_ROOT}|g" \
    "$SCRIPT_DIR/comfy-orchestrator.service" > "$UNIT_DST"
chmod 0644 "$UNIT_DST"
echo "  [ok]  Installed $UNIT_DST"

SUDOERS_FILE="/etc/sudoers.d/${SERVICE_NAME}"
cat > "$SUDOERS_FILE" <<EOF
# Allow ${APP_USER} non-interactive CI/CD deploys to restart/inspect ${SERVICE_NAME} only.
${APP_USER} ALL=(root) NOPASSWD: ${SYSTEMCTL_BIN} restart ${SERVICE_NAME}
${APP_USER} ALL=(root) NOPASSWD: ${SYSTEMCTL_BIN} start ${SERVICE_NAME}
${APP_USER} ALL=(root) NOPASSWD: ${SYSTEMCTL_BIN} stop ${SERVICE_NAME}
${APP_USER} ALL=(root) NOPASSWD: ${SYSTEMCTL_BIN} is-active ${SERVICE_NAME}
${APP_USER} ALL=(root) NOPASSWD: ${SYSTEMCTL_BIN} is-active --quiet ${SERVICE_NAME}
${APP_USER} ALL=(root) NOPASSWD: ${SYSTEMCTL_BIN} status ${SERVICE_NAME}
EOF
chmod 0440 "$SUDOERS_FILE"
visudo -cf "$SUDOERS_FILE"
echo "  [ok]  Installed & validated $SUDOERS_FILE"

systemctl daemon-reload
systemctl enable "${SERVICE_NAME}"
echo "  [ok]  Enabled ${SERVICE_NAME}.service"

echo ""
echo "Checking runtime prerequisites:"
if command -v dotnet >/dev/null 2>&1 && dotnet --list-runtimes 2>/dev/null | grep -qE 'Microsoft\.AspNetCore\.App 10\.'; then
    echo "  [OK]   .NET 10 ASP.NET Core runtime found"
else
    echo "  [WARN] .NET 10 ASP.NET Core runtime not detected in PATH (required unless deploying --self-contained)"
fi

if command -v ffmpeg >/dev/null 2>&1 && command -v ffprobe >/dev/null 2>&1; then
    echo "  [OK]   ffmpeg and ffprobe found"
else
    echo "  [WARN] ffmpeg/ffprobe missing. Install with: sudo apt-get update && sudo apt-get install -y ffmpeg"
fi

echo ""
echo "Next steps:"
echo "  1) Edit ${APP_ROOT}/deploy.env with your Gitea PAT (package:read) & owner"
echo "  2) Review ${APP_ROOT}/shared/app.env (Storage__MediaRoot, ComfyUi__BaseUrl)"
echo "  3) Optional LAN-only UFW rule (does not alter existing Rasta ports):"
echo "     sudo ufw allow from 192.168.1.0/24 to any port 5080 proto tcp comment 'ComfyOrchestrator LAN HTTP'"
