#!/usr/bin/env bash
# LUMOS Bootstrap — One-Time Initial Server Provisioning
#
# Run ONCE on a fresh Ubuntu VPS to provision all LUMOS infrastructure.
# DO NOT run again on an already-provisioned server — use deploy-helper.sh
# (triggered by GitHub Actions) for recurring releases.
#
# REQUIRED: Upload the full deploy/ubuntu/ directory, not just this script.
# bootstrap.sh reads templates from its own directory:
#   nginx/lumos.conf.template, docker-compose.yml,
#   systemd/lumos-cloud.service.template, deploy-helper.sh
#
# Upload example (from Windows dev machine):
#   scp -r -i F:\My\sssh\id_rsa deploy/ubuntu/ root@207.180.224.129:/tmp/lumos-bootstrap/
#   sudo bash /tmp/lumos-bootstrap/bootstrap.sh --hostname 207.180.224.129 \
#        --deploy-pubkey "$(cat /path/to/lumos_deploy_key.pub)"
#
# --dry-run is supported on non-Linux hosts (macOS, Windows Git Bash) for
# logic verification. Actual provisioning requires Linux (Ubuntu 20.04+).
#
# What this script does (one-time only):
#   1.  Validates required template files are present (fails early if missing)
#   2.  Checks port availability for the selected public and internal ports
#   3.  Verifies Docker and docker compose plugin are installed
#   4.  Creates lumos service account and deploy account
#   5.  Creates directory structure
#   6.  Writes Docker nginx config to /etc/lumos/nginx/ (HTTP-only; HTTPS path documented below)
#   7.  Writes docker-compose.yml to /etc/lumos/
#   8.  Opens the selected public port in the host firewall (UFW or firewalld)
#   9.  Installs systemd service from template; enables it (not started until first deploy)
#  10.  Installs deploy-helper.sh with restricted permissions and sudoers rule
#  11.  Provisions the SSH authorized key for the GitHub Actions deploy account
#  12.  Prints SSH known-hosts hint and SQL Server provisioning instructions
#  13.  Starts the lumos-nginx Docker Compose container and verifies it is running
#  14.  Writes /etc/lumos/deploy-state.json (only after successful nginx container start)
#
# HTTP-only initial deployment:
#   LUMOS starts over plain HTTP on port 5150. This is intentional for initial deployment.
#   The existing Let's Encrypt cert for 207.180.224.129 is preserved for future use.
#   To enable HTTPS later (no port changes needed):
#     1. Add ssl_certificate/ssl_certificate_key to /etc/lumos/nginx/lumos.conf
#     2. Change "listen LUMOS_PUBLIC_PORT" to "listen LUMOS_PUBLIC_PORT ssl" in that file
#     3. Set requireHttps=true and publicOrigin=https://... in /etc/lumos/production.json
#     4. docker compose -p lumos restart lumos-nginx
#
# Docker networking:
#   lumos-nginx uses network_mode: host so it can reach Kestrel on 127.0.0.1:5140 directly.
#   This avoids Docker bridge networking complexity while keeping port 5140 loopback-only.
#   Port 5150 is opened in UFW normally (INPUT chain); no Docker port mapping is needed.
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
#        [--dry-run]
set -euo pipefail

# Detect Linux vs non-Linux (dry-run is supported elsewhere for logic verification)
IS_LINUX=0
[ "$(uname -s)" = "Linux" ] && IS_LINUX=1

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
SCRIPT_DIR="$(dirname "$(realpath "$0")")"
SERVICE_TEMPLATE="$SCRIPT_DIR/systemd/lumos-cloud.service.template"
NGINX_TEMPLATE="$SCRIPT_DIR/nginx/lumos.conf.template"
COMPOSE_TEMPLATE="$SCRIPT_DIR/docker-compose.yml"
HELPER_SRC="$SCRIPT_DIR/deploy-helper.sh"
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

run() {
    if [ "$DRY_RUN" -eq 1 ]; then
        echo "[DRY]  $*"
    else
        "$@"
    fi
}

# Root check: skip on non-Linux dry-run (id -u may differ on Windows Git Bash)
if [ "$IS_LINUX" -eq 1 ] || [ "$DRY_RUN" -ne 1 ]; then
    [ "$(id -u)" -ne 0 ] && fail "Bootstrap must run as root (sudo bash bootstrap.sh)."
