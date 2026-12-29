#!/usr/bin/env bash
# LUMOS Bootstrap — One-Time Initial Server Provisioning
#
# Run ONCE on a fresh Ubuntu VPS to provision all LUMOS infrastructure.
# DO NOT run again on an already-provisioned server — use deploy.sh for releases.
#
# What this script does (one-time only):
#   1. Validates prerequisites (Nginx, Docker with SQL Server, .NET runtime)
#   2. Creates lumos service account and directory structure
#   3. Allocates the public port (default: 5150) and internal Kestrel port (5140)
#   4. Opens the selected public port in the host firewall
#   5. Configures Nginx for LUMOS (from template → /etc/nginx/sites-available/lumos)
#   6. Verifies TLS configuration (requires Certbot cert or sslip.io cert obtained first)
#   7. Provisions the LUMOS SQL Server database and runtime account
#   8. Installs the systemd service from template
#   9. Installs the deploy-helper.sh with restricted permissions
#  10. Creates and registers the SSH deploy key
#  11. Writes protected deployment state to /etc/lumos/deploy-state.json
#
# NEVER re-run on an already-provisioned server. Each step is guarded against repetition.
#
# Usage: sudo bash bootstrap.sh [--public-port 5150] [--internal-port 5140] [--dry-run]
#        sudo bash bootstrap.sh --public-port 5155 --hostname 207-180-224-129.sslip.io
set -euo pipefail

# --- Defaults ---
PUBLIC_PORT=5150
INTERNAL_PORT=5140
HOSTNAME_FQDN=""
LUMOS_USER="lumos"
DEPLOY_USER="lumos-deploy"
RELEASES_DIR="/opt/lumos/releases"
CURRENT_LINK="/opt/lumos/current"
CONFIG_DIR="/etc/lumos"
DATA_DIR="/var/lib/lumos"
BACKUP_DIR="/var/lib/lumos/backups"
LOG_DIR="/var/log/lumos"
DEPLOY_HELPER="/opt/lumos/deploy-helper.sh"
STATE_FILE="/etc/lumos/deploy-state.json"
SERVICE_TEMPLATE="$(dirname "$0")/systemd/lumos-cloud.service.template"
NGINX_TEMPLATE="$(dirname "$0")/nginx/lumos.conf.template"
DRY_RUN=0

while [ $# -gt 0 ]; do
    case "$1" in
        --public-port)   PUBLIC_PORT="$2"; shift 2 ;;
        --internal-port) INTERNAL_PORT="$2"; shift 2 ;;
        --hostname)      HOSTNAME_FQDN="$2"; shift 2 ;;
        --dry-run)       DRY_RUN=1; shift ;;
        *) echo "Unknown argument: $1"; exit 1 ;;
    esac
done

run()  { [ "$DRY_RUN" -eq 1 ] && echo "[DRY] $*" || "$@"; }
info() { echo "[INFO] $1"; }
warn() { echo "[WARN] $1"; }
fail() { echo "[FAIL] $1"; exit 1; }

[ "$(id -u)" -ne 0 ] && fail "Bootstrap must run as root (sudo bash bootstrap.sh)."

echo ""
echo "============================================================"
echo "  LUMOS Bootstrap — One-Time Initial VPS Provisioning"
echo "============================================================"
echo ""
echo "  Public port  : $PUBLIC_PORT"
echo "  Internal port: $INTERNAL_PORT"
echo "  Service user : $LUMOS_USER"
echo "  Deploy user  : $DEPLOY_USER"
[ "$DRY_RUN" -eq 1 ] && echo "  DRY RUN: no changes will be made"
echo ""

# ---- Guard: prevent re-provisioning ----
if [ -f "$STATE_FILE" ]; then
    fail "LUMOS is already provisioned (found $STATE_FILE). Use deploy.sh for new releases."
fi

# ---- 1. Validate prerequisites ----
info "Checking prerequisites..."
command -v nginx &>/dev/null || fail "Nginx not found. Install with: apt-get install nginx"
command -v docker &>/dev/null || fail "Docker not found. See https://docs.docker.com/engine/install/"

# Check SQL Server container is running
SS_RUNNING=$(docker ps --format "{{.Names}}" 2>/dev/null | xargs -I{} docker inspect --format "{{.Name}} {{range .NetworkSettings.Ports}}{{range .}}{{.HostPort}} {{end}}{{end}}" {} 2>/dev/null | grep "1433" | head -1 || echo "")
[ -z "$SS_RUNNING" ] && fail "No running SQL Server container with port 1433 found. Start the container first."
info "SQL Server container detected."

