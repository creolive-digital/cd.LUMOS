#!/usr/bin/env bash
# LUMOS VPS Preflight Diagnostic — Task 07.03
# Read-only: collects nonsecret environment information only.
# Does NOT collect: secrets, passwords, SSH keys, existing application credentials.
# Does NOT modify the server.
# Does NOT print existing environment variables.
#
# Run as: bash vps-preflight.sh > lumos-preflight-report.txt 2>&1
set -euo pipefail

SEP="======================================================================"
print_section() { echo ""; echo "$SEP"; echo "  $1"; echo "$SEP"; }

print_section "LUMOS VPS Preflight Report"
echo "Generated: $(date -u '+%Y-%m-%dT%H:%M:%SZ')"
echo "Host: $(hostname -f 2>/dev/null || hostname)"

print_section "Ubuntu Release"
lsb_release -a 2>/dev/null || cat /etc/os-release 2>/dev/null || echo "Cannot determine OS release."

print_section "CPU Architecture"
uname -m
echo "CPU cores: $(nproc 2>/dev/null || echo unknown)"

print_section "Available Resources"
echo "--- Memory ---"
free -h 2>/dev/null || echo "Cannot read memory info."
echo "--- Disk ---"
df -h / 2>/dev/null || echo "Cannot read disk info."
echo "--- /opt disk ---"
df -h /opt 2>/dev/null || echo "/opt not separately mounted."

print_section "Installed .NET Runtimes"
if command -v dotnet &>/dev/null; then
    echo "dotnet path: $(command -v dotnet)"
    dotnet --list-runtimes 2>/dev/null || echo ".NET found but cannot list runtimes."
    echo "SDK versions:"
    dotnet --list-sdks 2>/dev/null || echo "No SDKs found."
else
    echo ".NET not found in PATH."
fi

print_section "Nginx"
if command -v nginx &>/dev/null; then
    echo "nginx version:"
    nginx -v 2>&1 || true
    echo ""
    echo "Nginx config test:"
    nginx -t 2>&1 || echo "Nginx configuration test: check status above."
    echo ""
    echo "Nginx enabled sites:"
    ls /etc/nginx/sites-enabled/ 2>/dev/null || echo "Cannot list sites-enabled."
    echo ""
    echo "Nginx listening addresses (from config):"
    grep -h "listen" /etc/nginx/sites-enabled/* 2>/dev/null | grep -v "#" | sed 's/^[[:space:]]*/  /' | sort -u | head -20 || echo "Cannot parse listen directives."
    echo ""
    echo "Nginx service status:"
    systemctl is-active nginx 2>/dev/null || echo "Cannot check nginx service."
else
    echo "Nginx not found in PATH."
fi

print_section "Existing Service Status"
systemctl list-units --type=service --state=running --no-pager 2>/dev/null | grep -v "^$\|UNIT\|LOAD\|ACTIVE\|SUB\|DESCRIPTION\|Legend" | head -40 || echo "Cannot list services."

print_section "Listening Ports (TCP)"
ss -tlnp 2>/dev/null | head -60 || netstat -tlnp 2>/dev/null | head -60 || echo "Cannot list listening ports."

print_section "Available Ports (5100-5200 range)"
echo "Checking which ports in 5100-5200 are currently in use..."
USED_PORTS=$(ss -tlnp 2>/dev/null | awk '{print $4}' | grep -oP ':\K\d+$' | sort -n | uniq || echo "")
echo "In-use ports (all): $(ss -tlnp 2>/dev/null | awk '{print $4}' | grep -oP ':\K\d+$' | sort -n | uniq | tr '\n' ' ' | xargs || echo "unknown")"
echo ""
echo "Available in 5100-5200:"
for PORT in $(seq 5100 5200); do
    if ! echo "$USED_PORTS" | grep -qw "$PORT"; then
        printf "%d " "$PORT"
    fi
done
echo ""
echo ""
echo "Preferred port 5150: $(echo "$USED_PORTS" | grep -qw "5150" && echo "IN USE" || echo "AVAILABLE")"
echo "Preferred port 5140 (internal): $(echo "$USED_PORTS" | grep -qw "5140" && echo "IN USE" || echo "AVAILABLE")"

print_section "Firewall Status"
if command -v ufw &>/dev/null; then
    echo "Firewall: ufw"
    ufw status verbose 2>/dev/null || echo "Cannot read ufw status (may need sudo)."
