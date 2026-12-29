#!/usr/bin/env bash
# LUMOS Bootstrap — One-Time Initial Server Provisioning
#
# Run ONCE on a fresh Ubuntu VPS to provision all LUMOS infrastructure.
# DO NOT run again on an already-provisioned server — use deploy-helper.sh
# (triggered by GitHub Actions) for recurring releases.
#
# What this script does (one-time only):
#   1. Validates prerequisites (Nginx, Docker with SQL Server)
#   2. Checks port availability for the selected public and internal ports
#   3. Creates lumos service account and directory structure
#   4. Opens the selected public port in the host firewall
#   5. Installs Nginx LUMOS site configuration from template
#   6. Installs systemd service from template
#   7. Installs deploy-helper.sh with restricted permissions and sudoers rule
#   8. Provisions the SSH authorized key for the GitHub Actions deploy account
#   9. Prints SQL Server provisioning instructions (does NOT modify the DB)
#  10. Writes /etc/lumos/deploy-state.json (prevents double-provisioning)
#
# SSH key model:
#   This script does NOT generate SSH key pairs and does NOT print private keys.
#   Generate a deploy keypair on a secure machine (never on the server):
#     ssh-keygen -t ed25519 -f lumos_deploy_key -N ""
#   Then pass the PUBLIC key to this script:
#     sudo bash bootstrap.sh --hostname 207-180-224-129.sslip.io \
#          --deploy-pubkey "$(cat lumos_deploy_key.pub)"
#   Or copy it to a file and pass the path:
#     sudo bash bootstrap.sh --hostname 207-180-224-129.sslip.io \
#          --deploy-pubkey-file /root/lumos_deploy_key.pub
#   Add the PRIVATE key (lumos_deploy_key) to GitHub Actions as VPS_SSH_PRIVATE_KEY.
#   The private key never touches this server.
#
# Usage:
#   sudo bash bootstrap.sh [--public-port 5150] [--internal-port 5140] \
#        --hostname 207-180-224-129.sslip.io \
#        [--deploy-pubkey "ssh-ed25519 AAAA... lumos-deploy"] \
#        [--deploy-pubkey-file /path/to/key.pub] \
#        [--dry-run]
set -euo pipefail

# --- Defaults ---
PUBLIC_PORT=5150
INTERNAL_PORT=5140
HOSTNAME_FQDN=""
DEPLOY_PUBKEY=""
DEPLOY_PUBKEY_FILE=""
LUMOS_USER="lumos"
DEPLOY_USER="lumos-deploy"
RELEASES_DIR="/opt/lumos/releases"
CURRENT_LINK="/opt/lumos/current"
CONFIG_DIR="/etc/lumos"
DATA_DIR="/var/lib/lumos"
BACKUP_DIR="/var/lib/lumos/backups"
LOG_DIR="/var/log/lumos"
DEPLOY_HELPER_DEST="/opt/lumos/deploy-helper.sh"
STATE_FILE="/etc/lumos/deploy-state.json"
LOCK_DIR="/run/lumos"
SERVICE_TEMPLATE="$(dirname "$(realpath "$0")")/systemd/lumos-cloud.service.template"
NGINX_TEMPLATE="$(dirname "$(realpath "$0")")/nginx/lumos.conf.template"
DRY_RUN=0

while [ $# -gt 0 ]; do
    case "$1" in
        --public-port)        PUBLIC_PORT="$2"; shift 2 ;;
        --internal-port)      INTERNAL_PORT="$2"; shift 2 ;;
        --hostname)           HOSTNAME_FQDN="$2"; shift 2 ;;
        --deploy-pubkey)      DEPLOY_PUBKEY="$2"; shift 2 ;;
        --deploy-pubkey-file) DEPLOY_PUBKEY_FILE="$2"; shift 2 ;;
        --dry-run)            DRY_RUN=1; shift ;;
        *) echo "Unknown argument: $1"; exit 1 ;;
    esac
done

info() { echo "[INFO] $1"; }
warn() { echo "[WARN] $1"; }
fail() { echo "[FAIL] $1"; exit 1; }

# run: wraps commands for dry-run. Shell redirections (<<, >) must use write_file / write_line.
run() {
    if [ "$DRY_RUN" -eq 1 ]; then
        echo "[DRY]  $*"
    else
        "$@"
    fi
}

