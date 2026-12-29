#!/usr/bin/env bash
# LUMOS Deploy Helper — installed at /opt/lumos/deploy-helper.sh
# Owned by root, executable only by the deploy user (via sudoers rule).
# Invoked by the GitHub Actions deploy job after artifact transfer.
# Performs verified, locked, versioned release activation.
#
# Usage (from GitHub Actions via SSH):
#   /opt/lumos/deploy-helper.sh --version 7.0.0 \
#     --artifact /tmp/lumos-deploy/lumos-cloud-7.0.0-linux-x64.tar.gz \
#     --checksum /tmp/lumos-deploy/lumos-cloud-7.0.0-linux-x64.tar.gz.sha256
set -euo pipefail

LUMOS_USER="lumos"
RELEASES_DIR="/opt/lumos/releases"
CURRENT_LINK="/opt/lumos/current"
SERVICE_NAME="lumos-cloud"
LOCK_FILE="/var/run/lumos-deploy.lock"
KEEP_RELEASES=5
VERSION=""
ARTIFACT=""
CHECKSUM_FILE=""

while [ $# -gt 0 ]; do
    case "$1" in
        --version)  VERSION="$2"; shift 2 ;;
        --artifact) ARTIFACT="$2"; shift 2 ;;
        --checksum) CHECKSUM_FILE="$2"; shift 2 ;;
        *) echo "Unknown argument: $1"; exit 1 ;;
    esac
done

[ -z "$VERSION" ]  && { echo "[FAIL] --version is required."; exit 1; }
[ -z "$ARTIFACT" ] && { echo "[FAIL] --artifact is required."; exit 1; }
[ -z "$CHECKSUM_FILE" ] && { echo "[FAIL] --checksum is required."; exit 1; }
[ -f "$ARTIFACT" ] || { echo "[FAIL] Artifact not found: $ARTIFACT"; exit 1; }
[ -f "$CHECKSUM_FILE" ] || { echo "[FAIL] Checksum file not found: $CHECKSUM_FILE"; exit 1; }

# Validate semver format
if ! echo "$VERSION" | grep -qE '^[0-9]+\.[0-9]+\.[0-9]+$'; then
    echo "[FAIL] Invalid version format: $VERSION (expected MAJOR.MINOR.PATCH)."
    exit 1
fi

info()  { echo "[INFO] $1"; }
fail()  { echo "[FAIL] $1"; exit 1; }

echo "LUMOS Deploy Helper — version=$VERSION — $(date -u '+%Y-%m-%dT%H:%M:%SZ')"

# ---- Deployment lock ----
exec 200>"$LOCK_FILE"
if ! flock -n 200; then
    fail "Another deployment is in progress (lock: $LOCK_FILE). Aborting."
fi
trap 'flock -u 200; rm -f "$LOCK_FILE"' EXIT

RELEASE_DIR="$RELEASES_DIR/$VERSION"

# ---- Preflight ----
info "Checking disk space..."
AVAILABLE_KB=$(df -k "$RELEASES_DIR" | awk 'NR==2 {print $4}')
if [ "$AVAILABLE_KB" -lt 524288 ]; then  # 512 MB
    fail "Insufficient disk space: ${AVAILABLE_KB}KB available, need at least 512MB."
fi

info "Verifying artifact checksum..."
cd "$(dirname "$ARTIFACT")"
sha256sum -c "$(basename "$CHECKSUM_FILE")" || fail "Checksum verification failed."
info "Checksum OK."

[ -d "$RELEASE_DIR" ] && fail "Release $VERSION already deployed. Use a new version number."

# ---- Create release directory ----
info "Creating release directory: $RELEASE_DIR"
install -d -m 0755 "$RELEASE_DIR"

# ---- Extract artifact ----
info "Extracting artifact..."
tar -xzf "$ARTIFACT" -C "$RELEASE_DIR"
chown -R "$LUMOS_USER:$LUMOS_USER" "$RELEASE_DIR"
chmod -R o-rwx "$RELEASE_DIR"

# ---- Stop service ----
PREVIOUS_LINK="$(readlink -f "$CURRENT_LINK" 2>/dev/null || echo "")"
if systemctl is-active --quiet "$SERVICE_NAME" 2>/dev/null; then
    info "Stopping $SERVICE_NAME..."
    systemctl stop "$SERVICE_NAME"
fi

# ---- Activate release ----
info "Activating release $VERSION (symlink update)..."
ln -sfn "$RELEASE_DIR" "$CURRENT_LINK"
chown -h "$LUMOS_USER:$LUMOS_USER" "$CURRENT_LINK" 2>/dev/null || true

# ---- Start service ----
info "Starting $SERVICE_NAME..."
systemctl start "$SERVICE_NAME"
sleep 5

# ---- Verify ----
INTERNAL_PORT=$(grep -o '"internalPort":[[:space:]]*[0-9]*' /etc/lumos/production.json 2>/dev/null | grep -o '[0-9]*' || echo "5140")
HEALTH_URL="http://127.0.0.1:${INTERNAL_PORT}/health/live"
info "Checking internal health at $HEALTH_URL..."

MAX_ATTEMPTS=12
for i in $(seq 1 "$MAX_ATTEMPTS"); do
    HTTP_CODE=$(curl -sSo /dev/null -w "%{http_code}" --max-time 5 "$HEALTH_URL" 2>/dev/null || echo "000")
    if [ "$HTTP_CODE" = "200" ]; then
        info "Health check passed after $i attempt(s)."
        break
    fi
    if [ "$i" = "$MAX_ATTEMPTS" ]; then
        echo "[FAIL] Health check failed after $MAX_ATTEMPTS attempts (last HTTP $HTTP_CODE)."
        echo "[FAIL] Rolling back to previous release..."
        systemctl stop "$SERVICE_NAME" 2>/dev/null || true
        if [ -n "$PREVIOUS_LINK" ] && [ -d "$PREVIOUS_LINK" ]; then
            ln -sfn "$PREVIOUS_LINK" "$CURRENT_LINK"
            systemctl start "$SERVICE_NAME" || true
            info "Rollback complete: activated $(basename "$PREVIOUS_LINK")."
        fi
        fail "Deployment failed. Previous release restored."
    fi
    sleep 5
done

# ---- Reload Nginx ----
info "Reloading Nginx configuration..."
nginx -t && systemctl reload nginx || info "Nginx reload skipped (not configured or reload failed)."

# ---- Prune old releases ----
info "Pruning old releases (keeping last $KEEP_RELEASES)..."
# Only remove directories that look like LUMOS release versions (MAJOR.MINOR.PATCH)
find "$RELEASES_DIR" -maxdepth 1 -type d -name '[0-9]*.[0-9]*.[0-9]*' | \
    sort -V | head -n "-$KEEP_RELEASES" | \
    while read -r old_release; do
        if [ "$old_release" != "$RELEASE_DIR" ]; then
            info "Removing old release: $old_release"
            rm -rf "$old_release"
        fi
    done

# ---- Cleanup temp files ----
rm -f "$ARTIFACT" "$CHECKSUM_FILE" /tmp/lumos-deploy/release-manifest.json 2>/dev/null || true
rmdir /tmp/lumos-deploy 2>/dev/null || true

info "Deployment complete: version=$VERSION"
echo ""
echo "LUMOS $VERSION is now active at $CURRENT_LINK"
