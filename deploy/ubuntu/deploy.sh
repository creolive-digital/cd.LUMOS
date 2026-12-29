#!/usr/bin/env bash
# LUMOS Cloud Deployment Script
# Deploys a versioned release to /opt/lumos/releases/<version>/ and activates it.
# REQUIRES explicit owner authorization before running on the production VPS.
# Usage: bash deploy.sh --version <version> --artifact /path/to/lumos-cloud.tar.gz [--dry-run]
set -euo pipefail

LUMOS_USER="lumos"
RELEASES_DIR="/opt/lumos/releases"
CURRENT_LINK="/opt/lumos/current"
SERVICE_NAME="lumos-cloud"
VERSION=""
ARTIFACT=""
DRY_RUN=0

# Parse arguments
while [ $# -gt 0 ]; do
    case "$1" in
        --version) VERSION="$2"; shift 2 ;;
        --artifact) ARTIFACT="$2"; shift 2 ;;
        --dry-run) DRY_RUN=1; shift ;;
        *) echo "Unknown argument: $1"; exit 1 ;;
    esac
done

[ -z "$VERSION" ] && { echo "ERROR: --version is required."; exit 1; }
[ -z "$ARTIFACT" ] && { echo "ERROR: --artifact is required."; exit 1; }
[ -f "$ARTIFACT" ] || { echo "ERROR: Artifact not found: $ARTIFACT"; exit 1; }

run() { [ "$DRY_RUN" -eq 1 ] && echo "[DRY-RUN] $*" || "$@"; }
info() { echo "[INFO] $1"; }
fail() { echo "[FAIL] $1"; exit 1; }

echo "LUMOS Deployment — version=$VERSION — $(date -u '+%Y-%m-%dT%H:%M:%SZ')"
[ "$DRY_RUN" -eq 1 ] && echo "(DRY RUN — no changes will be made)"

RELEASE_DIR="$RELEASES_DIR/$VERSION"

# ---- Preflight ----
info "Running preflight checks..."
bash "$(dirname "$0")/preflight.sh" || fail "Preflight failed. Fix errors before deploying."

# ---- Create release directory ----
[ -d "$RELEASE_DIR" ] && fail "Release $VERSION already exists. Use a new version number."
run install -d -m 0755 "$RELEASE_DIR"

# ---- Extract artifact ----
info "Extracting artifact to $RELEASE_DIR..."
run tar -xzf "$ARTIFACT" -C "$RELEASE_DIR"
run chown -R "$LUMOS_USER:$LUMOS_USER" "$RELEASE_DIR"
run chmod -R o-rwx "$RELEASE_DIR"

# ---- Stop service ----
if systemctl is-active --quiet "$SERVICE_NAME" 2>/dev/null; then
    info "Stopping $SERVICE_NAME..."
    run systemctl stop "$SERVICE_NAME"
fi

# ---- Activate release ----
info "Activating release $VERSION..."
run ln -sfn "$RELEASE_DIR" "$CURRENT_LINK"

# ---- Start service ----
info "Starting $SERVICE_NAME..."
run systemctl daemon-reload
run systemctl start "$SERVICE_NAME"
run systemctl enable "$SERVICE_NAME"

# ---- Health check ----
info "Waiting for readiness..."
sleep 3
bash "$(dirname "$0")/health-check.sh" || {
    echo "[WARN] Health check failed after deploy. Consider rollback."
    exit 2
}

echo ""
echo "Deployment of $VERSION complete."
