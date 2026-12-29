# SQL Server 2025 Docker Integration — LUMOS Production

## Overview

Production LUMOS uses an **existing** SQL Server 2025 container running on the VPS. The deploy pipeline **never restarts, recreates, or modifies the SQL Server container**. All provisioning is performed manually by the owner using scripts in `deploy/ubuntu/sql/`.

## Container safety rules

| Rule | Rationale |
|---|---|
| Never `docker restart` the SQL Server container | Other applications may use it |
| Never `docker rm` or `docker stop` the container | Data loss risk |
| Never recreate the container | Volume configuration may differ |
| Never expose port 1433 publicly | Brute-force and exploit surface |
| Never use `TrustServerCertificate=true` in production | Certificate validation bypass |

## Port binding requirement

SQL Server must be bound to `127.0.0.1:1433` only — not `0.0.0.0:1433`. Verify with:

```bash
ss -tlnp | grep 1433
# Expected: 127.0.0.1:1433
# NOT:      0.0.0.0:1433 or :::1433
```

If the container is currently bound to `0.0.0.0:1433`, the external firewall (host firewall + Contabo portal) must block port 1433 from public access.

## LUMOS database provisioning (one-time)

Run as SQL Server `sa` or equivalent admin. These scripts are idempotent (uses `IF NOT EXISTS`):

```bash
# 1. Create the LUMOS database
sqlcmd -S 127.0.0.1,1433 -U sa -P '<sa_password>' \
  -i deploy/ubuntu/sql/provision-database.sql

# 2. Create the runtime login
sqlcmd -S 127.0.0.1,1433 -U sa -P '<sa_password>' \
  -i deploy/ubuntu/sql/create-login.sql

# 3. Grant runtime permissions (read/write, no DDL)
sqlcmd -S 127.0.0.1,1433 -U sa -P '<sa_password>' -d LUMOS \
  -i deploy/ubuntu/sql/runtime-permissions.sql

# 4. Verify schema after EF migrations
sqlcmd -S 127.0.0.1,1433 -U lumos_runtime -P '<runtime_password>' -d LUMOS \
  -i deploy/ubuntu/sql/verify-schema.sql
```

**Never run provisioning scripts in the CI/CD pipeline.** They are owner-only, manual, one-time operations.

## EF Core migrations

After provisioning the database, apply EF Core migrations to create the schema:

```bash
export LUMOS_DB_CONFIG=/etc/lumos/persistence.json
export LUMOS_DEPLOY_MODE=Production
export LUMOS_PRODUCTION_CONFIG=/etc/lumos/production.json
dotnet ef database update \
  --project src/Lumos.Persistence \
  --startup-project src/Lumos.Cloud
```

Migrations are **idempotent** — re-running applies only new migrations.

## Connection string format (`persistence.json`)

```json
{
  "provider": "SqlServer",
  "connectionString": "Server=127.0.0.1,1433;Database=LUMOS;User Id=lumos_runtime;Password=REPLACE;Encrypt=true;TrustServerCertificate=false;"
}
```

The runtime account (`lumos_runtime`) has only `SELECT`, `INSERT`, `UPDATE`, `DELETE` and `EXECUTE` on the LUMOS database. It cannot:
- Create or drop tables
- Read other databases
- Create logins
- Execute server-level operations

## Backup

Backups are the owner's responsibility. LUMOS does not automatically back up the database.

Recommended SQL Server backup (run via sqlcmd or SQL Server Management Studio):

```sql
BACKUP DATABASE [LUMOS]
TO DISK = '/var/lib/lumos/backups/LUMOS_backup.bak'
WITH FORMAT, COMPRESSION;
```

Automate with a cron job or SQL Server Agent job. Store off-server copies.

## Schema verification

Run after provisioning or migrations to verify all tables exist:

```bash
sqlcmd -S 127.0.0.1,1433 -U lumos_runtime -P '<password>' -d LUMOS \
  -i deploy/ubuntu/sql/verify-schema.sql
```

Expected output: one row per table with status `EXISTS`.

## Monitoring SQL Server

```bash
# Container health
docker ps | grep mssql

# Container logs (last 50 lines)
docker logs --tail 50 <container_name>

# Active connections (from inside container)
docker exec <container_name> /opt/mssql-tools/bin/sqlcmd \
  -S 127.0.0.1 -U sa -P '<sa_password>' \
  -Q "SELECT session_id, login_name, status FROM sys.dm_exec_sessions"
```

## Upgrade path

SQL Server container upgrades are outside the LUMOS deployment pipeline. The owner upgrades the SQL Server container independently, following Microsoft's SQL Server on Linux upgrade documentation.

LUMOS application updates that require schema changes use EF Core migrations, which are applied by the owner after each deployment that includes migration files.
