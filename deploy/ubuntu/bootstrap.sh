#!/usr/bin/env bash
# LUMOS Bootstrap — One-Time Initial Server Provisioning
#
# Run ONCE on a fresh Ubuntu VPS to provision all LUMOS infrastructure.
# DO NOT run again on an already-provisioned server — use deploy-helper.sh
# (triggered by GitHub Actions) for recurring releases.
#
# What this script does (one-time only):
#   1. Checks port availability for the selected public and internal ports
#   2. Creates lumos service account and directory structure
#   3. Installs nginx (if not present); configures LUMOS site on --public-port only;
#      disables the default nginx site (port 80) to avoid conflicts with Docker
#   4. Installs certbot (if not present); creates /var/www/certbot symlink to the
#      existing ACME webroot served by the Docker container on port 80; installs
#      a systemd timer for automated certificate renewal
#   5. Opens the selected public port in the host firewall (UFW or firewalld)
#   6. Installs systemd service from template; enables it (not started until first deploy)
#   7. Installs deploy-helper.sh with restricted permissions and sudoers rule
#   8. Provisions the SSH authorized key for the GitHub Actions deploy account
#      (with no-port-forwarding restriction)
#   9. Prints SQL Server provisioning instructions (does NOT modify the DB)
#  10. Writes /etc/lumos/deploy-state.json (prevents double-provisioning)
#
# TLS notes:
#   Let's Encrypt issues TLS certificates for bare IP addresses via http-01 challenge
#   (confirmed support as of 2025 — see RFC 8738 / ACME IP identifier validation).
#   The cert at /etc/letsencrypt/live/207.180.224.129/ was issued by Let's Encrypt
#   using a webroot challenge served by the existing Docker container on port 80.
#   Short-lived (7-day) certs require automated renewal — bootstrap installs the timer.
#
# SSH key model:
#   This script does NOT generate SSH key pairs and does NOT print private keys.
#   Generate a deploy keypair on a secure machine (never on the server):
#     ssh-keygen -t ed25519 -f lumos_deploy_key -N ""
#   Then pass the PUBLIC key to this script:
#     sudo bash bootstrap.sh --hostname 207.180.224.129 \
#          --deploy-pubkey "$(cat lumos_deploy_key.pub)"
#   Or copy it to a file and pass the path:
#     sudo bash bootstrap.sh --hostname 207.180.224.129 \
#          --deploy-pubkey-file /root/lumos_deploy_key.pub
#   Add the PRIVATE key (lumos_deploy_key) to GitHub Actions as VPS_SSH_PRIVATE_KEY.
#   The private key never touches this server.
#
# Usage:
#   sudo bash bootstrap.sh [--public-port 5150] [--internal-port 5140] \
#        --hostname 207.180.224.129 \
#        [--deploy-pubkey "ssh-ed25519 AAAA... lumos-deploy"] \
#        [--deploy-pubkey-file /path/to/key.pub] \
#        [--acme-webroot /opt/cd-player-api/services/backend/acme-webroot] \
#        [--dry-run]
set -euo pipefail

# --- Defaults ---
PUBLIC_PORT=5150
INTERNAL_PORT=5140
HOSTNAME_FQDN=""
DEPLOY_PUBKEY=""
DEPLOY_PUBKEY_FILE=""
# Host path actually served by the Docker container's nginx on port 80.
# The Docker container mounts this path as /var/www/certbot (read-only).
# bootstrap.sh creates a host-side symlink /var/www/certbot -> ACME_WEBROOT.
ACME_WEBROOT="/opt/cd-player-api/services/backend/acme-webroot"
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
SCRIPT_DIR="$(dirname "$(realpath "$0")")"
SERVICE_TEMPLATE="$SCRIPT_DIR/systemd/lumos-cloud.service.template"
NGINX_TEMPLATE="$SCRIPT_DIR/nginx/lumos.conf.template"
DRY_RUN=0