# Check port availability
if ss -tlnp 2>/dev/null | awk '{print $4}' | grep -qoP ":\K${PUBLIC_PORT}$"; then
    fail "Public port $PUBLIC_PORT is already in use. Choose a different port with --public-port."
fi
if ss -tlnp 2>/dev/null | awk '{print $4}' | grep -qoP ":\K${INTERNAL_PORT}$"; then
    fail "Internal port $INTERNAL_PORT is already in use. Choose a different port with --internal-port."
fi
info "Ports $PUBLIC_PORT (public) and $INTERNAL_PORT (internal) are available."

# ---- 2. Create service account and directories ----
info "Creating lumos service account..."
if ! id "$LUMOS_USER" &>/dev/null; then
    run useradd --system --shell /bin/false --home-dir /opt/lumos \
        --comment "LUMOS Cloud Service" "$LUMOS_USER"
    info "Created user: $LUMOS_USER"
else
    info "User $LUMOS_USER already exists."
fi

info "Creating deploy account..."
if ! id "$DEPLOY_USER" &>/dev/null; then
    run useradd --system --shell /bin/bash --home-dir "/home/$DEPLOY_USER" \
        --create-home --comment "LUMOS Deploy CI" "$DEPLOY_USER"
    info "Created user: $DEPLOY_USER"
else
    info "User $DEPLOY_USER already exists."
fi

info "Creating directories..."
run install -d -m 0755 -o root -g root "$RELEASES_DIR"
run install -d -m 0755 -o root -g root "/opt/lumos"
run install -d -m 0750 -o root -g "$LUMOS_USER" "$CONFIG_DIR"
run install -d -m 0750 -o "$LUMOS_USER" -g "$LUMOS_USER" "$DATA_DIR"
run install -d -m 0750 -o "$LUMOS_USER" -g "$LUMOS_USER" "$BACKUP_DIR"
run install -d -m 0750 -o "$LUMOS_USER" -g "$LUMOS_USER" "$LOG_DIR"
run install -d -m 0750 -o root -g "$LUMOS_USER" "/tmp/lumos-deploy"

# ---- 3. Firewall: open public port ----
info "Opening public port $PUBLIC_PORT in firewall..."
if command -v ufw &>/dev/null; then
    if ufw status | grep -q "^Status: active"; then
        run ufw allow "$PUBLIC_PORT/tcp" comment "LUMOS public application port"
        info "ufw: allowed $PUBLIC_PORT/tcp"
    else
        warn "ufw is installed but not active. Manual firewall configuration may be needed."
    fi
elif command -v firewall-cmd &>/dev/null; then
    run firewall-cmd --permanent --add-port="${PUBLIC_PORT}/tcp" --zone=public
    run firewall-cmd --reload
    info "firewalld: allowed $PUBLIC_PORT/tcp"
else
    warn "No recognized firewall. Add port $PUBLIC_PORT manually."
fi
warn "IMPORTANT: Also check the Contabo VPS network firewall in the customer portal."
warn "Port $PUBLIC_PORT must be allowed there for external HTTPS access."
warn "Internal port $INTERNAL_PORT must NOT be opened — it's loopback-only."

# ---- 4. TLS check ----
info "Checking TLS configuration..."
if [ -n "$HOSTNAME_FQDN" ]; then
    CERT_PATH="/etc/letsencrypt/live/$HOSTNAME_FQDN/fullchain.pem"
    KEY_PATH="/etc/letsencrypt/live/$HOSTNAME_FQDN/privkey.pem"
    if [ -f "$CERT_PATH" ]; then
        info "TLS certificate found: $CERT_PATH"
        PUBLIC_ORIGIN="https://${HOSTNAME_FQDN}:${PUBLIC_PORT}"
    else
        warn "TLS certificate not found at $CERT_PATH."
        warn "Obtain a certificate first with:"
        warn "  certbot certonly --nginx -d $HOSTNAME_FQDN"
        warn "Then re-run bootstrap with --hostname $HOSTNAME_FQDN"
        warn "Continuing without TLS verification..."
        PUBLIC_ORIGIN="https://${HOSTNAME_FQDN}:${PUBLIC_PORT}"
    fi
