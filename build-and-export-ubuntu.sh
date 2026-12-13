#!/usr/bin/env bash
set -euo pipefail

# ==============================================================================
# ComfyOrchestrator - Build & Export for Ubuntu Server (systemd Runtime)
# ==============================================================================
# Builds the Angular 21 SPA into wwwroot, publishes ComfyOrchestrator.Api (.NET 10)
# for linux-x64, generates SHA256SUMS + release-meta.json, and packages a
# versioned .tar.gz archive (with optional Gitea Generic Package Registry upload).
#
# Usage:
#   ./build-and-export-ubuntu.sh [options]
#
# Options:
#   --version <ver>          Explicit release version (default: v* git tag or YYYYMMDD-HHMMSS-<sha>)
#   --rid <rid>              Target Runtime ID (default: linux-x64)
#   --self-contained         Bundle .NET 10 runtime (no runtime needed on Ubuntu)
#   --framework-dependent    Require .NET 10 ASP.NET Core runtime on Ubuntu (default)
#   --configuration <cfg>    Build configuration: Release | Debug (default: Release)
#   --no-restore, --offline  Skip NuGet/npm restore during build/publish
#   --output <dir>           Output staging root (default: ./dist-ubuntu-release)
#   --no-tar                 Skip creating the .tar.gz archive and SHA256SUMS
#   --upload-to-gitea        Upload archive, SHA256SUMS, and release-meta.json to Gitea
#   --gitea-url <url>        Gitea base URL (or env GITEA_URL)
#   --gitea-owner <owner>    Gitea package owner/org (or env GITEA_OWNER)
#   --gitea-token <token>    Gitea PAT with package:write (or env GITEA_TOKEN)
#   --package-name <name>    Gitea package name (default: comfy-orchestrator-ubuntu, or env PACKAGE_NAME)
#   -h, --help               Show this help message
# ==============================================================================

RELEASE_VERSION=""
RID="linux-x64"
SELF_CONTAINED="false"
CONFIGURATION="Release"
NO_RESTORE="false"
CREATE_TAR="true"
OUTPUT_ROOT=""
UPLOAD_TO_GITEA="false"
GITEA_URL="${GITEA_URL:-}"
GITEA_OWNER="${GITEA_OWNER:-}"
GITEA_TOKEN="${GITEA_TOKEN:-}"
PACKAGE_NAME="${PACKAGE_NAME:-comfy-orchestrator-ubuntu}"

usage() {
    sed -n '/^# Usage:/,/^# ====/p' "$0" | sed 's/^# \{0,1\}//'
}

while [[ $# -gt 0 ]]; do
    case "$1" in
        --version)
            RELEASE_VERSION="${2:?Missing value for --version}"
            shift 2
            ;;
        --rid)
            RID="${2:?Missing value for --rid}"
            shift 2
            ;;
        --self-contained)
            SELF_CONTAINED="true"
            shift
            ;;
        --framework-dependent)
            SELF_CONTAINED="false"
            shift
            ;;
        --configuration)
            CONFIGURATION="${2:?Missing value for --configuration}"
            shift 2
            ;;
        --no-restore|--offline)
            NO_RESTORE="true"
            shift
            ;;
        --output)
            OUTPUT_ROOT="${2:?Missing value for --output}"
            shift 2
            ;;
        --no-tar)
            CREATE_TAR="false"
            shift
            ;;
        --upload-to-gitea)
            UPLOAD_TO_GITEA="true"
            shift
            ;;
        --gitea-url)
            GITEA_URL="${2:?Missing value for --gitea-url}"
            shift 2
            ;;
        --gitea-owner)
            GITEA_OWNER="${2:?Missing value for --gitea-owner}"
            shift 2
            ;;
        --gitea-token)
            GITEA_TOKEN="${2:?Missing value for --gitea-token}"
            shift 2
            ;;
        --package-name)
            PACKAGE_NAME="${2:?Missing value for --package-name}"
            shift 2
            ;;
        -h|--help)
            usage
            exit 0
            ;;
        *)
            echo "Unknown option: $1" >&2
            usage >&2
            exit 1
            ;;
    esac