while [ $# -gt 0 ]; do
    case "$1" in
        --public-port)        PUBLIC_PORT="$2"; shift 2 ;;
        --internal-port)      INTERNAL_PORT="$2"; shift 2 ;;
        --hostname)           HOSTNAME_FQDN="$2"; shift 2 ;;
        --deploy-pubkey)      DEPLOY_PUBKEY="$2"; shift 2 ;;
        --deploy-pubkey-file) DEPLOY_PUBKEY_FILE="$2"; shift 2 ;;
        --acme-webroot)       ACME_WEBROOT="$2"; shift 2 ;;
        --dry-run)            DRY_RUN=1; shift ;;
        *) echo "Unknown argument: $1"; exit 1 ;;
    esac
done

info() { echo "[INFO] $1"; }
warn() { echo "[WARN] $1"; }
fail() { echo "[FAIL] $1"; exit 1; }

run() {
    if [ "$DRY_RUN" -eq 1 ]; then
        echo "[DRY]  $*"
    else
        "$@"
    fi
}

write_file() {
    local dest="$1"
    local content="$2"
    if [ "$DRY_RUN" -eq 1 ]; then
        echo "[DRY]  write $dest"
    else
        printf '%s\n' "$content" > "$dest"
    fi
}

[ "$(id -u)" -ne 0 ] && fail "Bootstrap must run as root (sudo bash bootstrap.sh)."
[ -z "$HOSTNAME_FQDN" ] && fail "--hostname is required (e.g. --hostname 207.180.224.129)"

echo ""
echo "============================================================"
echo "  LUMOS Bootstrap — One-Time Initial VPS Provisioning"
echo "============================================================"
echo "  Public port  : $PUBLIC_PORT"
echo "  Internal port: $INTERNAL_PORT"
echo "  Hostname     : $HOSTNAME_FQDN"
echo "  Service user : $LUMOS_USER"
echo "  Deploy user  : $DEPLOY_USER"
echo "  ACME webroot : $ACME_WEBROOT"
[ "$DRY_RUN" -eq 1 ] && echo "  *** DRY RUN — no changes will be made ***"
echo ""

# ---- Guard: prevent re-provisioning ----
if [ -f "$STATE_FILE" ]; then
    fail "LUMOS is already provisioned ($STATE_FILE exists). Use deploy-helper.sh for new releases."
fi

# ---- 1. Check port availability ----
info "Checking port availability..."
if ss -tlnp 2>/dev/null | awk '{print $4}' | grep -qoP ":${PUBLIC_PORT}$"; then
    fail "Port $PUBLIC_PORT already in use. Choose another with --public-port."
fi
if ss -tlnp 2>/dev/null | awk '{print $4}' | grep -qoP ":${INTERNAL_PORT}$"; then
    fail "Port $INTERNAL_PORT already in use. Choose another with --internal-port."
fi
info "Ports $PUBLIC_PORT and $INTERNAL_PORT are available."

# ---- 2. Validate TLS certificate path ----
CERT_PATH="/etc/letsencrypt/live/$HOSTNAME_FQDN/fullchain.pem"
PUBLIC_ORIGIN="https://${HOSTNAME_FQDN}:${PUBLIC_PORT}"
if [ -f "$CERT_PATH" ]; then
    CERT_EXPIRY=$(openssl x509 -noout -enddate -in "$CERT_PATH" 2>/dev/null | cut -d= -f2 || echo "unknown")
    info "TLS certificate found for $HOSTNAME_FQDN (expires: $CERT_EXPIRY)"
else
    warn "TLS certificate not found at $CERT_PATH."
    warn "Obtain a certificate before the service goes live:"
    warn "  certbot certonly --webroot -w $ACME_WEBROOT -d $HOSTNAME_FQDN"
    warn "  (Port 80 must be serving the ACME webroot — verify Docker container is running)"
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
run install -d -m 0755 -o root        -g root           "/opt/lumos"
run install -d -m 0755 -o root        -g root           "$RELEASES_DIR"
run install -d -m 0750 -o root        -g "$LUMOS_USER"  "$CONFIG_DIR"
run install -d -m 0750 -o "$LUMOS_USER" -g "$LUMOS_USER" "$DATA_DIR"
run install -d -m 0750 -o "$LUMOS_USER" -g "$LUMOS_USER" "$BACKUP_DIR"
run install -d -m 0750 -o "$LUMOS_USER" -g "$LUMOS_USER" "$LOG_DIR"
run install -d -m 0700 -o root        -g root           "$LOCK_DIR"