# write_file: dry-run aware heredoc / file creation.
# Usage: write_file DEST CONTENT (content passed as single argument)
write_file() {
    local dest="$1"
    local content="$2"
    if [ "$DRY_RUN" -eq 1 ]; then
        echo "[DRY]  write $dest"
    else
        printf '%s\n' "$content" > "$dest"
    fi
}

# append_line: dry-run aware single-line append.
append_line() {
    local dest="$1"
    local line="$2"
    if [ "$DRY_RUN" -eq 1 ]; then
        echo "[DRY]  append to $dest: $line"
    else
        echo "$line" >> "$dest"
    fi
}

[ "$(id -u)" -ne 0 ] && fail "Bootstrap must run as root (sudo bash bootstrap.sh)."

echo ""
echo "============================================================"
echo "  LUMOS Bootstrap — One-Time Initial VPS Provisioning"
echo "============================================================"
echo "  Public port  : $PUBLIC_PORT"
echo "  Internal port: $INTERNAL_PORT"
echo "  Hostname     : ${HOSTNAME_FQDN:-<not set>}"
echo "  Service user : $LUMOS_USER"
echo "  Deploy user  : $DEPLOY_USER"
[ "$DRY_RUN" -eq 1 ] && echo "  *** DRY RUN — no changes will be made ***"
echo ""

# ---- Guard: prevent re-provisioning ----
if [ -f "$STATE_FILE" ]; then
    fail "LUMOS is already provisioned ($STATE_FILE exists). Use deploy-helper.sh for new releases."
fi

# ---- 1. Validate prerequisites ----
info "Checking prerequisites..."
command -v nginx &>/dev/null || fail "Nginx not found. Install: apt-get install nginx"
command -v docker &>/dev/null || fail "Docker not found. See https://docs.docker.com/engine/install/"

SS_CONTAINER=$(docker ps --format "{{.Ports}}" 2>/dev/null | grep "1433" | head -1 || echo "")
[ -z "$SS_CONTAINER" ] && fail "No running SQL Server container with port 1433. Start the container first."
info "SQL Server container detected."

# Check port availability
if ss -tlnp 2>/dev/null | awk '{print $4}' | grep -qoP ":${PUBLIC_PORT}$"; then
    fail "Port $PUBLIC_PORT already in use. Choose another with --public-port."
fi
if ss -tlnp 2>/dev/null | awk '{print $4}' | grep -qoP ":${INTERNAL_PORT}$"; then
    fail "Port $INTERNAL_PORT already in use. Choose another with --internal-port."
fi
info "Ports $PUBLIC_PORT and $INTERNAL_PORT are available."

# ---- 2. Validate hostname and TLS certificate ----
PUBLIC_ORIGIN=""
if [ -n "$HOSTNAME_FQDN" ]; then
    CERT_PATH="/etc/letsencrypt/live/$HOSTNAME_FQDN/fullchain.pem"
    if [ -f "$CERT_PATH" ]; then
        info "TLS certificate found for $HOSTNAME_FQDN"
        PUBLIC_ORIGIN="https://${HOSTNAME_FQDN}:${PUBLIC_PORT}"
    else
        warn "TLS certificate not found at $CERT_PATH."
        warn "Before going live, obtain a certificate:"
        warn "  certbot certonly --standalone -d $HOSTNAME_FQDN"
        warn "  (or for direct IP via ZeroSSL — see docs/IP_HTTPS_CONFIGURATION.md)"
        PUBLIC_ORIGIN="https://${HOSTNAME_FQDN}:${PUBLIC_PORT}"
    fi
else
    warn "No --hostname provided. Update /etc/lumos/production.json and /etc/nginx/sites-available/lumos"
    warn "with the correct hostname after TLS is configured."
fi

# ---- 3. Create service account and deploy account ----
info "Creating service account ($LUMOS_USER)..."
if ! id "$LUMOS_USER" &>/dev/null; then
    run useradd --system --shell /bin/false --home-dir /opt/lumos \
        --comment "LUMOS Cloud Service" "$LUMOS_USER"
else
    info "User $LUMOS_USER already exists."
fi