elif command -v firewall-cmd &>/dev/null; then
    echo "Firewall: firewalld"
    firewall-cmd --list-all 2>/dev/null || echo "Cannot read firewalld status."
elif command -v iptables &>/dev/null; then
    echo "Firewall: iptables"
    iptables -L INPUT --line-numbers -n 2>/dev/null | head -30 || echo "Cannot read iptables (may need sudo)."
else
    echo "No recognized firewall command found."
fi
echo ""
echo "Note: Contabo VPS may have an additional network-layer firewall in the customer portal."
echo "Ensure the selected public port (e.g. 5150) is allowed there too."

print_section "Docker"
if command -v docker &>/dev/null; then
    echo "Docker version:"
    docker --version 2>/dev/null || echo "Docker version check failed."
    echo ""
    echo "Running containers (names, images, status, ports — no env vars):"
    docker ps --format "table {{.Names}}\t{{.Image}}\t{{.Status}}\t{{.Ports}}" 2>/dev/null | head -30 || echo "Cannot list containers (may need sudo or docker group)."
    echo ""
    echo "Docker networks:"
    docker network ls --format "table {{.Name}}\t{{.Driver}}\t{{.Scope}}" 2>/dev/null | head -20 || echo "Cannot list networks."
    echo ""
    echo "Docker volumes (names only):"
    docker volume ls --format "{{.Name}}" 2>/dev/null | head -20 || echo "Cannot list volumes."
else
    echo "Docker not found in PATH."
fi

print_section "SQL Server Container"
if command -v docker &>/dev/null; then
    echo "SQL Server containers (image contains 'mssql' or 'sqlserver'):"
    docker ps -a --format "table {{.Names}}\t{{.Image}}\t{{.Status}}\t{{.Ports}}" 2>/dev/null | \
        grep -i "mssql\|sqlserver\|NAMES" | head -10 || echo "No SQL Server containers found."
    echo ""
    # Check if SQL Server is accessible from host (without credentials)
    SS_CONTAINER=$(docker ps --format "{{.Names}}" 2>/dev/null | xargs -I{} docker inspect {} --format "{{.Name}} {{range .NetworkSettings.Ports}}{{range .}}{{.HostIP}}:{{.HostPort}} {{end}}{{end}}" 2>/dev/null | grep -i "1433" | head -1 || echo "")
    if [ -n "$SS_CONTAINER" ]; then
        echo "SQL Server appears bound to: $SS_CONTAINER"
    fi
    echo ""
    echo "Host TCP port 1433 status:"
    ss -tlnp 2>/dev/null | grep ":1433" | head -5 || echo "Port 1433 not found in listening sockets."
    echo ""
    echo "IMPORTANT: Port 1433 must NEVER be publicly exposed."
    echo "Verify that firewall blocks external access to port 1433."
else
    echo "Docker not found — cannot check SQL Server container."
    echo ""
    echo "mssql-server systemd service:"
    systemctl status mssql-server 2>/dev/null | head -20 || echo "mssql-server systemd service not found."
fi

print_section "Existing LUMOS Installation"
if [ -d "/opt/lumos" ]; then
    echo "LUMOS directory exists: /opt/lumos"
    ls -la /opt/lumos/ 2>/dev/null | head -20 || true
    echo ""
    echo "Current release symlink:"
    ls -la /opt/lumos/current 2>/dev/null || echo "No 'current' symlink."
    echo ""
    echo "Existing releases:"
    ls /opt/lumos/releases/ 2>/dev/null | head -10 || echo "No releases directory."
    echo ""
    echo "lumos-cloud service:"
    systemctl status lumos-cloud 2>/dev/null | head -15 || echo "lumos-cloud service not found."
else
    echo "No existing LUMOS installation found at /opt/lumos."
fi

print_section "lumos User"
if id lumos &>/dev/null; then
    echo "lumos user exists: $(id lumos)"
else
    echo "lumos user does not exist. Run prepare-host.sh to create it."
fi

