#!/usr/bin/env bash
# LUMOS Deploy Helper — installed at /opt/lumos/deploy-helper.sh
# Owned by root:root, mode 0750. Executable only by the deploy user via a
# narrow sudoers rule: lumos-deploy ALL=(root) NOPASSWD: /opt/lumos/deploy-helper.sh
#
# Invoked by the GitHub Actions deploy job after artifact transfer:
#   sudo /opt/lumos/deploy-helper.sh \
#     --version 1.0.0 \
#     --artifact /tmp/lumos-deploy/lumos-cloud-1.0.0-linux-x64.tar.gz \
#     --checksum /tmp/lumos-deploy/lumos-cloud-1.0.0-linux-x64.tar.gz.sha256
#
# Security model:
#   - Runs as root (via sudo); lumos-deploy user has no other root access.
#   - Artifact path is restricted to STAGING_DIR allowlist; symlinks are rejected.
#   - Artifact is copied to a root-owned staging area before checksum verification
#     (prevents TOCTOU manipulation between transfer and verification).
#   - Archive contents are inspected for path traversal and absolute paths.
#   - Release directories are owned root:lumos (not writable by the runtime account).
#   - The deployment lock uses a stable /run/lumos/deploy.lock inode; not deleted on exit.
#   - Nginx is NOT reloaded from this script (Nginx config is static; no reload needed).
#   - Rollback activates the previous release on health/ready failure or version mismatch.
set -euo pipefail

LUMOS_USER="lumos"
RELEASES_DIR="/opt/lumos/releases"
CURRENT_LINK="/opt/lumos/current"
SERVICE_NAME="lumos-cloud"
LOCK_DIR="/run/lumos"
LOCK_FILE="$LOCK_DIR/deploy.lock"
STAGING_DIR="/tmp/lumos-deploy"
SAFE_STAGING_BASE="/run/lumos"
KEEP_RELEASES=5
VERSION=""
ARTIFACT=""
CHECKSUM_FILE=""

while [ $# -gt 0 ]; do
    case "$1" in
        --version)  VERSION="$2"; shift 2 ;;
        --artifact) ARTIFACT="$2"; shift 2 ;;
        --checksum) CHECKSUM_FILE="$2"; shift 2 ;;
        *) echo "[FAIL] Unknown argument: $1"; exit 1 ;;
    esac
done

info() { echo "[INFO] $1"; }
fail() { echo "[FAIL] $1"; exit 1; }

[ -z "$VERSION" ]       && fail "--version is required."
[ -z "$ARTIFACT" ]      && fail "--artifact is required."
[ -z "$CHECKSUM_FILE" ] && fail "--checksum is required."

# ---- Validate version format (semver MAJOR.MINOR.PATCH only) ----
echo "$VERSION" | grep -qE '^[0-9]+\.[0-9]+\.[0-9]+$' \
    || fail "Invalid version: '$VERSION' (expected MAJOR.MINOR.PATCH)."

# ---- Allowlist: artifact and checksum must be under STAGING_DIR ----
# Use realpath to resolve the actual path; reject if it starts with a symlink
# or points outside the allowed staging directory.
ARTIFACT_REAL=$(realpath --no-symlinks "$ARTIFACT" 2>/dev/null) \
    || fail "Cannot resolve artifact path: $ARTIFACT"
CHECKSUM_REAL=$(realpath --no-symlinks "$CHECKSUM_FILE" 2>/dev/null) \
    || fail "Cannot resolve checksum path: $CHECKSUM_FILE"

# --no-symlinks returns the logical path without following symlinks; check the prefix.
[[ "$ARTIFACT_REAL" == "$STAGING_DIR/"* ]] \
    || fail "Artifact must be under $STAGING_DIR (got: $ARTIFACT_REAL)."
[[ "$CHECKSUM_REAL" == "$STAGING_DIR/"* ]] \
    || fail "Checksum must be under $STAGING_DIR (got: $CHECKSUM_REAL)."

# Ensure both are regular files (reject symlinks, devices, etc.)
[ -f "$ARTIFACT" ] && [ ! -L "$ARTIFACT" ] \
    || fail "Artifact must be a regular file (not a symlink): $ARTIFACT"
[ -f "$CHECKSUM_FILE" ] && [ ! -L "$CHECKSUM_FILE" ] \
    || fail "Checksum must be a regular file (not a symlink): $CHECKSUM_FILE"

