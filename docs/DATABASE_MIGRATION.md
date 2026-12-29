# Database migrations

LUMOS uses EF Core 10 migrations for SQL Server 2025 schema management. SQLite development instances use `EnsureCreated` and do not use migrations.

## DesignTimeDbContextFactory

`src/Lumos.Persistence/DesignTimeDbContextFactory.cs` implements `IDesignTimeDbContextFactory<LumosDbContext>`. It is required so `dotnet ef` tooling can instantiate `LumosDbContext` without running the full application.

Behaviour:
- `LUMOS_EF_PROVIDER=sqlserver` → configures SQL Server with a placeholder connection string (`Server=.;Database=LUMOS;Trusted_Connection=True;`). Actual credentials come from `LUMOS_DB_CONFIG` at runtime.
- Any other value (or unset) → configures SQLite in-memory. Used for local development and test scaffolding.

## Creating a migration

```powershell
# From the repository root
$env:LUMOS_EF_PROVIDER = "sqlserver"
dotnet ef migrations add <MigrationName> `
  --project src/Lumos.Persistence `
  --startup-project src/Lumos.Cloud

# Remove the env var after scaffolding
Remove-Item Env:LUMOS_EF_PROVIDER
```

Migration files are created in `src/Lumos.Persistence/Migrations/`.

## Applying migrations

```powershell
# Production (requires LUMOS_DB_CONFIG with Encrypt=true;TrustServerCertificate=false)
$env:LUMOS_DB_CONFIG = "Server=...;Database=LUMOS;..."
$env:LUMOS_EF_PROVIDER = "sqlserver"
dotnet ef database update `
  --project src/Lumos.Persistence `
  --startup-project src/Lumos.Cloud
```

**Never run migrations automatically in production without DBA review.** Set `PersistenceConfiguration.AutoMigrate = false` for DBA-managed environments.

## Phase 06 migration

The Phase 06 migration adds two columns to the `ActionApprovals` table:

| Column | Type | Constraints |
|---|---|---|
| `RequesterSessionIdHash` | `NVARCHAR(128)` | NULL |
| `RequestCorrelationId` | `NVARCHAR(128)` | NULL |

And one index:

```sql
CREATE INDEX IX_ActionApprovals_RequesterSessionIdHash
  ON ActionApprovals (RequesterSessionIdHash);
```

This migration is backward-compatible: existing rows get `NULL` for both columns, which is the correct default for the session-binding feature (approvals without session hash are not session-bound).

## Migration history

| Migration | Phase | Description |
|---|---|---|
| `InitialCreate` | 04 | All Phase 04 tables: OwnerProfiles, Conversations, ConversationMessages, MemoryRecords, MemoryEmbeddings, MemoryAuditLogs |
| `Phase05Entities` | 05 | Phase 05 tables: ScheduledTasks, Reminders, WorkflowDefinitions, WorkflowExecutions, WorkflowStepExecutions, CapabilityExecutions, ActionApprovals |
| `Phase06ApprovalSessionBinding` | 06 | Adds RequesterSessionIdHash + RequestCorrelationId to ActionApprovals + index |

## SQL Server connection string requirements

- `Encrypt=true` — mandatory for all environments.
- `TrustServerCertificate=false` — mandatory for production. Never set `true` in production.
- SQL Server must have a CA-trusted or self-signed certificate registered if `TrustServerCertificate=false` with a self-signed cert.
- Port 1433 must bind to `127.0.0.1` only. Never publicly exposed.