fi

[ -z "$HOSTNAME_FQDN" ] && fail "--hostname is required (e.g. --hostname 207.180.224.129)"

if [ "$IS_LINUX" -ne 1 ] && [ "$DRY_RUN" -ne 1 ]; then
    fail "This script must run on Linux (Ubuntu 20.04+). Use --dry-run to verify logic on other platforms."
fi

PUBLIC_ORIGIN="http://${HOSTNAME_FQDN}:${PUBLIC_PORT}"

echo ""
echo "============================================================"
echo "  LUMOS Bootstrap — One-Time Initial VPS Provisioning"
echo "============================================================"
echo "  Public port   : $PUBLIC_PORT (HTTP)"
echo "  Internal port : $INTERNAL_PORT (loopback)"
echo "  Hostname      : $HOSTNAME_FQDN"
echo "  Public origin : $PUBLIC_ORIGIN"
echo "  Service user  : $LUMOS_USER"
echo "  Deploy user   : $DEPLOY_USER"
echo "  Script dir    : $SCRIPT_DIR"
[ "$DRY_RUN" -eq 1 ] && echo "  *** DRY RUN — no changes will be made ***"
[ "$IS_LINUX" -ne 1 ] && echo "  *** Non-Linux host — OS-specific checks are skipped ***"
echo ""

# ---- Guard: prevent re-provisioning ----
if [ -f "$STATE_FILE" ]; then
    fail "LUMOS is already provisioned ($STATE_FILE exists). Use deploy-helper.sh for new releases."
fi

# ---- 1. Validate required template files ----
# Fail early with a clear message rather than halfway through provisioning.
info "Validating required template files..."
if [ "$DRY_RUN" -eq 0 ]; then
    _missing=""
    [ ! -f "$NGINX_TEMPLATE" ]   && _missing="${_missing}  $NGINX_TEMPLATE\n"
    [ ! -f "$COMPOSE_TEMPLATE" ] && _missing="${_missing}  $COMPOSE_TEMPLATE\n"
    [ ! -f "$SERVICE_TEMPLATE" ] && _missing="${_missing}  $SERVICE_TEMPLATE\n"
    [ ! -f "$HELPER_SRC" ]       && _missing="${_missing}  $HELPER_SRC\n"
    if [ -n "$_missing" ]; then
        echo "[FAIL] Required files not found. Upload the full deploy/ubuntu/ directory, not just bootstrap.sh:"
        printf "%b" "$_missing"
        echo ""
        echo "  Example upload command (from Windows dev machine):"
        echo "    scp -r -i \$SSH_KEY deploy/ubuntu/ root@${HOSTNAME_FQDN}:/tmp/lumos-bootstrap/"
        echo "    sudo bash /tmp/lumos-bootstrap/bootstrap.sh --hostname ${HOSTNAME_FQDN} ..."
        exit 1
    fi
    info "All required template files present."
else
    # In dry-run, warn about missing files instead of failing.
    [ ! -f "$NGINX_TEMPLATE" ]   && warn "Nginx template not found: $NGINX_TEMPLATE (ensure full deploy/ubuntu/ directory is uploaded for real run)"
    [ ! -f "$COMPOSE_TEMPLATE" ] && warn "Docker Compose template not found: $COMPOSE_TEMPLATE (ensure full deploy/ubuntu/ directory is uploaded)"
    [ ! -f "$SERVICE_TEMPLATE" ] && warn "Service template not found: $SERVICE_TEMPLATE (ensure full deploy/ubuntu/ directory is uploaded)"
    [ ! -f "$HELPER_SRC" ]       && warn "deploy-helper.sh not found: $HELPER_SRC (ensure full deploy/ubuntu/ directory is uploaded)"
    info "Template validation complete (dry-run — warnings above are expected if running from non-deploy directory)."
fi

# ---- 2. Check port availability ----
if [ "$DRY_RUN" -eq 1 ]; then
    echo "[DRY]  skip port availability check"
elif [ "$IS_LINUX" -ne 1 ]; then
    warn "Not on Linux — skipping port availability check"