done

if [[ "$UPLOAD_TO_GITEA" == "true" && "$CREATE_TAR" == "false" ]]; then
    echo "Error: --upload-to-gitea cannot be combined with --no-tar." >&2
    exit 1
fi

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
API_CSPROJ="$SCRIPT_DIR/src/ComfyOrchestrator.Api/ComfyOrchestrator.Api.csproj"
FRONTEND_DIR="$SCRIPT_DIR/web"

if [[ ! -f "$API_CSPROJ" ]]; then
    echo "Error: API project not found: $API_CSPROJ" >&2
    exit 1
fi
if [[ ! -d "$FRONTEND_DIR" ]]; then
    echo "Error: Frontend directory not found: $FRONTEND_DIR" >&2
    exit 1
fi

GIT_SHA="$(git -C "$SCRIPT_DIR" rev-parse HEAD 2>/dev/null || echo "unknown")"
SHORT_SHA="$(git -C "$SCRIPT_DIR" rev-parse --short HEAD 2>/dev/null || echo "local")"
BUILD_UTC="$(date -u +%Y-%m-%dT%H:%M:%SZ)"

if [[ -z "$RELEASE_VERSION" ]]; then
    EXACT_TAG="$(git -C "$SCRIPT_DIR" describe --tags --exact-match --match 'v*' HEAD 2>/dev/null || true)"
    if [[ -n "$EXACT_TAG" ]]; then
        RELEASE_VERSION="$EXACT_TAG"
    else
        RELEASE_VERSION="$(date -u +%Y%m%d-%H%M%S)-${SHORT_SHA}"
    fi
fi

OUTPUT_ROOT="${OUTPUT_ROOT:-$SCRIPT_DIR/dist-ubuntu-release}"
RELEASE_NAME="comfy-orchestrator-ubuntu-${RELEASE_VERSION}"
STAGE_DIR="${OUTPUT_ROOT}/${RELEASE_NAME}"
APP_OUT_DIR="${STAGE_DIR}/app"

rm -rf "$STAGE_DIR"
mkdir -p "$APP_OUT_DIR"

echo "============================================================"
echo " ComfyOrchestrator Ubuntu Release Builder"
echo "============================================================"
echo "  Version:       $RELEASE_VERSION"
echo "  UTC Timestamp: $BUILD_UTC"
echo "  Git SHA:       $GIT_SHA"
echo "  Target RID:    $RID (SelfContained=$SELF_CONTAINED, Config=$CONFIGURATION)"
echo "============================================================"

# ------------------------------------------------------------------------------
# Step 1: Build Angular 21 Production SPA
# ------------------------------------------------------------------------------
echo ""
echo "Building Angular 21 production bundle..."
(
    cd "$FRONTEND_DIR"
    if [[ -s "$HOME/.nvm/nvm.sh" ]]; then
        # shellcheck disable=SC1091
        . "$HOME/.nvm/nvm.sh"
    fi

    if ! command -v npm >/dev/null 2>&1; then
        echo "Error: 'npm' not found in PATH." >&2
        exit 1
    fi

    if [[ "$NO_RESTORE" == "false" && ! -d node_modules ]]; then
        echo "Installing frontend dependencies (npm ci)..."
        npm ci
    fi

    npm run build -- --configuration=production
)

BUILT_BROWSER_DIR="$FRONTEND_DIR/dist/web/browser"
if [[ ! -f "$BUILT_BROWSER_DIR/index.html" ]]; then
    INDEX_HTML="$(find "$FRONTEND_DIR/dist" -maxdepth 4 -name 'index.html' | head -n 1 || true)"
    if [[ -z "$INDEX_HTML" ]]; then
        echo "Error: Could not locate compiled index.html under $FRONTEND_DIR/dist" >&2
        exit 1
    fi
    BUILT_BROWSER_DIR="$(dirname "$INDEX_HTML")"
fi

