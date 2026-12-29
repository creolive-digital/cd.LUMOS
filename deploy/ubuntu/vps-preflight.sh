#!/usr/bin/env bash
# LUMOS VPS Preflight Diagnostic
# Read-only: collects nonsecret environment information only.
# Does NOT collect: secrets, passwords, SSH keys, existing application credentials.
# Does NOT modify the server.
# Run as: bash vps-preflight.sh > lumos-preflight-report.txt 2>&1
set -euo pipefail

SEP="======================================================================"
print_section() { echo ""; echo "$SEP"; echo "  $1"; echo "$SEP"; }

print_section "Ubuntu Release"
lsb_release -a 2>/dev/null || cat /etc/os-release 2>/dev/null || echo "Cannot determine OS release."

print_section "CPU Architecture"
uname -m
echo "CPU cores: $(nproc 2>/dev/null || echo unknown)"

print_section "Available Resources"
echo "--- CPU ---"
grep -c ^processor /proc/cpuinfo 2>/dev/null && echo "processors" || true
echo "--- Memory ---"
free -h 2>/dev/null || echo "Cannot read memory info."
echo "--- Disk ---"
df -h / 2>/dev/null || echo "Cannot read disk info."

print_section "Installed .NET Runtimes"
if command -v dotnet &>/dev/null; then
    dotnet --list-runtimes 2>/dev/null || echo ".NET found but cannot list runtimes."
    echo "SDK versions:"
    dotnet --list-sdks 2>/dev/null || echo "No SDKs found."
else
    echo ".NET not found in PATH."
fi

print_section "Nginx"
if command -v nginx &>/dev/null; then
    nginx -v 2>&1 || true
    nginx -t 2>&1 || echo "Nginx configuration test: check status above."
    echo "Nginx enabled sites:"
    ls /etc/nginx/sites-enabled/ 2>/dev/null || echo "Cannot list sites-enabled."
else
    echo "Nginx not found in PATH."
fi

print_section "Existing Service Status (non-sensitive)"
systemctl list-units --type=service --state=running --no-pager 2>/dev/null | head -40 || echo "Cannot list services."

print_section "Listening Ports"
ss -tlnp 2>/dev/null | head -40 || netstat -tlnp 2>/dev/null | head -40 || echo "Cannot list listening ports."

print_section "Firewall Status"
if command -v ufw &>/dev/null; then
    ufw status 2>/dev/null || echo "Cannot read ufw status (may need sudo)."
elif command -v firewall-cmd &>/dev/null; then
    firewall-cmd --list-all 2>/dev/null || echo "Cannot read firewalld status."
else
    echo "No recognized firewall command found."
fi

print_section "DNS Resolution Check"
# Check if the server can resolve external DNS.
nslookup google.com 2>/dev/null | head -5 || host google.com 2>/dev/null | head -3 || echo "Cannot resolve external DNS."

print_section "SQL Server Version (requires authorized DB access)"
echo "To check SQL Server version, run as a DBA:"
echo "  sqlcmd -S localhost -Q 'SELECT @@VERSION'"
echo "  mssql-cli -S localhost -Q 'SELECT @@VERSION'"
echo "Or via system service:"
systemctl status mssql-server 2>/dev/null | head -20 || echo "Cannot check mssql-server service."

print_section "Certificate Check"
echo "Let's Encrypt certificates (if present):"
ls /etc/letsencrypt/live/ 2>/dev/null || echo "No Let's Encrypt certs found."
echo "Self-signed or other certs in /etc/ssl/certs:"
ls /etc/ssl/certs/*.crt 2>/dev/null | head -10 || echo "No .crt files in /etc/ssl/certs."

print_section "Preflight Complete"
echo "Review the output above and provide it to the LUMOS deployment documentation."
echo "No secrets, credentials, or configuration values were collected."