else
    info "Checking port availability..."
    if ss -tlnp 2>/dev/null | awk '{print $4}' | grep -qoP ":${PUBLIC_PORT}$"; then
        fail "Port $PUBLIC_PORT already in use. Choose another with --public-port."
    fi
    if ss -tlnp 2>/dev/null | awk '{print $4}' | grep -qoP ":${INTERNAL_PORT}$"; then
        fail "Port $INTERNAL_PORT already in use. Choose another with --internal-port."
    fi
    info "Ports $PUBLIC_PORT and $INTERNAL_PORT are available."
fi

# ---- 3. Verify Docker and docker compose plugin ----
if [ "$DRY_RUN" -eq 1 ]; then
    echo "[DRY]  skip Docker installation check"
else
    info "Checking Docker installation..."
    command -v docker &>/dev/null \
        || fail "Docker is not installed. Install Docker before running bootstrap: https://docs.docker.com/engine/install/ubuntu/"
    docker compose version &>/dev/null 2>&1 \
        || fail "Docker Compose plugin not found. Install it: apt-get install docker-compose-plugin"
    info "Docker: $(docker --version 2>/dev/null)"
    info "Docker Compose: $(docker compose version 2>/dev/null)"
fi

# ---- 4. Create service account and deploy account ----
info "Creating service account ($LUMOS_USER)..."
if [ "$DRY_RUN" -eq 0 ] && id "$LUMOS_USER" &>/dev/null; then
    info "User $LUMOS_USER already exists."
else
    run useradd --system --shell /bin/false --home-dir /opt/lumos \
        --comment "LUMOS Cloud Service" "$LUMOS_USER"
fi

info "Creating deploy account ($DEPLOY_USER)..."
if [ "$DRY_RUN" -eq 0 ] && id "$DEPLOY_USER" &>/dev/null; then
    info "User $DEPLOY_USER already exists."
else
    run useradd --system --shell /bin/bash --home-dir "/home/$DEPLOY_USER" \
        --create-home --comment "LUMOS CI Deploy" "$DEPLOY_USER"
fi

# ---- 5. Create directories ----
info "Creating directories..."
run install -d -m 0755 -o root          -g root           "/opt/lumos"
run install -d -m 0755 -o root          -g root           "$RELEASES_DIR"
run install -d -m 0750 -o root          -g "$LUMOS_USER"  "$CONFIG_DIR"
run install -d -m 0750 -o root          -g "$LUMOS_USER"  "$CONFIG_DIR/nginx"
run install -d -m 0750 -o "$LUMOS_USER" -g "$LUMOS_USER"  "$DATA_DIR"
run install -d -m 0750 -o "$LUMOS_USER" -g "$LUMOS_USER"  "$BACKUP_DIR"
run install -d -m 0750 -o "$LUMOS_USER" -g "$LUMOS_USER"  "$LOG_DIR"
run install -d -m 0700 -o root          -g root           "$LOCK_DIR"

# ---- 6. Write Docker nginx configuration to /etc/lumos/nginx/ ----
info "Writing Docker nginx configuration to $CONFIG_DIR/nginx/..."

UPGRADE_MAP_DEST="$CONFIG_DIR/nginx/lumos-upgrade.conf"
if [ "$DRY_RUN" -eq 0 ] && [ -f "$UPGRADE_MAP_DEST" ]; then
    warn "Nginx upgrade map already exists — not overwriting."
elif [ "$DRY_RUN" -eq 1 ]; then
    echo "[DRY]  write $UPGRADE_MAP_DEST (WebSocket upgrade map)"
else
    cat > "$UPGRADE_MAP_DEST" <<'UPGEOF'
# WebSocket connection upgrade map — required for SignalR and Gemini Live voice.
map $http_upgrade $connection_upgrade {
    default upgrade;
    ''      close;
}
UPGEOF
    chmod 0640 "$UPGRADE_MAP_DEST"
    chown root:"$LUMOS_USER" "$UPGRADE_MAP_DEST"
    info "Wrote $UPGRADE_MAP_DEST"
fi

NGINX_CONF_DEST="$CONFIG_DIR/nginx/lumos.conf"
if [ "$DRY_RUN" -eq 0 ] && [ -f "$NGINX_CONF_DEST" ]; then
    warn "Nginx config already exists: $NGINX_CONF_DEST — not overwriting."