# ------------------------------------------------------------------------------
# Step 2: Publish ComfyOrchestrator.Api (.NET 10)
# ------------------------------------------------------------------------------
echo ""
echo "Publishing ComfyOrchestrator.Api ($RID, SelfContained=$SELF_CONTAINED, Config=$CONFIGURATION)..."
# Prevent MSBuild from interpreting an inherited VERSION env var (e.g. v1.0.0) as $(Version)
unset VERSION || true

if ! command -v dotnet >/dev/null 2>&1; then
    echo "Error: 'dotnet' CLI not found in PATH." >&2
    exit 1
fi

PUBLISH_ARGS=(
    "$API_CSPROJ"
    -c "$CONFIGURATION"
    -r "$RID"
    --self-contained "$SELF_CONTAINED"
    -o "$APP_OUT_DIR"
    --nologo
    -v m
)
[[ "$NO_RESTORE" == "true" ]] && PUBLISH_ARGS+=(--no-restore)

dotnet publish "${PUBLISH_ARGS[@]}"

# Never ship local Development appsettings (contains Windows tools/ffmpeg/ffmpeg.exe paths)
rm -f "$APP_OUT_DIR/appsettings.Development.json"

# Populate a clean production wwwroot directly inside the staged app directory
rm -rf "$APP_OUT_DIR/wwwroot"
mkdir -p "$APP_OUT_DIR/wwwroot"
cp -a "$BUILT_BROWSER_DIR"/. "$APP_OUT_DIR/wwwroot/"

if [[ "$SELF_CONTAINED" == "true" && -f "$APP_OUT_DIR/ComfyOrchestrator.Api" ]]; then
    chmod +x "$APP_OUT_DIR/ComfyOrchestrator.Api"
    ENTRY_TYPE="bin"
    ENTRY_FILE="ComfyOrchestrator.Api"
elif [[ -f "$APP_OUT_DIR/ComfyOrchestrator.Api.dll" ]]; then
    ENTRY_TYPE="dll"
    ENTRY_FILE="ComfyOrchestrator.Api.dll"
else
    echo "Error: Expected published entry file not found in $APP_OUT_DIR" >&2
    exit 1
fi

echo "  [ok] API published ($ENTRY_TYPE: $ENTRY_FILE) + Angular wwwroot bundled"

# ------------------------------------------------------------------------------
# Step 3: Write VERSION, release-meta.json, and systemd launcher wrapper
# ------------------------------------------------------------------------------
printf '%s\n' "$RELEASE_VERSION" > "$STAGE_DIR/VERSION"

cat > "$STAGE_DIR/release-meta.json" <<EOF
{
  "version": "${RELEASE_VERSION}",
  "timestampUtc": "${BUILD_UTC}",
  "gitSha": "${GIT_SHA}",
  "rid": "${RID}",
  "selfContained": ${SELF_CONTAINED},
  "configuration": "${CONFIGURATION}",
  "entryType": "${ENTRY_TYPE}",
  "entryFile": "${ENTRY_FILE}",
  "frontendIncluded": true
}
EOF

cat > "$STAGE_DIR/run-app.sh" <<'EOF'
#!/usr/bin/env bash
set -euo pipefail

BASE_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
APP_DIR="${BASE_DIR}/app"

if ! command -v dotnet >/dev/null 2>&1; then
    for candidate in "${DOTNET_ROOT:-}" "$HOME/.dotnet" "/usr/local/dotnet" "/usr/share/dotnet"; do
        if [[ -n "$candidate" && -x "$candidate/dotnet" ]]; then
            export DOTNET_ROOT="$candidate"
            export PATH="$candidate:$PATH"
            break
        fi
    done
fi

cd "$APP_DIR"
if [[ -x "./ComfyOrchestrator.Api" ]]; then
    exec "./ComfyOrchestrator.Api"
fi

exec dotnet "./ComfyOrchestrator.Api.dll"
EOF
chmod +x "$STAGE_DIR/run-app.sh"

