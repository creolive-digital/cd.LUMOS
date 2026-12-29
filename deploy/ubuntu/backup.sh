#!/usr/bin/env bash
# LUMOS Database Backup
# Creates a timestamped SQL Server backup.
# MUST NOT be run automatically without owner authorization.
# Backup directory: /var/lib/lumos/backups/
# Usage: bash backup.sh [--dry-run]
set -euo pipefail

BACKUP_DIR="/var/lib/lumos/backups"
TIMESTAMP=$(date -u '+%Y%m%dT%H%M%SZ')
BACKUP_FILE="$BACKUP_DIR/lumos-$TIMESTAMP.bak"
DB_NAME="LUMOS"
DRY_RUN=0

for arg in "$@"; do [ "$arg" = "--dry-run" ] && DRY_RUN=1; done
run() { [ "$DRY_RUN" -eq 1 ] && echo "[DRY-RUN] $*" || "$@"; }

echo "LUMOS Database Backup — $TIMESTAMP"
[ "$DRY_RUN" -eq 1 ] && echo "(DRY RUN)"

# Ensure backup directory exists and is owned by lumos.
run mkdir -p "$BACKUP_DIR"
run chmod 0750 "$BACKUP_DIR"

echo "Creating backup: $BACKUP_FILE"
# SQL Server backup via sqlcmd (connection string from /etc/lumos/cloud.env, never printed).
# Replace with actual sqlcmd invocation using restricted backup account.
echo "BACKUP DATABASE [$DB_NAME] TO DISK = N'$BACKUP_FILE' WITH NOFORMAT, INIT, STATS = 10;"
echo ""
echo "Run the above SQL statement with a DBA account that has BACKUP DATABASE permission."
echo "The backup file will be created at: $BACKUP_FILE"
echo ""
echo "After backup, verify integrity:"
echo "  RESTORE VERIFYONLY FROM DISK = N'$BACKUP_FILE';"
echo ""
echo "Retention: keep last 7 daily backups. Remove older backups manually."
echo "  find $BACKUP_DIR -name 'lumos-*.bak' -mtime +7 -delete"