elif [ "$DRY_RUN" -eq 1 ]; then
    echo "[DRY]  write $NGINX_CONF_DEST from $NGINX_TEMPLATE (PUBLIC_PORT=$PUBLIC_PORT INTERNAL_PORT=$INTERNAL_PORT)"
else
    sed \
        -e "s|LUMOS_INTERNAL_PORT|${INTERNAL_PORT}|g" \
        -e "s|LUMOS_PUBLIC_PORT|${PUBLIC_PORT}|g" \
        "$NGINX_TEMPLATE" > "$NGINX_CONF_DEST"
    chmod 0640 "$NGINX_CONF_DEST"
    chown root:"$LUMOS_USER" "$NGINX_CONF_DEST"
    info "Wrote $NGINX_CONF_DEST"
fi

# ---- 7. Write Docker Compose project file to /etc/lumos/ ----
info "Writing Docker Compose project file..."
COMPOSE_DEST="$CONFIG_DIR/docker-compose.yml"
if [ "$DRY_RUN" -eq 0 ] && [ -f "$COMPOSE_DEST" ]; then
    warn "docker-compose.yml already exists: $COMPOSE_DEST — not overwriting."
elif [ "$DRY_RUN" -eq 1 ]; then
    echo "[DRY]  write $COMPOSE_DEST from $COMPOSE_TEMPLATE"
else
    cp "$COMPOSE_TEMPLATE" "$COMPOSE_DEST"
    chmod 0640 "$COMPOSE_DEST"
    chown root:"$LUMOS_USER" "$COMPOSE_DEST"
    info "Wrote $COMPOSE_DEST"
fi

# ---- 8. Firewall: open public port ----
if [ "$DRY_RUN" -eq 1 ]; then
    echo "[DRY]  ufw allow $PUBLIC_PORT/tcp"
elif command -v ufw &>/dev/null && ufw status | grep -q "^Status: active"; then
    ufw allow "$PUBLIC_PORT/tcp" comment "LUMOS public application port (HTTP)"
    info "ufw: allowed $PUBLIC_PORT/tcp"
elif command -v firewall-cmd &>/dev/null; then
    firewall-cmd --permanent --add-port="${PUBLIC_PORT}/tcp" --zone=public
    firewall-cmd --reload
    info "firewalld: allowed $PUBLIC_PORT/tcp"
else
    warn "No active firewall detected. Add port $PUBLIC_PORT manually."
fi
warn "IMPORTANT: Also open port $PUBLIC_PORT in the Contabo VPS network firewall (control panel)."
warn "Port $INTERNAL_PORT must NOT be opened — it is loopback-only."

# ---- 9. Systemd service ----
info "Installing lumos-cloud systemd service..."
SERVICE_FILE="/etc/systemd/system/lumos-cloud.service"
if [ "$DRY_RUN" -eq 0 ] && [ -f "$SERVICE_FILE" ]; then
    warn "Service file already exists — not overwriting."
elif [ "$DRY_RUN" -eq 1 ]; then
    echo "[DRY]  install systemd service from $SERVICE_TEMPLATE (LUMOS_INTERNAL_PORT=$INTERNAL_PORT)"
    echo "[DRY]  systemctl daemon-reload"
    echo "[DRY]  systemctl enable lumos-cloud"
else
    sed "s|LUMOS_INTERNAL_PORT|${INTERNAL_PORT}|g" "$SERVICE_TEMPLATE" > "$SERVICE_FILE"
    systemctl daemon-reload
    systemctl enable lumos-cloud
    # Do NOT start the service — it requires a deployed artifact first.
    info "Service installed and enabled (not yet started — awaiting first deploy)."
fi

# ---- 10. Install deploy-helper.sh ----
info "Installing deploy-helper.sh (root-owned, non-writable by runtime accounts)..."
if [ "$DRY_RUN" -eq 0 ] && [ -f "$DEPLOY_HELPER_DEST" ]; then
    warn "Deploy helper already installed — not overwriting."
elif [ "$DRY_RUN" -eq 1 ]; then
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

# ---- 11. SSH deploy key authorization ----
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
    # 'restrict' disables port forwarding, X11, agent-forwarding, PTY.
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

# ---- 12. SSH known-hosts hint + SQL Server instructions ----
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

