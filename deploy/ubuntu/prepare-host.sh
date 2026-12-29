#!/usr/bin/env bash
# LUMOS Host Preparation
# Creates required users, directories and permissions for LUMOS deployment.
# MUST be run as root or with sudo before the first deploy.
# DRY RUN: bash prepare-host.sh --dry-run
set -euo pipefail

LUMOS_USER="lumos"
DRY_RUN=0
for arg in "$@"; do [ "$arg" = "--dry-run" ] && DRY_RUN=1; done

run() {
    if [ "$DRY_RUN" -eq 1 ]; then echo "[DRY-RUN] $*"; else "$@"; fi
}

echo "LUMOS Host Preparation — $(date -u '+%Y-%m-%dT%H:%M:%SZ')"
[ "$DRY_RUN" -eq 1 ] && echo "(DRY RUN — no changes will be made)"

# ---- Service user ----
if id "$LUMOS_USER" &>/dev/null; then
    echo "User '$LUMOS_USER' already exists."
else
    run useradd --system --no-create-home --shell /usr/sbin/nologin \
        --comment "LUMOS Cloud service account" "$LUMOS_USER"
    echo "Created service user '$LUMOS_USER'."
fi

# ---- Directories ----
run install -d -m 0755 /opt/lumos /opt/lumos/releases
run install -d -m 0750 -o "$LUMOS_USER" -g "$LUMOS_USER" /var/lib/lumos
run install -d -m 0750 -o "$LUMOS_USER" -g "$LUMOS_USER" /var/log/lumos

# /etc/lumos: readable by lumos; group-restricted; no world access.
run install -d -m 0750 /etc/lumos
run chown "root:$LUMOS_USER" /etc/lumos

echo ""
echo "Host preparation complete."
echo ""
echo "Next steps:"
echo "  1. Install .NET runtime if not already present."
echo "  2. Create /etc/lumos/cloud.env with required env vars (see docs/PRODUCTION_CONFIGURATION.md)."
echo "  3. Create /etc/lumos/production.json (see deploy/ubuntu/config/production.example.json)."
echo "  4. Run: preflight.sh"
echo "  5. Run: deploy.sh --version <version>"