# ---- 5. Install nginx (if not present); configure LUMOS site ----
info "Installing nginx..."
if ! command -v nginx &>/dev/null; then
    if [ "$DRY_RUN" -eq 1 ]; then
        echo "[DRY]  apt-get install -y nginx"
    else
        DEBIAN_FRONTEND=noninteractive apt-get install -y nginx
    fi
else
    info "nginx already installed: $(nginx -v 2>&1)"
fi

info "Configuring nginx for LUMOS (port $PUBLIC_PORT only)..."
if [ "$DRY_RUN" -ne 1 ]; then
    # Stop nginx before configuring — it must not try to bind port 80 (taken by Docker).
    systemctl stop nginx 2>/dev/null || true
    # Disable the default site (listens on port 80, conflicts with Docker containers).
    rm -f /etc/nginx/sites-enabled/default
    # Install WebSocket upgrade map (nginx requires this in the http block).
    cat > /etc/nginx/conf.d/lumos-upgrade.conf <<'UPGEOF'
# WebSocket connection upgrade map — required for SignalR and Gemini Live voice.
map $http_upgrade $connection_upgrade {
    default upgrade;
    ''      close;
}
UPGEOF
fi

NGINX_CONF="/etc/nginx/sites-available/lumos"
if [ -f "$NGINX_CONF" ]; then
    warn "Nginx config already exists: $NGINX_CONF — not overwriting."
else
    if [ -f "$NGINX_TEMPLATE" ]; then
        PLACEHOLDER="${HOSTNAME_FQDN:-PLACEHOLDER_DOMAIN}"
        if [ "$DRY_RUN" -eq 1 ]; then
            echo "[DRY]  install Nginx config from template: hostname=$PLACEHOLDER port=$PUBLIC_PORT internal=$INTERNAL_PORT"
        else
            sed \
                -e "s|PLACEHOLDER_DOMAIN|${PLACEHOLDER}|g" \
                -e "s|LUMOS_INTERNAL_PORT|${INTERNAL_PORT}|g" \
                -e "s|LUMOS_PUBLIC_PORT|${PUBLIC_PORT}|g" \
                "$NGINX_TEMPLATE" > "$NGINX_CONF"
            ln -sf "$NGINX_CONF" /etc/nginx/sites-enabled/lumos
            nginx -t && info "Nginx config test passed." || warn "Nginx config test failed — fix before starting."
        fi
    else
        warn "Nginx template not found: $NGINX_TEMPLATE"
    fi
fi

# ---- 6. Set up certbot and automated renewal ----
info "Setting up certbot and certificate renewal..."
if ! command -v certbot &>/dev/null; then
    if [ "$DRY_RUN" -eq 1 ]; then
        echo "[DRY]  apt-get install -y certbot"
    else
        DEBIAN_FRONTEND=noninteractive apt-get install -y certbot
    fi
else
    info "certbot already installed: $(certbot --version 2>&1)"
fi

# Create host-side symlink so certbot's webroot path (/var/www/certbot) resolves
# to the actual directory served by the Docker container on port 80.
if [ ! -L "/var/www/certbot" ] && [ ! -d "/var/www/certbot" ]; then
    if [ -d "$ACME_WEBROOT" ]; then
        if [ "$DRY_RUN" -eq 1 ]; then
            echo "[DRY]  ln -s $ACME_WEBROOT /var/www/certbot"
        else
            mkdir -p /var/www
            ln -s "$ACME_WEBROOT" /var/www/certbot
            info "Created /var/www/certbot -> $ACME_WEBROOT"
        fi
    else
        warn "ACME webroot not found: $ACME_WEBROOT"
        warn "Create it and re-run, or use --acme-webroot to override."
    fi
else
    info "/var/www/certbot already exists — not overwriting."
fi

# Install systemd timer for automated renewal (every 12 hours; short-lived certs renew
# when <1/3 of lifetime remains, i.e. after ~5 days for a 7-day cert).
# Post-hook reloads nginx if running so the new cert takes effect immediately.
if [ "$DRY_RUN" -ne 1 ]; then
    # Restrict renewal to the LUMOS cert only (--cert-name).
    # This timer owns only /etc/letsencrypt/live/$HOSTNAME_FQDN/ and does not
    # affect any other certificate or existing service on this VPS.
    cat > /etc/systemd/system/lumos-certbot-renew.service <<SVCEOF