echo ""
echo "======================================================================="
echo " SQL Server Provisioning (run as sa or equivalent DBA account)"
echo "======================================================================="
echo "  sqlcmd -S 127.0.0.1,1433 -U sa -P '<sa_password>' -i sql/provision-database.sql"
echo "  sqlcmd -S 127.0.0.1,1433 -U sa -P '<sa_password>' -i sql/create-login.sql"
echo "  sqlcmd -S 127.0.0.1,1433 -U sa -P '<sa_password>' -d LUMOS -i sql/runtime-permissions.sql"
echo ""
echo "  Then apply EF Core migrations (from dev machine, not VPS):"
echo "    LUMOS_DEPLOY_MODE=Production \\"
echo "    LUMOS_PRODUCTION_CONFIG=/etc/lumos/production.json \\"
echo "    LUMOS_DB_CONFIG=/etc/lumos/persistence.json \\"
echo "    dotnet ef database update --project src/Lumos.Persistence --no-build"
echo "======================================================================="
echo ""

# ---- 13. Start lumos-nginx Docker Compose container ----
# nginx uses network_mode: host and listens on port $PUBLIC_PORT directly.
# It will serve HTTP 502 until the first LUMOS Cloud deployment activates the backend.
# That is expected behavior — no other services are affected.
info "Starting lumos-nginx Docker Compose container..."
if [ "$DRY_RUN" -eq 1 ]; then
    echo "[DRY]  docker compose -p lumos -f $COMPOSE_DEST up -d"
    echo "[DRY]  verify lumos-nginx is running: docker ps --filter name=lumos-nginx"
else
    [ -f "$COMPOSE_DEST" ] \
        || fail "docker-compose.yml not found at $COMPOSE_DEST — aborting (should have been written in step 7)."
    docker compose -p lumos -f "$COMPOSE_DEST" up -d \
        || fail "Docker Compose start failed — check: docker compose -p lumos logs"
    # Wait for the container to initialize, then verify it is running.
    sleep 3
    if ! docker ps --filter "name=lumos-nginx" --filter "status=running" \
            --format "{{.Names}}" | grep -q "^lumos-nginx$"; then
        echo ""
        echo "--- lumos-nginx container logs (last 30 lines) ---"
        docker compose -p lumos -f "$COMPOSE_DEST" logs --tail=30 2>/dev/null || true
        echo "---------------------------------------------------"
        fail "lumos-nginx container failed to reach running state. See logs above."
    fi
    info "lumos-nginx container is running on port $PUBLIC_PORT."
    info "(Returns HTTP 502 until the first LUMOS Cloud release is deployed.)"
fi

# ---- 14. Write deploy-state.json ----
# Written LAST — only after the nginx container is confirmed running.
# If this file is absent, bootstrap can be retried after fixing the issue.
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
echo "  1. Verify lumos-nginx container is running:"
echo "       docker ps --filter name=lumos-nginx"
echo "       curl -s http://127.0.0.1:$PUBLIC_PORT/health/live  (expects 502 until first deploy)"
echo "  2. Run SQL Server provisioning commands (see above)"
echo "  3. Apply EF Core migrations (see above)"
echo "  4. Create /etc/lumos/cloud.env from deploy/ubuntu/config/cloud.env.example"
echo "  5. Create /etc/lumos/production.json from deploy/ubuntu/config/production.example.json"
echo "  6. Create /etc/lumos/persistence.json from deploy/ubuntu/config/persistence.example.json"
echo "  7. Add GitHub Actions secrets: VPS_SSH_PRIVATE_KEY, VPS_SSH_KNOWN_HOSTS"
echo "  8. Add GitHub Actions variables: VPS_HOST, VPS_SSH_PORT, VPS_DEPLOY_USER, LUMOS_PUBLIC_URL"
echo "  9. Push first release tag: git tag v1.0.0 && git push origin v1.0.0"
echo "     (lumos-nginx returns 502 until deploy-helper.sh activates the first release)"
echo " 10. To enable HTTPS later (no port changes needed):"
echo "       Edit /etc/lumos/nginx/lumos.conf — add ssl_certificate, change listen to ssl"
echo "       Edit /etc/lumos/production.json — set requireHttps=true, publicOrigin=https://..."
echo "       docker compose -p lumos restart lumos-nginx"
echo "============================================================"