info "Creating deploy account ($DEPLOY_USER)..."
if ! id "$DEPLOY_USER" &>/dev/null; then
    run useradd --system --shell /bin/bash --home-dir "/home/$DEPLOY_USER" \
        --create-home --comment "LUMOS CI Deploy" "$DEPLOY_USER"
else
    info "User $DEPLOY_USER already exists."
fi

# ---- 4. Create directories ----
info "Creating directories..."
run install -d -m 0755 -o root   -g root        "/opt/lumos"
run install -d -m 0755 -o root   -g root        "$RELEASES_DIR"
run install -d -m 0750 -o root   -g "$LUMOS_USER" "$CONFIG_DIR"
run install -d -m 0750 -o "$LUMOS_USER" -g "$LUMOS_USER" "$DATA_DIR"
run install -d -m 0750 -o "$LUMOS_USER" -g "$LUMOS_USER" "$BACKUP_DIR"
run install -d -m 0750 -o "$LUMOS_USER" -g "$LUMOS_USER" "$LOG_DIR"
run install -d -m 0700 -o root   -g root        "$LOCK_DIR"

# ---- 5. Firewall: open public port ----
info "Opening public port $PUBLIC_PORT in firewall..."
if command -v ufw &>/dev/null && ufw status | grep -q "^Status: active"; then
    run ufw allow "$PUBLIC_PORT/tcp" comment "LUMOS public application port"
    info "ufw: allowed $PUBLIC_PORT/tcp"
elif command -v firewall-cmd &>/dev/null; then
    run firewall-cmd --permanent --add-port="${PUBLIC_PORT}/tcp" --zone=public
    run firewall-cmd --reload
    info "firewalld: allowed $PUBLIC_PORT/tcp"
else
    warn "No active firewall detected. Add port $PUBLIC_PORT manually."
fi
warn "IMPORTANT: Also open port $PUBLIC_PORT in the Contabo VPS network firewall."
warn "Port $INTERNAL_PORT must NOT be opened — it is loopback-only."
warn "Port 1433 (SQL Server) must NOT be opened — keep it private."

# ---- 6. Nginx configuration ----
info "Installing Nginx LUMOS site configuration..."
NGINX_CONF="/etc/nginx/sites-available/lumos"
if [ -f "$NGINX_CONF" ]; then
    warn "Nginx config already exists: $NGINX_CONF — not overwriting."
else
    if [ -f "$NGINX_TEMPLATE" ]; then
        PLACEHOLDER="${HOSTNAME_FQDN:-PLACEHOLDER_DOMAIN}"
        if [ "$DRY_RUN" -eq 1 ]; then
            echo "[DRY]  install Nginx config from template: $PLACEHOLDER port=$PUBLIC_PORT internal=$INTERNAL_PORT"
        else
            sed \
                -e "s|PLACEHOLDER_DOMAIN|${PLACEHOLDER}|g" \
                -e "s|LUMOS_INTERNAL_PORT|${INTERNAL_PORT}|g" \
                -e "s|LUMOS_PUBLIC_PORT|${PUBLIC_PORT}|g" \
                "$NGINX_TEMPLATE" > "$NGINX_CONF"
            ln -sf "$NGINX_CONF" /etc/nginx/sites-enabled/lumos
            nginx -t && info "Nginx config test passed." || warn "Nginx config test failed — fix before reloading."
        fi
    else
        warn "Nginx template not found: $NGINX_TEMPLATE"
    fi
fi

# ---- 7. Systemd service ----
info "Installing lumos-cloud systemd service..."
SERVICE_FILE="/etc/systemd/system/lumos-cloud.service"
if [ -f "$SERVICE_FILE" ]; then
    warn "Service file already exists — not overwriting."
else
    if [ -f "$SERVICE_TEMPLATE" ]; then
        if [ "$DRY_RUN" -eq 1 ]; then
            echo "[DRY]  install systemd service (LUMOS_INTERNAL_PORT=$INTERNAL_PORT)"
        else
            sed "s|LUMOS_INTERNAL_PORT|${INTERNAL_PORT}|g" "$SERVICE_TEMPLATE" > "$SERVICE_FILE"
            systemctl daemon-reload
            systemctl enable lumos-cloud
            info "Service installed and enabled."
        fi
    else
        warn "Service template not found: $SERVICE_TEMPLATE"
    fi
fi