print_section "TLS Certificates"
echo "Let's Encrypt certificates (if present):"
ls /etc/letsencrypt/live/ 2>/dev/null || echo "No Let's Encrypt certs found."
echo ""
echo "Certificate expiry (if applicable):"
for certdir in /etc/letsencrypt/live/*/; do
    if [ -f "$certdir/cert.pem" ]; then
        echo "  $certdir"
        openssl x509 -noout -enddate -in "$certdir/cert.pem" 2>/dev/null | sed 's/^/    /'
    fi
done
echo ""
echo "======== IP Address Certificate Options ========"
echo ""
echo "Option A — Direct IP certificate via ZeroSSL (recommended for IP-based HTTPS)"
echo "  Let's Encrypt does NOT issue certificates for bare IP addresses (RFC 8738"
echo "  support not yet implemented by ISRG/Let's Encrypt as of 2026-12)."
echo "  ZeroSSL (acme.zerossl.com) supports IP identifier certificates via ACME."
echo "  Steps:"
echo "   1. Register at https://zerossl.com (free account)"
echo "   2. Generate EAB credentials in your ZeroSSL dashboard (Developer > ACME)"
echo "   3. Install certbot and the acme-dns-certbot plugin (or standalone challenge):"
echo "        apt-get install certbot"
echo "   4. Obtain a certificate for the bare IP:"
echo "        certbot certonly \\"
echo "          --standalone \\"
echo "          --server https://acme.zerossl.com/v2/DV90 \\"
echo "          --eab-kid  <YOUR_EAB_KID> \\"
echo "          --eab-hmac-key <YOUR_EAB_HMAC> \\"
echo "          -d 207.180.224.129"
echo "   5. Cert path: /etc/letsencrypt/live/207.180.224.129/fullchain.pem"
echo "   6. Update Nginx template PLACEHOLDER_DOMAIN with 207.180.224.129"
echo "   7. Set publicOrigin: https://207.180.224.129:5150 in production.json"
echo ""
echo "Option B — sslip.io DNS alias (simpler, no ZeroSSL account required)"
echo "  207.180.224.129 → 207-180-224-129.sslip.io (free wildcard DNS, no registration)"
echo "  Let's Encrypt certbot --nginx -d 207-180-224-129.sslip.io"
echo "  Dependency: sslip.io DNS must remain available."
echo ""
echo "Existing TLS certs in /etc/ssl/certs (first 10):"
ls /etc/ssl/certs/*.crt 2>/dev/null | head -10 || echo "No .crt files found."

print_section "DNS Resolution"
nslookup google.com 2>/dev/null | head -5 || host google.com 2>/dev/null | head -3 || echo "Cannot resolve external DNS."
echo ""
echo "sslip.io resolution test:"
nslookup 207-180-224-129.sslip.io 2>/dev/null | head -5 || host 207-180-224-129.sslip.io 2>/dev/null | head -3 || echo "Cannot resolve sslip.io hostname."

print_section "Port Allocation"
echo "Port selections should be recorded once and reused for all future releases."
echo "bootstrap.sh writes the selected ports to /etc/lumos/deploy-state.json."
echo "Future deployments via deploy-helper.sh read the same ports — never re-scan."
echo ""
if [ -f "/etc/lumos/deploy-state.json" ]; then
    echo "Existing port allocation (from /etc/lumos/deploy-state.json):"
    python3 -c "
import json,sys
try:
    d=json.load(open('/etc/lumos/deploy-state.json'))
    print('  Public port  :', d.get('publicPort','?'))
    print('  Internal port:', d.get('internalPort','?'))
    print('  Hostname     :', d.get('hostname','?'))
    print('  Provisioned  :', d.get('provisionedAt','?'))
except Exception as e:
    print('  Could not parse deploy-state.json:', e)
" 2>/dev/null || cat /etc/lumos/deploy-state.json
else
    echo "deploy-state.json not found — bootstrap has not been run."
    echo "Proposed allocation (verify above that these ports are available):"
    echo "  Public port  : 5150"
    echo "  Internal port: 5140"
fi

print_section "Preflight Complete"
echo "Review the output above and record findings in docs/VPS_PREFLIGHT_REPORT.md."
echo "No secrets, credentials, or configuration values were collected."
echo ""
echo "Next steps:"
echo "  1. Select TLS approach (Option A: ZeroSSL IP cert, or Option B: sslip.io)"
echo "  2. Confirm ports 5150 (public) and 5140 (internal) are available (see above)"
echo "  3. Check Contabo network firewall — ensure port 5150 can be opened"
echo "  4. Confirm SQL Server port 1433 is NOT publicly exposed"
echo "  5. Run bootstrap.sh (one-time, with --hostname and --deploy-pubkey)"
echo "  6. Present preflight findings and provisioning plan to owner for approval"
echo ""
echo "IMPORTANT: Do not run bootstrap.sh or push a release tag until the owner"
echo "approves the provisioning plan. Record your findings in docs/VPS_PREFLIGHT_REPORT.md."
