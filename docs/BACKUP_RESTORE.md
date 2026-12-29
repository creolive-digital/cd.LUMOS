# Backup and restore

## Phase 06 — backup automation (Ubuntu VPS)

The `deploy/ubuntu/backup.sh` script generates the SQL Server `BACKUP DATABASE` statement with a timestamped filename. It does not execute automatically — the generated SQL must be run by a DBA account with `BACKUP DATABASE` permission.

```bash
# Run on VPS to get the BACKUP DATABASE statement:
bash deploy/ubuntu/backup.sh
```

**Backup directory**: `/var/lib/lumos/backups/` (owned `lumos:lumos`, mode `0750`).

**Backup file naming**: `lumos-<YYYYMMDDTHHMMSSZ>.bak`.

**Retention**: keep last 7 daily backups. Remove older files:
```bash
find /var/lib/lumos/backups -name 'lumos-*.bak' -mtime +7 -delete
```

**Verify after backup**:
```sql
RESTORE VERIFYONLY FROM DISK = N'/var/lib/lumos/backups/lumos-<timestamp>.bak';
```

**Rollback and schema**: `deploy/ubuntu/rollback.sh` rolls back application code only. If the new version added EF Core migrations, the old application code may be incompatible with the new schema. Database schema rollback must be coordinated with a DBA separately.

## SQLite (local development)

SQLite stores the entire database in a single file. The file path is specified in `PersistenceConfiguration.ConnectionString`, e.g. `Data Source=/var/lumos/lumos.db`.

**Backup**: stop Cloud (or use `VACUUM INTO` for a live copy), then copy the `.db` file to a backup location.

```powershell
# Stop Cloud first, then:
Copy-Item "lumos.db" "lumos-backup-$(Get-Date -Format 'yyyyMMdd-HHmmss').db"
```

For a hot backup while Cloud is running (requires SQLite 3.27+):

```sql
VACUUM INTO '/backup/lumos-20261228.db';
```

**Restore**: stop Cloud, replace the `.db` file with the backup copy, start Cloud. EF Core will call `EnsureCreated()` on startup; if the schema already exists, it is a no-op.

SQLite WAL files (`.db-wal`, `.db-shm`) should be backed up together with the main `.db` file when Cloud is running. When Cloud is stopped cleanly, the WAL is checkpointed and only the `.db` file needs to be backed up.

## SQL Server 2025 (production)

Use standard SQL Server backup mechanisms.

**Full backup**:

```sql
BACKUP DATABASE [Lumos] TO DISK = N'/backup/lumos-20261228.bak'
WITH FORMAT, COMPRESSION, STATS = 10;
```

**Restore**:

```sql
RESTORE DATABASE [Lumos] FROM DISK = N'/backup/lumos-20261228.bak'
WITH RECOVERY, REPLACE;
```

After restoring, verify that the schema version matches the application's expected migration state:

```sql
SELECT MigrationId FROM __EFMigrationsHistory ORDER BY MigrationId;
```

If the restored backup is from an older schema version, start Cloud with `AutoMigrate = true` to apply pending migrations. If it is from a newer schema version (e.g., restoring a production backup to a development machine running older code), do not start Cloud until the code is updated.

## Schema migration on restore

**SQLite**: `EnsureCreated()` on startup creates the full current schema if the file is empty or new. It does not apply delta changes. If a column was added in a later version and is absent from the restored schema, queries will fail. The only safe remediation for SQLite is to recreate the database from the restored file using the current schema (export data, drop database, re-import).

**SQL Server 2025**: After restore, check the migration history table. If the restored schema is behind the current code, run:

```powershell
$env:LUMOS_DB_CONFIG = '{"provider":"sqlserver","connectionString":"...","autoMigrate":true}'
dotnet run --project src/Lumos.Cloud/Lumos.Cloud.csproj
```

Cloud will apply pending migrations on startup. If `AutoMigrate = false`, use `dotnet ef database update` from the development machine pointing at the production connection string (requires EF Core tools and the production connection string — handle with care).

## What is NOT backed up

The following state lives only in memory and is lost on restart; it is not in the database and cannot be restored from a database backup:

- In-flight task requests (Queued, Dispatched, Running status)
- In-memory conversation sessions managed by `ConversationService`
- SignalR hub connection state and registered agents
- Antiforgery seed material and browser session tokens
- Provider circuit breaker state and quota counters

After a restore and restart, agents must reconnect and re-register. Any tasks that were in-flight before the outage are lost and must be resubmitted. The browser owner must log in again (the `browser-auth.json` credential file is on the filesystem, not in the database, so a successful restore does not affect login credentials).

## Secret handling during restore

The database backup contains memory record content and conversation messages but no credentials (by policy; see MEMORY_SECURITY.md). The connection string used for backup and restore contains credentials — handle it as a secret:

- Do not paste the connection string into shell history on shared machines.
- Do not write the connection string into tracked source files.
- Use environment variables or a secrets manager for the restore operation.
- After restore, verify that no memory records contain credential-looking strings (API keys, passwords, tokens). If found, delete those records and investigate how they were created.

## Backup schedule recommendation

| Environment | Frequency | Method |
|---|---|---|
| Local development (SQLite) | On demand / before migrations | File copy |
| Production (SQL Server 2025) | Daily full + hourly log | SQL Server Agent job |

There is no automated backup in the LUMOS application itself. The database backup is an infrastructure responsibility.
