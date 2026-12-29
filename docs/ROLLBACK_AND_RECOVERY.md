# Rollback and Recovery

## Application rollback

```bash
bash deploy/ubuntu/rollback.sh
```

The script:
1. Reads `/opt/lumos/current` symlink to identify the active version
2. Enumerates `/opt/lumos/releases/` and finds the previous version
3. Prompts `Confirm rollback to <version>? [yes/NO]:`
4. Stops `lumos-cloud` service
5. Updates `/opt/lumos/current` to point to the previous release
6. Starts the service and runs `health-check.sh`

Dry-run: `bash rollback.sh --dry-run` — prints actions without executing.

### Database schema warning

**Application rollback does not revert EF Core migrations.** If the new version added schema migrations, the previous application version may not be compatible with the current database schema. Options:

- Coordinate with a DBA to apply a schema downgrade script before rolling back application code
- If migrations were additive only (new nullable columns, new tables), the previous version may work without schema changes

The rollback script prints this warning and requires explicit confirmation before proceeding.

## Database backup

`deploy/ubuntu/backup.sh` generates the SQL statement needed to create a timestamped backup:

```bash
bash deploy/ubuntu/backup.sh
# Prints: BACKUP DATABASE [LUMOS] TO DISK = N'/var/lib/lumos/backups/lumos-<timestamp>.bak' WITH NOFORMAT, INIT, STATS = 10;
```

The script does not execute the SQL automatically. Run the printed statement with a DBA account that has `BACKUP DATABASE` permission.

### Backup retention

Keep the last 7 daily backups:

```bash
find /var/lib/lumos/backups -name 'lumos-*.bak' -mtime +7 -delete
```

### Backup verification

After creating a backup, verify it with:

```sql
RESTORE VERIFYONLY FROM DISK = N'/var/lib/lumos/backups/lumos-<timestamp>.bak';
```

## Disaster recovery

Full recovery from backup:

1. Restore the LUMOS database from the latest verified backup
2. Deploy the matching application version via `deploy.sh`
3. If the backup predates recent migrations, apply EF Core migrations:
   ```bash
   LUMOS_DB_CONFIG="..." dotnet ef database update \
     --project src/Lumos.Persistence --startup-project src/Lumos.Cloud
   ```
4. Verify: `bash deploy/ubuntu/health-check.sh`

## Health check script

```bash
bash deploy/ubuntu/health-check.sh
```

Polls `http://127.0.0.1:$LUMOS_PORT/health/live` up to 10 times (2-second intervals). Exits 0 on success, 1 on failure.

## Safety rules

- Never run destructive database operations automatically without DBA review
- Never roll back past a migration without confirming schema compatibility
- Always test rollbacks in a staging environment before production
- Keep at least 3 recent release directories in `/opt/lumos/releases/` as rollback candidates
