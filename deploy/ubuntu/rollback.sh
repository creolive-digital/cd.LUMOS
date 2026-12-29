#!/usr/bin/env bash
# LUMOS Rollback Script
# Reverts to the previous activated release.
# NOTE: Database schema rollback must be performed separately by a DBA.
#       Always verify database compatibility before rolling back application code.
# Usage: bash rollback.sh [--dry-run]
set -euo pipefail

RELEASES_DIR="/opt/lumos/releases"
CURRENT_LINK="/opt/lumos/current"
SERVICE_NAME="lumos-cloud"
DRY_RUN=0

for arg in "$@"; do [ "$arg" = "--dry-run" ] && DRY_RUN=1; done
run() { [ "$DRY_RUN" -eq 1 ] && echo "[DRY-RUN] $*" || "$@"; }
info() { echo "[INFO] $1"; }
fail() { echo "[FAIL] $1"; exit 1; }

echo "LUMOS Rollback — $(date -u '+%Y-%m-%dT%H:%M:%SZ')"
[ "$DRY_RUN" -eq 1 ] && echo "(DRY RUN — no changes will be made)"

# ---- Determine current and previous versions ----
CURRENT=$(readlink -f "$CURRENT_LINK" 2>/dev/null || echo "")
[ -z "$CURRENT" ] && fail "No current release active ($CURRENT_LINK not set)."

CURRENT_VERSION=$(basename "$CURRENT")
info "Current version: $CURRENT_VERSION"

# Find all sorted versions; select the previous one.
mapfile -t VERSIONS < <(ls -d "$RELEASES_DIR"/*/  2>/dev/null | sort -V | sed 's|/$||' | xargs -I{} basename {})
PREV_VERSION=""
for i in "${!VERSIONS[@]}"; do
    if [ "${VERSIONS[$i]}" = "$CURRENT_VERSION" ] && [ "$i" -gt 0 ]; then
        PREV_VERSION="${VERSIONS[$((i-1))]}"
        break
    fi
done

[ -z "$PREV_VERSION" ] && fail "No previous release found. Cannot rollback."
PREV_DIR="$RELEASES_DIR/$PREV_VERSION"
[ -d "$PREV_DIR" ] || fail "Previous release directory not found: $PREV_DIR"

echo ""
echo "WARNING: Rolling back to version $PREV_VERSION."
echo "         Database schema rollback must be coordinated separately."
echo "         If the new version added migrations, the old code may not be compatible."
echo ""
read -rp "Confirm rollback to $PREV_VERSION? [yes/NO]: " CONFIRM
[ "$CONFIRM" = "yes" ] || { echo "Rollback cancelled."; exit 0; }

# ---- Stop service ----
if systemctl is-active --quiet "$SERVICE_NAME" 2>/dev/null; then
    info "Stopping $SERVICE_NAME..."
    run systemctl stop "$SERVICE_NAME"
fi

# ---- Activate previous release ----
info "Activating release $PREV_VERSION..."
run ln -sfn "$PREV_DIR" "$CURRENT_LINK"

# ---- Start service ----
info "Starting $SERVICE_NAME with $PREV_VERSION..."
run systemctl daemon-reload
run systemctl start "$SERVICE_NAME"

sleep 3
bash "$(dirname "$0")/health-check.sh" || {
    echo "[WARN] Health check failed after rollback."
    exit 2
}

echo ""
echo "Rollback to $PREV_VERSION complete."
