#!/usr/bin/env bash
# LUMOS Deploy Helper — installed at /opt/lumos/deploy-helper.sh
# Owned by root:root, mode 0750. Executable only by the deploy user via a
# narrow sudoers rule: lumos-deploy ALL=(root) NOPASSWD: /opt/lumos/deploy-helper.sh
#
# Invoked by the GitHub Actions deploy job after artifact transfer:
#   sudo /opt/lumos/deploy-helper.sh \
#     --version 1.0.0 \
#     --artifact /tmp/lumos-deploy/lumos-cloud-1.0.0-linux-x64.tar.gz \
#     --checksum /tmp/lumos-deploy/lumos-cloud-1.0.0-linux-x64.tar.gz.sha256 \
#     --public-url http://207.180.224.129:5150
#
# Security model:
#   - Runs as root (via sudo); lumos-deploy user has no other root access.
#   - Artifact path is restricted to STAGING_DIR allowlist; symlinks are rejected.
#   - Artifact is copied to a root-owned staging area before checksum verification
#     (prevents TOCTOU manipulation between transfer and verification).
#   - Checksum file is rewritten to reference the exact staged filename before
#     sha256sum --check runs (original filename may differ from staged name).
#   - Archive entries are inspected in a single tar -tv pass; symlinks (l),
#     hardlinks (h), device files (c/b), and FIFOs (p) are all rejected.
#   - Release directories are owned root:lumos (not writable by the runtime account).
#   - Deployment lock uses a stable /run/lumos/deploy.lock inode; not deleted on exit.
#   - Docker nginx container (lumos-nginx) is NOT restarted from this script (nginx config is static).
#   - Rollback activates the previous release on health/db/version/public-endpoint failure.
#   - Owner token is read from /etc/lumos/cloud.env (root-readable) for authenticated
#     health endpoints; deployment fails if the token is unavailable.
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
PUBLIC_URL=""
SAFE_STAGING=""    # initialized before first EXIT trap
PREV_DEPLOY_VERSION=""  # saved before production.json is updated; used by rollback

while [ $# -gt 0 ]; do
    case "$1" in
        --version)    VERSION="$2";     shift 2 ;;
        --artifact)   ARTIFACT="$2";    shift 2 ;;
        --checksum)   CHECKSUM_FILE="$2"; shift 2 ;;
        --public-url) PUBLIC_URL="$2";  shift 2 ;;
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
# Use realpath --no-symlinks to get the logical path without following symlinks.
ARTIFACT_REAL=$(realpath --no-symlinks "$ARTIFACT" 2>/dev/null) \
    || fail "Cannot resolve artifact path: $ARTIFACT"
CHECKSUM_REAL=$(realpath --no-symlinks "$CHECKSUM_FILE" 2>/dev/null) \
    || fail "Cannot resolve checksum path: $CHECKSUM_FILE"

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

# Single EXIT trap: unlock the deployment lock and conditionally clean safe staging.
# SAFE_STAGING is initialized to "" above; the guard prevents rm -rf on empty string.
trap '
    flock -u 200
    [ -n "$SAFE_STAGING" ] && rm -rf "$SAFE_STAGING"
' EXIT

echo "LUMOS Deploy Helper — version=$VERSION — $(date -u '+%Y-%m-%dT%H:%M:%SZ')"

# ---- Copy artifact to root-owned staging (TOCTOU protection) ----
# The lumos-deploy user owns /tmp/lumos-deploy; a malicious user could replace files
# between our path check and our read. Copying to a root-owned, 0700 directory before
# verification closes the window.
SAFE_STAGING=$(mktemp -d "$SAFE_STAGING_BASE/deploy-staging-XXXXXXXX")
chmod 700 "$SAFE_STAGING"

ARTIFACT_BASENAME=$(basename "$ARTIFACT")

info "Copying artifact to root-owned staging area..."
install -m 600 "$ARTIFACT" "$SAFE_STAGING/$ARTIFACT_BASENAME"
# Rewrite the checksum line so sha256sum --check finds the exact staged filename.
# The source checksum may contain a different relative or absolute path in field 2.
awk -v name="$ARTIFACT_BASENAME" '{print $1 "  " name}' "$CHECKSUM_FILE" \
    > "$SAFE_STAGING/$ARTIFACT_BASENAME.sha256"

# ---- Preflight checks ----
info "Checking disk space..."
AVAILABLE_KB=$(df -k "$RELEASES_DIR" | awk 'NR==2 {print $4}')
[ "$AVAILABLE_KB" -lt 524288 ] \
    && fail "Insufficient disk space: ${AVAILABLE_KB}KB available, need 512MB."