[Unit]
Description=LUMOS certbot renewal for ${HOSTNAME_FQDN}
After=network-online.target

[Service]
Type=oneshot
ExecStart=/usr/bin/certbot renew --quiet --cert-name ${HOSTNAME_FQDN} \
    --post-hook "systemctl is-active --quiet nginx && nginx -s reload || true"
SVCEOF

    cat > /etc/systemd/system/lumos-certbot-renew.timer <<'TIMEREOF'
[Unit]
Description=LUMOS certbot renewal check (twice daily)

[Timer]
OnCalendar=*-*-* 03:00:00
OnCalendar=*-*-* 15:00:00
RandomizedDelaySec=3600
Persistent=true

[Install]
WantedBy=timers.target
TIMEREOF

    systemctl daemon-reload
    systemctl enable lumos-certbot-renew.timer
    systemctl start  lumos-certbot-renew.timer
    info "Certbot renewal timer installed and enabled."
else
    echo "[DRY]  install lumos-certbot-renew.service + .timer"
fi

# ---- 7. Firewall: open public port ----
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
warn "IMPORTANT: Also open port $PUBLIC_PORT in the Contabo VPS network firewall (control panel)."
warn "Port $INTERNAL_PORT must NOT be opened — it is loopback-only."

# ---- 8. Systemd service ----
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
            # Do NOT start the service — it requires a deployed artifact first.
            info "Service installed and enabled (not yet started — awaiting first deploy)."
        fi
    else
        warn "Service template not found: $SERVICE_TEMPLATE"
    fi
fi

# ---- 9. Install deploy-helper.sh ----
info "Installing deploy-helper.sh (root-owned, non-writable by runtime accounts)..."
HELPER_SRC="$SCRIPT_DIR/deploy-helper.sh"
if [ -f "$DEPLOY_HELPER_DEST" ]; then
    warn "Deploy helper already installed — not overwriting."
else
    if [ -f "$HELPER_SRC" ]; then
        if [ "$DRY_RUN" -eq 1 ]; then
            echo "[DRY]  install $HELPER_SRC -> $DEPLOY_HELPER_DEST (root:root 0750)"
            echo "[DRY]  write /etc/sudoers.d/lumos-deploy"
        else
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

# ---- 10. SSH deploy key authorization ----
info "Provisioning SSH deploy key for $DEPLOY_USER..."
SSH_DIR="/home/$DEPLOY_USER/.ssh"
AUTHORIZED_KEYS="$SSH_DIR/authorized_keys"

if [ -z "$DEPLOY_PUBKEY" ] && [ -n "$DEPLOY_PUBKEY_FILE" ]; then
    [ -f "$DEPLOY_PUBKEY_FILE" ] \
        || fail "Public key file not found: $DEPLOY_PUBKEY_FILE"
    DEPLOY_PUBKEY=$(cat "$DEPLOY_PUBKEY_FILE")
fi

if [ -n "$DEPLOY_PUBKEY" ]; then
    case "$DEPLOY_PUBKEY" in
        ssh-ed25519\ *|ssh-rsa\ *|ecdsa-sha2-nistp256\ *) ;;
        *) fail "Public key does not look like an SSH public key." ;;
    esac
    # Prefix: restrict disables port forwarding, X11, agent-forwarding, PTY.
    # The deploy user only needs to run sudo deploy-helper.sh; no other access required.
    AUTHORIZED_ENTRY="restrict ${DEPLOY_PUBKEY}"
    if [ "$DRY_RUN" -eq 1 ]; then
        echo "[DRY]  create $SSH_DIR, install restricted authorized_key for $DEPLOY_USER"
    else
        if [ ! -d "$SSH_DIR" ]; then
            install -d -m 700 -o "$DEPLOY_USER" -g "$DEPLOY_USER" "$SSH_DIR"
        fi
        if grep -qF "$DEPLOY_PUBKEY" "$AUTHORIZED_KEYS" 2>/dev/null; then
            info "Public key already in $AUTHORIZED_KEYS."
        else
            echo "$AUTHORIZED_ENTRY" >> "$AUTHORIZED_KEYS"
            chmod 600 "$AUTHORIZED_KEYS"
            chown "$DEPLOY_USER:$DEPLOY_USER" "$AUTHORIZED_KEYS"
            info "Public key added to $AUTHORIZED_KEYS (with 'restrict' options)."
        fi
    fi