# ------------------------------------------------------------------------------
# Step 4: Package .tar.gz, Compute SHA256SUMS & Optional Gitea Upload
# ------------------------------------------------------------------------------
echo ""
echo "============================================================"
echo " Export Complete! Version: $RELEASE_VERSION"
echo "============================================================"
echo "Staged directory: $STAGE_DIR"

if [[ "$CREATE_TAR" == "true" ]]; then
    TAR_FILENAME="${RELEASE_NAME}.tar.gz"
    TAR_PATH="${OUTPUT_ROOT}/${TAR_FILENAME}"
    LATEST_LINK="${OUTPUT_ROOT}/comfy-orchestrator-ubuntu-latest.tar.gz"
    SHA_FILE="${OUTPUT_ROOT}/SHA256SUMS"
    LOCAL_SHA_FILE="${OUTPUT_ROOT}/${RELEASE_NAME}.sha256"

    echo "Creating archive: $TAR_PATH"
    tar -C "$OUTPUT_ROOT" -czf "$TAR_PATH" "$RELEASE_NAME"
    ln -sfn "$TAR_FILENAME" "$LATEST_LINK"

    TAR_HASH="$(sha256sum "$TAR_PATH" | awk '{print $1}')"
    META_HASH="$(sha256sum "$STAGE_DIR/release-meta.json" | awk '{print $1}')"

    {
        printf '%s  comfy-orchestrator-ubuntu.tar.gz\n' "$TAR_HASH"
        printf '%s  release-meta.json\n' "$META_HASH"
    } > "$SHA_FILE"
    printf '%s  %s\n' "$TAR_HASH" "$TAR_FILENAME" > "$LOCAL_SHA_FILE"

    echo "Archive ready:   $TAR_PATH"
    echo "SHA256SUMS:      $SHA_FILE"

    if [[ "$UPLOAD_TO_GITEA" == "true" ]]; then
        : "${GITEA_URL:?--gitea-url or GITEA_URL is required with --upload-to-gitea}"
        : "${GITEA_OWNER:?--gitea-owner or GITEA_OWNER is required with --upload-to-gitea}"
        : "${GITEA_TOKEN:?--gitea-token or GITEA_TOKEN is required with --upload-to-gitea}"

        BASE_URL="${GITEA_URL%/}/api/packages/${GITEA_OWNER}/generic/${PACKAGE_NAME}"
        echo ""
        echo "Uploading ${RELEASE_VERSION} to Gitea Generic Package Registry (${BASE_URL})..."

        for fname_src in \
            "comfy-orchestrator-ubuntu.tar.gz|${TAR_PATH}" \
            "release-meta.json|${STAGE_DIR}/release-meta.json" \
            "SHA256SUMS|${SHA_FILE}"; do
            remote_name="${fname_src%%|*}"
            local_path="${fname_src#*|}"
            curl --fail-with-body -sS \
                -H "Authorization: token ${GITEA_TOKEN}" \
                --upload-file "$local_path" \
                "${BASE_URL}/${RELEASE_VERSION}/${remote_name}"
        done

        echo "Updating 'latest' pointer..."
        for remote_name in "comfy-orchestrator-ubuntu.tar.gz" "release-meta.json" "SHA256SUMS"; do
            curl -sS -X DELETE -H "Authorization: token ${GITEA_TOKEN}" "${BASE_URL}/latest/${remote_name}" >/dev/null || true
        done

        for fname_src in \
            "comfy-orchestrator-ubuntu.tar.gz|${TAR_PATH}" \
            "release-meta.json|${STAGE_DIR}/release-meta.json" \
            "SHA256SUMS|${SHA_FILE}"; do
            remote_name="${fname_src%%|*}"
            local_path="${fname_src#*|}"
            curl --fail-with-body -sS \
                -H "Authorization: token ${GITEA_TOKEN}" \
                --upload-file "$local_path" \
                "${BASE_URL}/latest/${remote_name}"
        done

        echo "Published ${RELEASE_VERSION} (with SHA256SUMS) and updated 'latest' in Gitea Package Registry."
    fi
fi