info "Verifying artifact checksum..."
cd "$SAFE_STAGING"
sha256sum --check --strict "$ARTIFACT_BASENAME.sha256" \
    || fail "Checksum verification failed — artifact may be corrupted or tampered."
info "Checksum OK."

# ---- Inspect archive for unsafe entries (single pass) ----
# tar -tv verbose format: type_char+perms uid/gid size date(YYYY-MM-DD) time(HH:MM) name...
# type_char: - regular, d directory, l symlink, h hardlink, c char-device, b block-device, p FIFO
info "Inspecting archive contents..."
INSPECT_FAIL=0
while IFS= read -r line; do
    type_char="${line:0:1}"
    # Fields 1-5 are perms, uid/gid, size, date, time; field 6+ is the entry name.
    entry=$(echo "$line" | awk '{for(i=6;i<=NF;i++) printf "%s%s",$i,(i<NF?" ":"")}')
    # Strip " -> target" (symlink) and " link to target" (hardlink) for path inspection.
    entry_path="${entry%% -> *}"
    entry_path="${entry_path%% link to *}"

    case "$type_char" in
        l) echo "[FAIL] Archive contains symbolic link: $entry";      INSPECT_FAIL=1 ;;
        h) echo "[FAIL] Archive contains hard link: $entry";          INSPECT_FAIL=1 ;;
        c|b) echo "[FAIL] Archive contains device file: $entry_path"; INSPECT_FAIL=1 ;;
        p) echo "[FAIL] Archive contains FIFO/pipe: $entry_path";     INSPECT_FAIL=1 ;;
    esac

    case "$entry_path" in
        /*)       echo "[FAIL] Archive contains absolute path: '$entry_path'";     INSPECT_FAIL=1 ;;
        ../*|*/../*) echo "[FAIL] Archive contains path traversal: '$entry_path'"; INSPECT_FAIL=1 ;;
    esac
done < <(tar -tvzf "$ARTIFACT_BASENAME" 2>/dev/null)
[ "$INSPECT_FAIL" -eq 1 ] && fail "Archive contains unsafe entries — aborting."
info "Archive contents OK."

# ---- Create release directory ----
RELEASE_DIR="$RELEASES_DIR/$VERSION"
[ -d "$RELEASE_DIR" ] && fail "Release $VERSION already exists. Use a new version number."

info "Creating release directory: $RELEASE_DIR"
# Root-owned: runtime account cannot modify deployed binaries.
install -d -m 0755 -o root -g "$LUMOS_USER" "$RELEASE_DIR"

# ---- Extract artifact (from root-owned safe staging) ----
info "Extracting artifact..."
tar -xzf "$SAFE_STAGING/$ARTIFACT_BASENAME" \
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

# ---- Create un-fingerprinted dotnet.js alias ----
# blazor.webassembly.{fingerprint}.js dynamically imports './dotnet.js' (without fingerprint).
# The publish pipeline only produces dotnet.{fingerprint}.js; without this alias the WASM
# platform fails to start with "Failed to fetch dynamically imported module: dotnet.js".
FW_DIR="$RELEASE_DIR/wwwroot/_framework"
if [ -d "$FW_DIR" ]; then
    DOTNET_FP=$(find "$FW_DIR" -maxdepth 1 -name 'dotnet.*.js' ! -name '*.br' ! -name '*.gz' \
        | grep -v native | grep -v runtime | sort | head -1)
    if [ -n "$DOTNET_FP" ]; then
        cp "$DOTNET_FP"       "$FW_DIR/dotnet.js"
        cp "${DOTNET_FP}.br"  "$FW_DIR/dotnet.js.br"  2>/dev/null || true
        cp "${DOTNET_FP}.gz"  "$FW_DIR/dotnet.js.gz"  2>/dev/null || true
        info "Created dotnet.js alias from $(basename "$DOTNET_FP")"
    else
        info "Warning: could not find dotnet.{fingerprint}.js to alias"
    fi
fi

# ---- Write a systemd drop-in with the real release-specific paths ----
# The service unit uses /opt/lumos/current (a symlink) for config paths. BrowserCredentials.LoadFile
# rejects paths that pass through a symlink ancestor, so LUMOS_MOBILE_WWW_ROOT must reference the
# real release directory (not the symlink). A drop-in overrides just this variable per deployment.
DROPIN_DIR="/etc/systemd/system/${SERVICE_NAME}.service.d"
mkdir -p "$DROPIN_DIR"
cat > "$DROPIN_DIR/release-paths.conf" << EOF
[Service]
# Real path to this release's wwwroot (avoids symlink-rejection in BrowserCredentials.LoadFile).
Environment="LUMOS_MOBILE_WWW_ROOT=$RELEASE_DIR/wwwroot"
EOF
chmod 0644 "$DROPIN_DIR/release-paths.conf"
info "Wrote systemd drop-in: LUMOS_MOBILE_WWW_ROOT=$RELEASE_DIR/wwwroot"

# ---- Update production.json deploymentVersion ----
# The Cloud binary reads its version label from production.json; the health/status endpoint
# returns this value and deploy-helper verifies it matches $VERSION. Without this update
# the version check always sees the previous release's version and triggers an unwanted rollback.
PRODUCTION_JSON="/etc/lumos/production.json"
if [ -f "$PRODUCTION_JSON" ]; then
    PREV_DEPLOY_VERSION=$(python3 -c "
import json,sys
try:
    print(json.load(open('$PRODUCTION_JSON')).get('deploymentVersion',''))
except Exception:
    print('')
" 2>/dev/null || echo "")
    python3 -c "
import json
path='$PRODUCTION_JSON'
with open(path,'r') as f: config=json.load(f)
config['deploymentVersion']='$VERSION'
with open(path,'w') as f: json.dump(config,f,indent=2)
" || fail "Failed to update deploymentVersion in $PRODUCTION_JSON."
    info "Updated production.json deploymentVersion: $PREV_DEPLOY_VERSION -> $VERSION"
fi

# ---- Stop service and record previous release ----
# Use [ -L ] to check whether the symlink EXISTS before calling readlink.
# readlink -f on a non-existent path returns the path itself (exit 0 on GNU coreutils),
# which would cause the rollback function to try ln -sfn current → current (circular).
if [ -L "$CURRENT_LINK" ]; then
    PREVIOUS_LINK=$(readlink -f "$CURRENT_LINK" 2>/dev/null || echo "")
else
    PREVIOUS_LINK=""
fi

if systemctl is-active --quiet "$SERVICE_NAME" 2>/dev/null; then
    info "Stopping $SERVICE_NAME..."
    systemctl stop "$SERVICE_NAME"
fi

# ---- Define rollback BEFORE first possible invocation ----
_rollback() {
    local prev="$1"
    info "Rolling back..."
    systemctl stop "$SERVICE_NAME" 2>/dev/null || true
    if [ -n "$prev" ] && [ -d "$prev" ]; then
        # Restore production.json deploymentVersion to the pre-deployment value.
        if [ -n "$PREV_DEPLOY_VERSION" ] && [ -f "$PRODUCTION_JSON" ]; then
            python3 -c "
import json
path='$PRODUCTION_JSON'
with open(path,'r') as f: config=json.load(f)
config['deploymentVersion']='$PREV_DEPLOY_VERSION'
with open(path,'w') as f: json.dump(config,f,indent=2)
" 2>/dev/null || true
            info "Restored production.json deploymentVersion to $PREV_DEPLOY_VERSION."
        fi
        ln -sfn "$prev" "$CURRENT_LINK"
        systemctl start "$SERVICE_NAME" || true
        info "Rollback complete: $(basename "$prev") is active."
    else
        info "No previous release to roll back to — service left stopped."
    fi
}

# ---- Activate release (atomic symlink update) ----
info "Activating release $VERSION..."
# ln -sfn: -s=symlink -f=remove-existing -n=no-dereference (treats dest as normal file).
# GNU ln also supports -T (treat dest as normal file always), but it is not portable;
# -sfn achieves the same atomic-swap semantics and works on all Linux distributions.
ln -sfn "$RELEASE_DIR" "$CURRENT_LINK"

# ---- Reload systemd (pick up drop-in changes) and start service ----
systemctl daemon-reload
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
DB_URL="http://127.0.0.1:${INTERNAL_PORT}/health/db"
STATUS_URL="http://127.0.0.1:${INTERNAL_PORT}/health/status"

# Read owner token from cloud.env (deploy-helper runs as root; this file is root-readable).
# Required for authenticated endpoints (/health/db, /health/status).
OWNER_TOKEN=""
if [ -f /etc/lumos/cloud.env ]; then
    OWNER_TOKEN=$(grep '^LUMOS_OWNER_TOKEN=' /etc/lumos/cloud.env 2>/dev/null \
        | head -1 | cut -d= -f2-)
    # Strip surrounding single or double quotes (systemd EnvironmentFile allows both).
    OWNER_TOKEN="${OWNER_TOKEN#\"}"
    OWNER_TOKEN="${OWNER_TOKEN%\"}"
    OWNER_TOKEN="${OWNER_TOKEN#\'}"
    OWNER_TOKEN="${OWNER_TOKEN%\'}"
fi
if [ -z "$OWNER_TOKEN" ]; then
    _rollback "$PREVIOUS_LINK"
    fail "Cannot read LUMOS_OWNER_TOKEN from /etc/lumos/cloud.env — required for health verification."
fi

AUTH_HEADER=(-H "Authorization: Bearer $OWNER_TOKEN")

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

# ---- Database health check (explicit — not implied by /health/ready) ----
info "Checking database readiness ($DB_URL)..."
DB_CODE=$(curl -sSo /dev/null -w "%{http_code}" --max-time 10 \
    "${AUTH_HEADER[@]}" "$DB_URL" 2>/dev/null || echo "000")
if [ "$DB_CODE" != "200" ]; then
    _rollback "$PREVIOUS_LINK"
    fail "Database health check failed (HTTP $DB_CODE)."
fi
info "Database OK."

# ---- Version verification — never silently skip ----
info "Verifying deployed version ($STATUS_URL)..."
STATUS_BODY=$(curl -sS --max-time 10 \
    "${AUTH_HEADER[@]}" "$STATUS_URL" 2>/dev/null || echo "")
if [ -z "$STATUS_BODY" ]; then
    _rollback "$PREVIOUS_LINK"
    fail "Version verification failed — status endpoint returned empty response (HTTP error or unreachable)."
fi
DEPLOYED_VERSION=$(echo "$STATUS_BODY" | python3 -c "
import json,sys
try:
    d=json.load(sys.stdin)
    print(d.get('version',''))
except Exception:
    print('')
" 2>/dev/null || echo "")
if [ -z "$DEPLOYED_VERSION" ]; then
    _rollback "$PREVIOUS_LINK"
    fail "Version verification failed — could not parse version from status response."
fi
if [ "$DEPLOYED_VERSION" != "$VERSION" ]; then
    _rollback "$PREVIOUS_LINK"
    fail "Version mismatch: expected $VERSION, service reports $DEPLOYED_VERSION."
fi
info "Deployed version: $DEPLOYED_VERSION — OK."

# ---- Public endpoint check with rollback ----
# Prefer --public-url parameter; fall back to publicOrigin from production.json.
# Works for both HTTP and HTTPS public origins.
EFFECTIVE_PUBLIC_URL="$PUBLIC_URL"
if [ -z "$EFFECTIVE_PUBLIC_URL" ] && [ -f /etc/lumos/production.json ]; then
    EFFECTIVE_PUBLIC_URL=$(python3 -c "
import json,sys
try:
    d=json.load(open('/etc/lumos/production.json'))
    print(d.get('publicOrigin',''))
except Exception:
    print('')
" 2>/dev/null || echo "")
fi

if [ -n "$EFFECTIVE_PUBLIC_URL" ]; then
    info "Verifying public endpoint ($EFFECTIVE_PUBLIC_URL/health/live)..."
    ENDPOINT_CODE=$(curl -sSo /dev/null -w "%{http_code}" --max-time 20 \
        "$EFFECTIVE_PUBLIC_URL/health/live" 2>/dev/null || echo "000")
    if [ "$ENDPOINT_CODE" != "200" ]; then
        _rollback "$PREVIOUS_LINK"
        fail "Public endpoint health check failed (HTTP $ENDPOINT_CODE at $EFFECTIVE_PUBLIC_URL/health/live)."
    fi
    info "Public endpoint OK."
else
    info "No publicOrigin configured — skipping public endpoint check."
fi

# ---- Prune old releases ----
info "Pruning old releases (keeping $KEEP_RELEASES)..."
find "$RELEASES_DIR" -maxdepth 1 -type d -name '[0-9]*.[0-9]*.[0-9]*' | sort -V | \
    head -n "-$KEEP_RELEASES" | while read -r old; do
        [ "$old" = "$RELEASE_DIR" ] && continue
        info "Removing: $old"
        rm -rf "$old"
    done

info "Deployment complete: LUMOS $VERSION is now active."
# EXIT trap handles: flock -u 200 and rm -rf "$SAFE_STAGING".