# ---- 8. Install deploy-helper.sh ----
info "Installing deploy-helper.sh (root-owned, non-writable by runtime accounts)..."
HELPER_SRC="$(dirname "$(realpath "$0")")/deploy-helper.sh"
if [ -f "$DEPLOY_HELPER_DEST" ]; then
    warn "Deploy helper already installed — not overwriting."
else
    if [ -f "$HELPER_SRC" ]; then
        if [ "$DRY_RUN" -eq 1 ]; then
            echo "[DRY]  install $HELPER_SRC -> $DEPLOY_HELPER_DEST (root:$DEPLOY_USER 0750)"
            echo "[DRY]  write /etc/sudoers.d/lumos-deploy"
        else
            # Owned root:root, group-execute for deploy user via sudoers (not direct group perm).
            install -m 0750 -o root -g root "$HELPER_SRC" "$DEPLOY_HELPER_DEST"
            SUDOERS_FILE="/etc/sudoers.d/lumos-deploy"
            if [ ! -f "$SUDOERS_FILE" ]; then
                echo "${DEPLOY_USER} ALL=(root) NOPASSWD: ${DEPLOY_HELPER_DEST}" > "$SUDOERS_FILE"
                chmod 0440 "$SUDOERS_FILE"
                visudo -c -f "$SUDOERS_FILE" || { rm -f "$SUDOERS_FILE"; fail "Sudoers syntax error."; }
                info "Sudoers rule installed."
            fi
        fi
    else
        warn "deploy-helper.sh not found at $HELPER_SRC"
    fi
fi

# ---- 9. SSH deploy key authorization ----
info "Provisioning SSH deploy key for $DEPLOY_USER..."
SSH_DIR="/home/$DEPLOY_USER/.ssh"
AUTHORIZED_KEYS="$SSH_DIR/authorized_keys"

# Resolve the public key: prefer --deploy-pubkey, fall back to --deploy-pubkey-file.
if [ -z "$DEPLOY_PUBKEY" ] && [ -n "$DEPLOY_PUBKEY_FILE" ]; then
    [ -f "$DEPLOY_PUBKEY_FILE" ] \
        || fail "Public key file not found: $DEPLOY_PUBKEY_FILE"
    DEPLOY_PUBKEY=$(cat "$DEPLOY_PUBKEY_FILE")
fi

if [ -n "$DEPLOY_PUBKEY" ]; then
    # Validate the key starts with a recognized type
    case "$DEPLOY_PUBKEY" in
        ssh-ed25519\ *|ssh-rsa\ *|ecdsa-sha2-nistp256\ *) ;;
        *) fail "Public key does not look like an SSH public key." ;;
    esac
    if [ "$DRY_RUN" -eq 1 ]; then
        echo "[DRY]  create $SSH_DIR, install authorized_key for $DEPLOY_USER"
    else
        if [ ! -d "$SSH_DIR" ]; then
            install -d -m 700 -o "$DEPLOY_USER" -g "$DEPLOY_USER" "$SSH_DIR"
        fi
        if grep -qF "$DEPLOY_PUBKEY" "$AUTHORIZED_KEYS" 2>/dev/null; then
            info "Public key already in $AUTHORIZED_KEYS."
        else
            echo "$DEPLOY_PUBKEY" >> "$AUTHORIZED_KEYS"
            chmod 600 "$AUTHORIZED_KEYS"
            chown "$DEPLOY_USER:$DEPLOY_USER" "$AUTHORIZED_KEYS"
            info "Public key added to $AUTHORIZED_KEYS."
        fi
    fi
else
    warn ""
    warn "No deploy public key provided. After bootstrap:"
    warn "  1. On a SECURE machine (not this server) — generate a keypair:"
    warn "       ssh-keygen -t ed25519 -f lumos_deploy_key -N ''"
    warn "  2. Authorize the PUBLIC key on this server:"
    warn "       cat lumos_deploy_key.pub | sudo tee -a /home/$DEPLOY_USER/.ssh/authorized_keys"
    warn "       sudo chmod 600 /home/$DEPLOY_USER/.ssh/authorized_keys"
    warn "       sudo chown $DEPLOY_USER:$DEPLOY_USER /home/$DEPLOY_USER/.ssh/authorized_keys"
    warn "  3. Add the PRIVATE key (lumos_deploy_key) to GitHub Actions:"
    warn "       Secret name: VPS_SSH_PRIVATE_KEY"
    warn "  4. The private key MUST NOT be copied to this server."
    warn ""
