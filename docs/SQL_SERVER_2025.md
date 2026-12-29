# SQL Server 2025

SQL Server 2025 is the production database provider. It is never exposed publicly — it binds to `127.0.0.1:1433` and is accessible only from the same host.

## Connection security

- `Encrypt=true` — mandatory; connection is refused if the server certificate cannot be validated
- `TrustServerCertificate=false` — mandatory; certificate must be CA-trusted or a self-signed cert registered with SQL Server
- `TrustServerCertificate=true` is prohibited as a production workaround

The connection string is set via `LUMOS_DB_CONFIG` environment variable; it is never committed to git or included in tracked config files.

## Provisioning sequence

Run once during first-time setup (requires sysadmin access):

```
1. deploy/ubuntu/sql/provision-database.sql   — CREATE DATABASE LUMOS
2. deploy/ubuntu/sql/create-login.sql         — CREATE LOGIN lumos_app
3. dotnet ef database update                  — apply EF Core migrations (creates schema)
4. deploy/ubuntu/sql/runtime-permissions.sql  — GRANT least-privilege permissions
5. deploy/ubuntu/sql/verify-schema.sql        — confirm all 11 tables exist
```

## lumos_app account permissions

The `lumos_app` SQL Server login has the minimum permissions needed at runtime:

| Permission | Granted |
|---|---|
| `SELECT` on schema `dbo` | Yes |
| `INSERT` on schema `dbo` | Yes |
| `UPDATE` on schema `dbo` | Yes |
| `DELETE` on schema `dbo` | Yes |
| `VIEW DEFINITION` | Yes (EF metadata queries) |
| `ALTER` | Explicitly denied |
| `CONTROL` | Explicitly denied |
| `CREATE TABLE / VIEW / PROCEDURE` | Explicitly denied |
| `BACKUP DATABASE / LOG` | Explicitly denied |

Schema changes are applied by a DBA using the `dotnet ef` migration commands, not by the runtime account.

## Database options

```sql
ALTER DATABASE [LUMOS] SET RECOVERY FULL;
ALTER DATABASE [LUMOS] SET READ_COMMITTED_SNAPSHOT ON;   -- reduces blocking
ALTER DATABASE [LUMOS] SET ALLOW_SNAPSHOT_ISOLATION ON;
ALTER DATABASE [LUMOS] SET AUTO_SHRINK OFF;
```

`READ_COMMITTED_SNAPSHOT` is set during provisioning; it allows readers to proceed without blocking writers at the cost of version store overhead.

## EF Core migrations

The `DesignTimeDbContextFactory` (`src/Lumos.Persistence/DesignTimeDbContextFactory.cs`) enables `dotnet ef` commands:

```bash
# Generate a new migration (dev machine, SQL Server provider)
LUMOS_EF_PROVIDER=sqlserver dotnet ef migrations add <Name> \
  --project src/Lumos.Persistence --startup-project src/Lumos.Cloud

# Apply migrations to production
LUMOS_DB_CONFIG="Server=...;Encrypt=true;..." dotnet ef database update \
  --project src/Lumos.Persistence --startup-project src/Lumos.Cloud
```

## Expected schema tables

After migrations the database contains 11 tables: `Conversations`, `ConversationTurns`, `MemoryEntries`, `OwnerProfiles`, `ActionApprovals`, `ScheduledTasks`, `Reminders`, `CapabilityExecutions`, `WorkflowDefinitions`, `WorkflowExecutions`, `WorkflowStepExecutions`.

Run `deploy/ubuntu/sql/verify-schema.sql` to confirm all are present and the `lumos_app` account can query them.