# ---- Deployment lock (stable inode — do not delete the file on exit) ----
mkdir -p "$LOCK_DIR"
exec 200>"$LOCK_FILE"
flock -n 200 || fail "Another deployment is in progress (lock: $LOCK_FILE)."
# Release lock on exit but preserve the lock file so the inode is stable.
trap 'flock -u 200' EXIT

echo "LUMOS Deploy Helper — version=$VERSION — $(date -u '+%Y-%m-%dT%H:%M:%SZ')"

# ---- Copy artifact to root-owned staging (TOCTOU protection) ----
# The lumos-deploy user owns /tmp/lumos-deploy; a malicious user could replace files
# between our path check and our read. Copying to a root-owned, 0700 directory before
# verification closes the window.
SAFE_STAGING=$(mktemp -d "$SAFE_STAGING_BASE/deploy-staging-XXXXXXXX")
chmod 700 "$SAFE_STAGING"
trap 'flock -u 200; rm -rf "$SAFE_STAGING"' EXIT

info "Copying artifact to root-owned staging area..."
install -m 600 "$ARTIFACT" "$SAFE_STAGING/artifact.tar.gz"
install -m 600 "$CHECKSUM_FILE" "$SAFE_STAGING/artifact.tar.gz.sha256"

# ---- Preflight checks ----
info "Checking disk space..."
AVAILABLE_KB=$(df -k "$RELEASES_DIR" | awk 'NR==2 {print $4}')
[ "$AVAILABLE_KB" -lt 524288 ] \
    && fail "Insufficient disk space: ${AVAILABLE_KB}KB available, need 512MB."

info "Verifying artifact checksum..."
cd "$SAFE_STAGING"
sha256sum --check --strict artifact.tar.gz.sha256 \
    || fail "Checksum verification failed — artifact may be corrupted or tampered."
info "Checksum OK."

