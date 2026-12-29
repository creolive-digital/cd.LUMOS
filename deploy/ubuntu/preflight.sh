#!/usr/bin/env bash
# LUMOS Deployment Preflight Check
# Validates that the host is ready to deploy LUMOS Cloud.
# Run before deploy.sh to identify blocking issues.
# Usage: bash preflight.sh --env-file /etc/lumos/cloud.env
set -euo pipefail

LUMOS_PORT="${LUMOS_PORT:-5140}"
LUMOS_USER="${LUMOS_USER:-lumos}"
REQUIRED_DOTNET_MAJOR="10"
ERRORS=0
WARNINGS=0

fail()    { echo "[FAIL]    $1"; ERRORS=$((ERRORS + 1)); }
warn()    { echo "[WARN]    $1"; WARNINGS=$((WARNINGS + 1)); }
ok()      { echo "[OK]      $1"; }
info()    { echo "[INFO]    $1"; }

echo "LUMOS Deployment Preflight — $(date -u '+%Y-%m-%dT%H:%M:%SZ')"
echo "======================================================="

# ---- .NET Runtime ----
if command -v dotnet &>/dev/null; then
    DOTNET_VER=$(dotnet --version 2>/dev/null || echo "unknown")
    MAJOR="${DOTNET_VER%%.*}"
    if [ "$MAJOR" -ge "$REQUIRED_DOTNET_MAJOR" ] 2>/dev/null; then
        ok ".NET runtime $DOTNET_VER found"
    else
        warn ".NET $DOTNET_VER found; .NET $REQUIRED_DOTNET_MAJOR+ recommended"
    fi
else
    fail ".NET runtime not found. Install .NET $REQUIRED_DOTNET_MAJOR before deploying."
fi

# ---- Service user ----
if id "$LUMOS_USER" &>/dev/null; then
    ok "Service user '$LUMOS_USER' exists"
else
    fail "Service user '$LUMOS_USER' not found. Run: prepare-host.sh"
fi

# ---- Directories ----
for DIR in /opt/lumos /etc/lumos /var/lib/lumos /var/log/lumos; do
    if [ -d "$DIR" ]; then
        ok "Directory $DIR exists"
    else
        fail "Directory $DIR missing. Run: prepare-host.sh"
    fi
done

# ---- Port availability ----
if ss -tlnp 2>/dev/null | grep -q ":$LUMOS_PORT "; then
    fail "Port $LUMOS_PORT is already in use. Check for running LUMOS or conflicting service."
else
    ok "Port $LUMOS_PORT is available"
fi

# ---- Nginx ----
if command -v nginx &>/dev/null; then
    if nginx -t 2>/dev/null; then
        ok "Nginx configuration valid"
    else
        warn "Nginx configuration has errors (run: nginx -t)"
    fi
else
    fail "Nginx not found. Install nginx before deploying."
fi

# ---- Env file ----
if [ -f "/etc/lumos/cloud.env" ]; then
    ok "/etc/lumos/cloud.env found"
    # Check required keys (values are never printed).
    for KEY in LUMOS_OWNER_TOKEN LUMOS_DEVICE_TOKENS; do
        if grep -q "^${KEY}=" /etc/lumos/cloud.env 2>/dev/null; then
            ok "  $KEY present"
        else
            warn "  $KEY not found in /etc/lumos/cloud.env"
        fi
    done
else
    fail "/etc/lumos/cloud.env not found. Create it before deploying."
fi

# ---- Persistence config ----
if [ -f "/etc/lumos/persistence.json" ]; then
    ok "/etc/lumos/persistence.json found"
else
    warn "/etc/lumos/persistence.json not found. Create before first deploy if using SQL Server."
fi

# ---- Production config ----
if [ -f "/etc/lumos/production.json" ]; then
    ok "/etc/lumos/production.json found"
else
    warn "/etc/lumos/production.json not found. Required for Production deploy mode."
fi

echo ""
echo "======================================================="
echo "Preflight complete: $ERRORS error(s), $WARNINGS warning(s)"
if [ "$ERRORS" -gt 0 ]; then
    echo "RESULT: BLOCKED — fix errors before deploying."
    exit 1
else
    echo "RESULT: OK — ready to deploy."
    exit 0
fi
