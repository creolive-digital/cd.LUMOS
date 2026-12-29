#!/usr/bin/env bash
# LUMOS Health Check
# Verifies that the LUMOS Cloud service is running and responsive.
# Usage: bash health-check.sh
set -euo pipefail

LUMOS_PORT="${LUMOS_PORT:-5140}"
HEALTH_URL="http://127.0.0.1:$LUMOS_PORT/health/live"
MAX_ATTEMPTS=10
ATTEMPT=0

echo "LUMOS Health Check — $(date -u '+%Y-%m-%dT%H:%M:%SZ')"
echo "Checking: $HEALTH_URL"

while [ "$ATTEMPT" -lt "$MAX_ATTEMPTS" ]; do
    ATTEMPT=$((ATTEMPT + 1))
    HTTP_CODE=$(curl -s -o /dev/null -w "%{http_code}" "$HEALTH_URL" --max-time 5 2>/dev/null || echo "000")
    if [ "$HTTP_CODE" = "200" ]; then
        echo "Health check passed (attempt $ATTEMPT)."
        exit 0
    fi
    echo "Attempt $ATTEMPT/$MAX_ATTEMPTS: HTTP $HTTP_CODE — waiting 2s..."
    sleep 2
done

echo "Health check failed after $MAX_ATTEMPTS attempts."
exit 1