else
    warn "No --hostname provided. Using IP-based access (no TLS configured here)."
    warn "For IP-based HTTPS, run Certbot manually against an sslip.io hostname."
    PUBLIC_ORIGIN=""
fi

# ---- 5. Install Nginx LUMOS site ----
info "Installing Nginx LUMOS site configuration..."
NGINX_CONF="/etc/nginx/sites-available/lumos"
if [ -f "$NGINX_CONF" ]; then
    warn "Nginx config already exists: $NGINX_CONF — not overwriting."
else
    if [ -f "$NGINX_TEMPLATE" ]; then
        # Substitute placeholders; keep sensitive values out of this script
        PLACEHOLDER_DOMAIN="${HOSTNAME_FQDN:-PLACEHOLDER_DOMAIN}"
        run sed \
            -e "s|PLACEHOLDER_DOMAIN|${PLACEHOLDER_DOMAIN}|g" \
            -e "s|LUMOS_INTERNAL_PORT|${INTERNAL_PORT}|g" \
            -e "s|LUMOS_PUBLIC_PORT|${PUBLIC_PORT}|g" \
            "$NGINX_TEMPLATE" > "$NGINX_CONF"
        run ln -sf "$NGINX_CONF" /etc/nginx/sites-enabled/lumos
        info "Nginx config installed: $NGINX_CONF"
        nginx -t && info "Nginx config test passed." || warn "Nginx config test failed — fix before reloading."
    else
        warn "Nginx template not found: $NGINX_TEMPLATE"
        warn "Manually install the Nginx configuration before starting LUMOS."
    fi
fi

# ---- 6. Install systemd service ----
info "Installing lumos-cloud systemd service..."
SERVICE_FILE="/etc/systemd/system/lumos-cloud.service"
if [ -f "$SERVICE_FILE" ]; then
    warn "Service file already exists: $SERVICE_FILE — not overwriting."
else
    if [ -f "$SERVICE_TEMPLATE" ]; then
        run cp "$SERVICE_TEMPLATE" "$SERVICE_FILE"
        run sed -i "s|LUMOS_INTERNAL_PORT|${INTERNAL_PORT}|g" "$SERVICE_FILE"
        run systemctl daemon-reload
        run systemctl enable lumos-cloud
        info "Service installed and enabled: lumos-cloud"
    else
        warn "Service template not found: $SERVICE_TEMPLATE"
        warn "Manually install /etc/systemd/system/lumos-cloud.service."
    fi
fi

# ---- 7. Install deploy-helper.sh ----
info "Installing deploy-helper.sh..."
HELPER_SRC="$(dirname "$0")/deploy-helper.sh"
if [ -f "$DEPLOY_HELPER" ]; then
    warn "Deploy helper already installed: $DEPLOY_HELPER — not overwriting."
else
    if [ -f "$HELPER_SRC" ]; then
        run install -m 0750 -o root -g "$DEPLOY_USER" "$HELPER_SRC" "$DEPLOY_HELPER"
        # Allow deploy user to invoke deploy-helper without password
        SUDOERS_LINE="${DEPLOY_USER} ALL=(root) NOPASSWD: ${DEPLOY_HELPER}"
        SUDOERS_FILE="/etc/sudoers.d/lumos-deploy"
        if [ ! -f "$SUDOERS_FILE" ]; then
            echo "$SUDOERS_LINE" | run tee "$SUDOERS_FILE" > /dev/null
            run chmod 0440 "$SUDOERS_FILE"
            info "Sudoers rule installed: $SUDOERS_FILE"
        fi
    else
        warn "deploy-helper.sh not found at $HELPER_SRC"
    fi
fi

# ---- 8. SSH deploy key ----
info "Setting up SSH deploy key for $DEPLOY_USER..."
SSH_DIR="/home/$DEPLOY_USER/.ssh"
AUTHORIZED_KEYS="$SSH_DIR/authorized_keys"
if [ -f "$AUTHORIZED_KEYS" ]; then
    warn "SSH authorized_keys already exists for $DEPLOY_USER. Not modifying."
    warn "Ensure the GitHub Actions VPS_SSH_PRIVATE_KEY secret matches a key in $AUTHORIZED_KEYS."