fi

# ---- 10. SSH known-hosts hint ----
info "Generating known-hosts entry for GitHub Actions VPS_SSH_KNOWN_HOSTS secret..."
if [ "$DRY_RUN" -ne 1 ]; then
    echo ""
    echo "======================================================================="
    echo " Add this output as the GitHub Actions secret: VPS_SSH_KNOWN_HOSTS"
    echo "======================================================================="
    ssh-keyscan -H "$(hostname -I | awk '{print $1}')" 2>/dev/null \
        || warn "ssh-keyscan failed — run manually: ssh-keyscan -H <VPS_IP>"
    echo "======================================================================="
    echo ""
fi

# ---- 11. SQL Server provisioning instructions ----
echo ""
echo "======================================================================="
echo " SQL Server Provisioning (run as sa or equivalent DBA account)"
echo "======================================================================="
echo "  sqlcmd -S 127.0.0.1,1433 -U sa -P '<sa_password>' -i deploy/ubuntu/sql/provision-database.sql"
echo "  sqlcmd -S 127.0.0.1,1433 -U sa -P '<sa_password>' -i deploy/ubuntu/sql/create-login.sql"
echo "  sqlcmd -S 127.0.0.1,1433 -U sa -P '<sa_password>' -d LUMOS -i deploy/ubuntu/sql/runtime-permissions.sql"
echo ""
echo "  Then apply EF Core migrations:"
echo "    export LUMOS_DEPLOY_MODE=Production"
echo "    export LUMOS_PRODUCTION_CONFIG=/etc/lumos/production.json"
echo "    export LUMOS_DB_CONFIG=/etc/lumos/persistence.json"
echo "    dotnet ef database update --project src/Lumos.Persistence --no-build"
echo "======================================================================="
echo ""

# ---- 12. Write deploy-state.json ----
info "Writing deployment state to $STATE_FILE..."
if [ "$DRY_RUN" -eq 1 ]; then
    echo "[DRY]  write $STATE_FILE"
else
    cat > "$STATE_FILE" << JSON
{
  "provisionedAt": "$(date -u '+%Y-%m-%dT%H:%M:%SZ')",
  "publicPort": $PUBLIC_PORT,
  "internalPort": $INTERNAL_PORT,
  "publicOrigin": "${PUBLIC_ORIGIN}",
  "hostname": "${HOSTNAME_FQDN}",
  "releasesDir": "$RELEASES_DIR",
  "configDir": "$CONFIG_DIR",
  "serviceUser": "$LUMOS_USER",
  "deployUser": "$DEPLOY_USER"
}
JSON
    chmod 0640 "$STATE_FILE"
    chown root:root "$STATE_FILE"
fi

echo ""
echo "============================================================"
echo "  Bootstrap complete."
[ "$DRY_RUN" -eq 1 ] && echo "  *** DRY RUN — no changes were made ***"
echo ""
echo "  NEXT STEPS:"
echo "  1. Obtain TLS certificate (see docs/IP_HTTPS_CONFIGURATION.md)"
echo "  2. Run SQL Server provisioning commands (see above)"
echo "  3. Apply EF Core migrations (see above)"
echo "  4. Create /etc/lumos/cloud.env from deploy/ubuntu/config/cloud.env.example"
echo "  5. Create /etc/lumos/production.json from deploy/ubuntu/config/production.example.json"
echo "  6. Create /etc/lumos/persistence.json from deploy/ubuntu/config/persistence.example.json"
echo "  7. Run scripts/Setup-BrowserAuth.sh to create /etc/lumos/browser-auth.json"
echo "  8. Provision SSH deploy key (see above instructions)"
echo "  9. Add GitHub Actions secrets: VPS_SSH_PRIVATE_KEY, VPS_SSH_KNOWN_HOSTS"
echo " 10. Add GitHub Actions variables: VPS_HOST, VPS_SSH_PORT, VPS_DEPLOY_USER, LUMOS_PUBLIC_URL"
echo " 11. Push first release tag: git tag v1.0.0 && git push origin v1.0.0"
echo "============================================================"
