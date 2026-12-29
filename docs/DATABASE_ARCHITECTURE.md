# Database architecture

## Phase 06 — EF Core migrations tooling (SQL Server 2025)

Phase 06 adds `DesignTimeDbContextFactory` (`src/Lumos.Persistence/DesignTimeDbContextFactory.cs`) required by `dotnet ef migrations add`. The runtime DI container is not available at design time; the factory constructs `LumosDbContext` directly.

**Provider selection for migrations:**
- `LUMOS_EF_PROVIDER=sqlserver` → SQL Server with placeholder connection string `Server=localhost,1433;Database=LUMOS;...`
- Default (env var absent) → SQLite `:memory:` (suitable for model inspection, not live migrations)

**Migration commands:**
```bash
# Generate a new migration against SQL Server schema
LUMOS_EF_PROVIDER=sqlserver dotnet ef migrations add <Name> \
  --project src/Lumos.Persistence \
  --startup-project src/Lumos.Cloud

# Apply to production DB (LUMOS_DB_CONFIG must be set to production connection string)
dotnet ef database update --project src/Lumos.Persistence --startup-project src/Lumos.Cloud
```

**Phase 06 migration content:** Adds `RequesterSessionIdHash NVARCHAR(128) NULL` and `RequestCorrelationId NVARCHAR(128) NULL` to `ActionApprovals`. Adds non-unique index `IX_ActionApprovals_RequesterSessionIdHash` for query performance.

## Provider selection

LUMOS uses EF Core 10 with two provider targets:

| Environment | Provider | Initialization |
|---|---|---|
| Local development and tests | SQLite | `EnsureCreated()` — creates schema if absent |
| Production (VPS) | SQL Server 2025 | `Migrate()` — applies pending migrations |

Provider is selected at runtime by `PersistenceConfiguration.Provider` ("sqlite" or "sqlserver"). The connection string is loaded from the `LUMOS_DB_CONFIG` environment variable (JSON) or falls back to `config/persistence.json`. Neither value is hardcoded in source.

## EF Core 10 setup

`LumosDbContext` is registered via `AddLumosPersistence(PersistenceConfiguration)`:

```csharp
// SQLite
builder.Services.AddDbContext<LumosDbContext>(options =>
    options.UseSqlite(config.ConnectionString));

// SQL Server 2025
builder.Services.AddDbContext<LumosDbContext>(options =>
    options.UseSqlServer(config.ConnectionString));
```

The DbContext is scoped (EF Core default). Singleton services that need database access must use `IServiceScopeFactory` to create a scope per operation. `ConversationService` uses a delegate pattern for this: `ConfigureMemory(Func<string, CancellationToken, Task<string?>> factory)` where the factory closes over the `IServiceScopeFactory` from the Cloud DI container.

## Initialization strategy

`CloudApplication.InitializePersistenceAsync(app, config, cancellationToken)`:

```
if Provider == "sqlserver" and config.AutoMigrate
    → db.Database.MigrateAsync()     // create/update schema via EF migrations
else
    → db.Database.EnsureCreatedAsync()  // create if absent (SQLite default)
```

`EnsureCreated` does not apply EF migrations; it creates the schema directly from the current model. For production SQL Server 2025, `Migrate` applies pending migrations in order and is safe to run on startup. If `AutoMigrate = false`, initialization does nothing (useful when a DBA manages schema changes separately).

## DateTimeOffset value converter for SQLite

SQLite does not support `ORDER BY` on `DateTimeOffset` values through the EF Core SQLite provider. `LumosDbContext.OnModelCreating` automatically applies a value converter when the provider is SQLite:

```csharp
var dtoConverter = new ValueConverter<DateTimeOffset, long>(
    v => v.ToUnixTimeMilliseconds(),
    v => DateTimeOffset.FromUnixTimeMilliseconds(v));
```

All `DateTimeOffset` and `DateTimeOffset?` columns are stored as `INTEGER` (Unix milliseconds) in SQLite. This makes `ORDER BY` work correctly and preserves full millisecond precision. All timestamps in the application are UTC so offset information is not lost.

For SQL Server 2025, the native `DATETIMEOFFSET` type is used without conversion.

## SQL Server 2025 VECTOR type for embeddings

`MemoryEmbedding.VectorBlob` stores the embedding as a `VARBINARY(MAX)` column in SQLite (raw little-endian float bytes). In SQL Server 2025, the same column is used but `SqlServerVectorSearchProvider` performs the similarity search using the native `VECTOR(768)` type:

```sql
SELECT TOP (@limit) m.*
FROM MemoryEmbeddings e
JOIN MemoryRecords m ON e.MemoryRecordId = m.Id
WHERE m.IsDeleted = 0 AND m.IsOwnerConfirmed = 1
ORDER BY vector_distance('cosine', CAST(@vector AS VECTOR(768)), e.VectorBlob)
```

The `CAST(N'[...]' AS VECTOR(768))` form converts a JSON float array to the SQL Server vector type. `vector_distance('cosine', ...)` returns a distance (lower = more similar); the results are reranked in C# to a cosine similarity score for consistency with the SQLite path.

SQLite falls back to in-memory cosine similarity computation via `MemorySearchService.ComputeCosineSimilarityAsync`, which loads all embeddings and ranks them in C#.

## Connection string env var

`LUMOS_DB_CONFIG` accepts a JSON value with the same structure as `config/persistence.json`:

```json
{
  "provider": "sqlite",
  "connectionString": "Data Source=/var/lumos/lumos.db",
  "autoMigrate": false
}
```

For SQL Server 2025:

```json
{
  "provider": "sqlserver",
  "connectionString": "Server=127.0.0.1,1433;Database=Lumos;...",
  "autoMigrate": true
}
```

The connection string must never contain credentials that are also persisted in memory records or tracked files. See MEMORY_SECURITY.md for credential exclusion rules.

## Local development

During Phase 04, development used SQLite with a local `.db` file. The production VPS database (SQL Server 2025) was not connected to during development. To run locally:

1. Set `LUMOS_DB_CONFIG` or place `config/persistence.json` with `"provider": "sqlite"`.
2. Start Cloud. `EnsureCreated` creates the schema on first run.
3. The `.db` file is created at the path specified in the connection string.

SQLite WAL mode is not configured explicitly; EF Core's SQLite provider uses the default journal mode. For test isolation, tests use `Data Source=:memory:` with an explicit `SqliteConnection` opened before `EnsureCreated` to prevent EF Core from closing and destroying the connection.