# ---- Inspect archive for unsafe entries ----
info "Inspecting archive contents..."
while IFS= read -r entry; do
    case "$entry" in
        /*)    fail "Archive contains absolute path: '$entry'" ;;
        ../*|*/../*) fail "Archive contains path traversal: '$entry'" ;;
    esac
    # Reject Unix device files
    if tar -tzf artifact.tar.gz 2>/dev/null | grep -q "^$entry$"; then
        ENTRY_TYPE=$(tar -tvzf artifact.tar.gz 2>/dev/null | grep " $entry$" | cut -c1)
        case "$ENTRY_TYPE" in
            c|b) fail "Archive contains device file: '$entry'" ;;
        esac
    fi
done < <(tar -tzf artifact.tar.gz 2>/dev/null)
info "Archive contents OK."

# ---- Create release directory ----
RELEASE_DIR="$RELEASES_DIR/$VERSION"
[ -d "$RELEASE_DIR" ] && fail "Release $VERSION already exists. Use a new version number."

info "Creating release directory: $RELEASE_DIR"
# Root-owned: runtime account cannot modify deployed binaries.
install -d -m 0755 -o root -g "$LUMOS_USER" "$RELEASE_DIR"

# ---- Extract artifact (from root-owned safe staging) ----
info "Extracting artifact..."
tar -xzf "$SAFE_STAGING/artifact.tar.gz" \
    -C "$RELEASE_DIR" \
    --no-same-owner \
    --no-same-permissions \
    --no-wildcards \
    2>/dev/null || fail "Artifact extraction failed."

# Root owns the release; lumos group can read/execute; no world access; no write for lumos.
chown -R root:"$LUMOS_USER" "$RELEASE_DIR"
find "$RELEASE_DIR" -type d -exec chmod 0750 {} +
find "$RELEASE_DIR" -type f -exec chmod 0640 {} +
# Binary needs execute bit for the runtime user.
[ -f "$RELEASE_DIR/Lumos.Cloud" ] && chmod 0750 "$RELEASE_DIR/Lumos.Cloud"

# ---- Stop service and record previous release ----
PREVIOUS_LINK=$(readlink -f "$CURRENT_LINK" 2>/dev/null || echo "")

if systemctl is-active --quiet "$SERVICE_NAME" 2>/dev/null; then
    info "Stopping $SERVICE_NAME..."
    systemctl stop "$SERVICE_NAME"
fi

# ---- Activate release (atomic symlink update) ----
info "Activating release $VERSION..."
# ln -Tfn ensures the symlink update is atomic even if CURRENT_LINK already exists.
ln -Tfn "$RELEASE_DIR" "$CURRENT_LINK" \
    || { ln -sfn "$RELEASE_DIR" "$CURRENT_LINK"; }

# ---- Start service ----
info "Starting $SERVICE_NAME..."
systemctl start "$SERVICE_NAME" \
    || { _rollback "$PREVIOUS_LINK"; fail "Service failed to start."; }

# ---- Health and readiness verification ----
INTERNAL_PORT=$(python3 -c "
import json,sys
try:
    d=json.load(open('/etc/lumos/production.json'))
    print(d.get('internalPort',5140))
except Exception:
    print(5140)
" 2>/dev/null || echo "5140")

HEALTH_URL="http://127.0.0.1:${INTERNAL_PORT}/health/live"
READY_URL="http://127.0.0.1:${INTERNAL_PORT}/health/ready"
STATUS_URL="http://127.0.0.1:${INTERNAL_PORT}/health/status"

_rollback() {
    local prev="$1"
    info "Rolling back..."
    systemctl stop "$SERVICE_NAME" 2>/dev/null || true
    if [ -n "$prev" ] && [ -d "$prev" ]; then
        ln -Tfn "$prev" "$CURRENT_LINK" 2>/dev/null || ln -sfn "$prev" "$CURRENT_LINK"
        systemctl start "$SERVICE_NAME" || true
        info "Rollback complete: $(basename "$prev") is active."
    else
        info "No previous release to roll back to — service left stopped."
    fi
}

info "Waiting for service liveness ($HEALTH_URL)..."
MAX_ATTEMPTS=18
for i in $(seq 1 $MAX_ATTEMPTS); do
    CODE=$(curl -sSo /dev/null -w "%{http_code}" --max-time 5 "$HEALTH_URL" 2>/dev/null || echo "000")
    [ "$CODE" = "200" ] && break
    if [ "$i" = "$MAX_ATTEMPTS" ]; then
        _rollback "$PREVIOUS_LINK"
        fail "Liveness check failed after $MAX_ATTEMPTS attempts (last HTTP $CODE)."
    fi
    sleep 5
done
info "Liveness OK."

info "Checking readiness ($READY_URL)..."
for i in $(seq 1 $MAX_ATTEMPTS); do
    CODE=$(curl -sSo /dev/null -w "%{http_code}" --max-time 10 "$READY_URL" 2>/dev/null || echo "000")
    [ "$CODE" = "200" ] && break
    if [ "$i" = "$MAX_ATTEMPTS" ]; then
        _rollback "$PREVIOUS_LINK"
        fail "Readiness check failed after $MAX_ATTEMPTS attempts (last HTTP $CODE)."
    fi
    sleep 5
done
info "Readiness OK."

info "Verifying deployed version ($STATUS_URL)..."
STATUS_BODY=$(curl -sS --max-time 10 "$STATUS_URL" 2>/dev/null || echo "")
if [ -n "$STATUS_BODY" ]; then
    # Extract version field: {"version":"1.0.0",...}
    DEPLOYED_VERSION=$(echo "$STATUS_BODY" | python3 -c "
import json,sys
try:
    d=json.load(sys.stdin)
    print(d.get('version',''))
except Exception:
    print('')
" 2>/dev/null || echo "")
    if [ -n "$DEPLOYED_VERSION" ] && [ "$DEPLOYED_VERSION" != "$VERSION" ]; then
        _rollback "$PREVIOUS_LINK"
        fail "Version mismatch: expected $VERSION, service reports $DEPLOYED_VERSION."
    fi
    [ -n "$DEPLOYED_VERSION" ] && info "Deployed version: $DEPLOYED_VERSION — OK."
fi

# ---- Prune old releases ----
info "Pruning old releases (keeping $KEEP_RELEASES)..."
find "$RELEASES_DIR" -maxdepth 1 -type d -name '[0-9]*.[0-9]*.[0-9]*' | sort -V | \
    head -n "-$KEEP_RELEASES" | while read -r old; do
        [ "$old" = "$RELEASE_DIR" ] && continue
        info "Removing: $old"
        rm -rf "$old"
    done

# ---- Cleanup safe staging (trap will also clean up, but do it explicitly) ----
rm -rf "$SAFE_STAGING"
trap 'flock -u 200' EXIT

info "Deployment complete: LUMOS $VERSION is now active."