else
    run mkdir -p "$SSH_DIR"
    run chmod 700 "$SSH_DIR"
    run chown "$DEPLOY_USER:$DEPLOY_USER" "$SSH_DIR"
    # Generate a new deploy key pair
    run ssh-keygen -t ed25519 -f "$SSH_DIR/deploy_key" -N "" -C "lumos-deploy@$(hostname -f)"
    run cp "$SSH_DIR/deploy_key.pub" "$AUTHORIZED_KEYS"
    run chmod 600 "$AUTHORIZED_KEYS"
    run chown -R "$DEPLOY_USER:$DEPLOY_USER" "$SSH_DIR"
    echo ""
    echo "======== DEPLOY KEY (add to GitHub Actions secret VPS_SSH_PRIVATE_KEY) ========"
    cat "$SSH_DIR/deploy_key"
    echo "================================================================================"
    echo ""
    echo "======== PUBLIC KEY (already installed in $AUTHORIZED_KEYS) ==================="
    cat "$AUTHORIZED_KEYS"
    echo "================================================================================"
    echo ""
    echo "Also add GitHub Actions secret VPS_SSH_KNOWN_HOSTS:"
    ssh-keyscan -H "$(hostname -I | awk '{print $1}')" 2>/dev/null || true
    # Remove private key from filesystem after display — owner must save it immediately
    run rm -f "$SSH_DIR/deploy_key"
    warn "IMPORTANT: Save the private key above NOW. It has been deleted from the server."
fi

# ---- 9. SQL Server database provisioning ----
info "SQL Server database provisioning..."
info "To provision the LUMOS database, run these scripts as a DBA (sa or equivalent):"
echo ""
echo "  sqlcmd -S 127.0.0.1,1433 -U sa -P '<sa_password>' -i deploy/ubuntu/sql/provision-database.sql"
echo "  sqlcmd -S 127.0.0.1,1433 -U sa -P '<sa_password>' -i deploy/ubuntu/sql/create-login.sql"
echo "  sqlcmd -S 127.0.0.1,1433 -U sa -P '<sa_password>' -d LUMOS -i deploy/ubuntu/sql/runtime-permissions.sql"
echo ""
echo "Then run EF Core migrations to create the schema:"
echo "  export LUMOS_DB_CONFIG=/etc/lumos/persistence.json"
echo "  export LUMOS_DEPLOY_MODE=Production"
echo "  export LUMOS_PRODUCTION_CONFIG=/etc/lumos/production.json"
echo "  dotnet ef database update --project src/Lumos.Persistence --startup-project src/Lumos.Cloud"
echo ""

# ---- 10. Write deploy-state.json ----
info "Writing deployment state to $STATE_FILE..."
run cat > "$STATE_FILE" << JSON
{
  "provisionedAt": "$(date -u '+%Y-%m-%dT%H:%M:%SZ')",
  "publicPort": $PUBLIC_PORT,
  "internalPort": $INTERNAL_PORT,
  "publicOrigin": "${PUBLIC_ORIGIN:-}",
  "releasesDir": "$RELEASES_DIR",
  "configDir": "$CONFIG_DIR",
  "serviceUser": "$LUMOS_USER",
  "deployUser": "$DEPLOY_USER"
}
JSON
run chmod 0640 "$STATE_FILE"
run chown root:root "$STATE_FILE"

echo ""
echo "============================================================"
echo "  Bootstrap complete."
echo "  Public port  : $PUBLIC_PORT"
echo "  Internal port: $INTERNAL_PORT"
echo "  State file   : $STATE_FILE"
echo ""
echo "  NEXT STEPS:"
echo "  1. Run SQL Server provisioning scripts (see above)"
echo "  2. Create /etc/lumos/cloud.env from deploy/ubuntu/config/cloud.env.example"
echo "  3. Create /etc/lumos/production.json from deploy/ubuntu/config/production.example.json"
echo "  4. Run Setup-BrowserAuth.sh to create /etc/lumos/browser-auth.json"
echo "  5. Create /etc/lumos/persistence.json from deploy/ubuntu/config/persistence.example.json"
echo "  6. Run EF Core migrations (see above)"
echo "  7. Add GitHub Actions secrets (VPS_SSH_PRIVATE_KEY, VPS_SSH_KNOWN_HOSTS)"
echo "  8. Add GitHub Actions variables (VPS_HOST, VPS_SSH_PORT, VPS_DEPLOY_USER, LUMOS_PUBLIC_URL, LUMOS_DEPLOY_PATH)"
echo "  9. Push a release tag to trigger the first deployment: git tag v7.0.0 && git push origin v7.0.0"
echo "============================================================"
