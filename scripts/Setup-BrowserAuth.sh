#!/usr/bin/env bash
# LUMOS Browser Authentication Setup — Linux / Ubuntu
# Generates /etc/lumos/browser-auth.json with a PBKDF2-hashed browser login password.
# Must be run as root or with sudo. The output file is owner-only readable.
#
# Usage: sudo bash Setup-BrowserAuth.sh
#        sudo bash Setup-BrowserAuth.sh --output /etc/lumos/browser-auth.json
#
# The corresponding Windows script is scripts/Setup-BrowserAuth.ps1.
set -euo pipefail

OUTPUT="/etc/lumos/browser-auth.json"
LUMOS_GROUP="lumos"

while [ $# -gt 0 ]; do
    case "$1" in
        --output) OUTPUT="$2"; shift 2 ;;
        *) echo "Unknown argument: $1"; exit 1 ;;
    esac
done

if [ "$(id -u)" -ne 0 ]; then
    echo "ERROR: This script must be run as root (sudo bash Setup-BrowserAuth.sh)."
    exit 1
fi

if ! command -v python3 &>/dev/null; then
    echo "ERROR: python3 is required for PBKDF2 hashing. Install with: apt-get install python3"
    exit 1
fi

OUTPUT_DIR="$(dirname "$OUTPUT")"
if [ ! -d "$OUTPUT_DIR" ]; then
    echo "ERROR: Output directory '$OUTPUT_DIR' does not exist."
    echo "Run deploy/ubuntu/prepare-host.sh first to create /etc/lumos/."
    exit 1
fi

if [ "$(basename "$OUTPUT")" != "browser-auth.json" ]; then
    echo "ERROR: Output file must be named browser-auth.json"
    exit 1
fi

echo "LUMOS Browser Authentication Setup"
echo "===================================="
echo ""
echo "Enter the browser login password for the LUMOS web interface."
echo "This password will be hashed with PBKDF2-SHA256 (310,000 iterations)."
echo "The plaintext password is never stored."
echo ""
read -s -r -p "Password: " PASSWORD
echo ""
read -s -r -p "Confirm:  " CONFIRM
echo ""

if [ "$PASSWORD" != "$CONFIRM" ]; then
    echo "ERROR: Passwords do not match."
    exit 1
fi

if [ ${#PASSWORD} -lt 12 ]; then
    echo "ERROR: Password must be at least 12 characters."
    exit 1
fi

# Generate salt and hash using Python3 (available on all Ubuntu systems)
HASH_RESULT=$(python3 - <<PYEOF
import hashlib, os, base64, sys

password = """$PASSWORD""".encode('utf-8')
salt = os.urandom(16)
dk = hashlib.pbkdf2_hmac('sha256', password, salt, 310000, dklen=32)
salt_b64 = base64.b64encode(salt).decode('ascii')
hash_b64 = base64.b64encode(dk).decode('ascii')
print(f'{salt_b64}:{hash_b64}')
PYEOF
)

SALT_B64="${HASH_RESULT%%:*}"
HASH_B64="${HASH_RESULT##*:}"

# Write the credential file
cat > "$OUTPUT" << JSON
{
  "version": 1,
  "saltBase64": "$SALT_B64",
  "hashBase64": "$HASH_B64"
}
JSON

# Restrict permissions: readable only by root and lumos group
chown root:"$LUMOS_GROUP" "$OUTPUT" 2>/dev/null || chown root:root "$OUTPUT"
chmod 640 "$OUTPUT"

echo ""
echo "Browser auth credential written to: $OUTPUT"
echo "File permissions: $(stat -c '%a %U:%G' "$OUTPUT")"
echo ""
echo "Set the following in /etc/lumos/cloud.env:"
echo "  LUMOS_BROWSER_AUTH_CONFIG=$OUTPUT"
echo ""
echo "IMPORTANT: Do not share this file or the plaintext password."