else
    warn ""
    warn "No deploy public key provided. After bootstrap:"
    warn "  1. On a SECURE machine (not this server) — generate a keypair:"
    warn "       ssh-keygen -t ed25519 -f lumos_deploy_key -N ''"
    warn "  2. Authorize the PUBLIC key on this server (with restrict options):"
    warn "       echo \"restrict \$(cat lumos_deploy_key.pub)\" | \\"
    warn "         sudo tee -a /home/$DEPLOY_USER/.ssh/authorized_keys"
    warn "       sudo chmod 600 /home/$DEPLOY_USER/.ssh/authorized_keys"
    warn "       sudo chown $DEPLOY_USER:$DEPLOY_USER /home/$DEPLOY_USER/.ssh/authorized_keys"
    warn "  3. Add the PRIVATE key (lumos_deploy_key) to GitHub Actions:"
    warn "       Secret name: VPS_SSH_PRIVATE_KEY"
    warn "  4. The private key MUST NOT be copied to this server."
    warn ""
fi

# ---- 11. SSH known-hosts hint ----
info "Generating known-hosts entry for GitHub Actions VPS_SSH_KNOWN_HOSTS secret..."
if [ "$DRY_RUN" -ne 1 ]; then
    echo ""
    echo "======================================================================="
    echo " Add this output as the GitHub Actions secret: VPS_SSH_KNOWN_HOSTS"
    echo "======================================================================="
    ssh-keyscan -H "$HOSTNAME_FQDN" 2>/dev/null \
        || warn "ssh-keyscan failed — run manually: ssh-keyscan -H $HOSTNAME_FQDN"
    echo "======================================================================="
    echo ""
fi

# ---- 12. SQL Server provisioning instructions ----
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

# ---- 13. Write deploy-state.json ----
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

# ---- 14. Start nginx on port 5150 (cert already present) ----
# nginx is configured to listen only on LUMOS_PUBLIC_PORT (not 80 or 443).
# Start it now; it will return 502 until the first LUMOS Cloud deployment activates
# /opt/lumos/current. That is expected and does not affect existing services.
if [ "$DRY_RUN" -ne 1 ]; then
    if nginx -t 2>/dev/null; then
        systemctl enable nginx
        systemctl start nginx && info "nginx started on port $PUBLIC_PORT." \
            || warn "nginx failed to start — check: journalctl -u nginx"
    else
        warn "nginx config test failed — not starting. Fix the config before starting nginx."
    fi
fi

echo ""
echo "============================================================"
echo "  Bootstrap complete."
[ "$DRY_RUN" -eq 1 ] && echo "  *** DRY RUN — no changes were made ***"
echo ""
echo "  NEXT STEPS:"
echo "  1. Verify TLS certificate is valid and renewal timer is active:"
echo "       systemctl status lumos-certbot-renew.timer"
echo "       openssl x509 -noout -enddate -in /etc/letsencrypt/live/$HOSTNAME_FQDN/cert.pem"
echo "  2. Run SQL Server provisioning commands (see above)"
echo "  3. Apply EF Core migrations (see above)"
echo "  4. Create /etc/lumos/cloud.env from deploy/ubuntu/config/cloud.env.example"
echo "  5. Create /etc/lumos/production.json from deploy/ubuntu/config/production.example.json"
echo "  6. Create /etc/lumos/persistence.json from deploy/ubuntu/config/persistence.example.json"
echo "  7. Run scripts/Setup-BrowserAuth.sh to create /etc/lumos/browser-auth.json"
echo "  8. Add GitHub Actions secrets: VPS_SSH_PRIVATE_KEY, VPS_SSH_KNOWN_HOSTS"
echo "  9. Add GitHub Actions variables: VPS_HOST, VPS_SSH_PORT, VPS_DEPLOY_USER, LUMOS_PUBLIC_URL"
echo " 10. Push first release tag: git tag v1.0.0 && git push origin v1.0.0"
echo "     (nginx will start serving once deploy-helper.sh activates the first release)"
echo "============================================================"
