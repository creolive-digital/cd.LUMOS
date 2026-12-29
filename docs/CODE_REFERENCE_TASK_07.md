# Code Reference — Task 07 (Phase 07)

## New public members

### `Lumos.Persistence.Entities.ScheduledTask`

| Member | Type | Description |
|---|---|---|
| `ClaimedAtUtc` | `DateTimeOffset?` | UTC time when this task was atomically claimed for execution. `null` = unclaimed. Excludes the task from `GetDueTasksAsync` for 10 minutes while claimed. Set to `null` after successful schedule advance. |

### `Lumos.Persistence.Repositories.ISchedulerRepository`

| Member | Signature | Description |
|---|---|---|
| `ClaimTaskAsync` | `Task<bool> ClaimTaskAsync(Guid id, DateTimeOffset claimedAtUtc, CancellationToken cancellationToken = default)` | Atomically claims a task by setting `ClaimedAtUtc` only when the task is unclaimed or its claim is older than 10 minutes. Returns `true` if claimed, `false` if another caller already holds the claim. |

### `Lumos.Persistence.Repositories.SchedulerRepository`

| Member | Type | Description |
|---|---|---|
| `ClaimTimeout` | `private static readonly TimeSpan` | 10-minute claim window. Task is excluded from due-task queries within this window. |

Updated `GetDueTasksAsync` signature (now excludes recently claimed tasks):
```csharp
public async Task<IReadOnlyList<ScheduledTask>> GetDueTasksAsync(
    DateTimeOffset now, int limit = 50, CancellationToken cancellationToken = default)
```

## Modified members

### `Lumos.Cloud.CloudApplication` — `Configure()`

Forwarded headers middleware ordering fix:
1. Physical loopback enforcement middleware added **before** `UseForwardedHeaders`
2. `UseForwardedHeaders` registered **after** physical check (production only)

Security headers: `Permissions-Policy` changed from `microphone=()` to `microphone=(self)`.

### `Lumos.Cloud.Program` — startup

Browser credentials loading condition changed:
```csharp
// Before (broken in production):
var browserAuthRequired = browserPort > 0;

// After (correct):
var browserAuthRequired = browserPort > 0 || productionConfig is not null;
```

### `Lumos.Cloud.SchedulerService` — `ExecuteAsync()`

Now claims task atomically before firing:
```csharp
var claimed = await repo.ClaimTaskAsync(task.Id, now, stoppingToken);
if (!claimed) continue;
await FireScheduledTaskAsync(task, repo, now, stoppingToken);
```

Clears `ClaimedAtUtc = null` in `AdvanceScheduleAsync` after successful advance.

### `Lumos.Persistence.LumosDbContext` — `OnModelCreating()`

Added index on `ScheduledTask.ClaimedAtUtc`:
```csharp
e.HasIndex(t => t.ClaimedAtUtc);
```

## New configuration fields

### `ProductionConfiguration`

| Property | Type | Default | Description |
|---|---|---|---|
| `SessionIdleTimeoutMinutes` | `int` | 120 | Replaces (incorrect) `sessionTimeoutMinutes` |
| `SessionAbsoluteLifetimeHours` | `int` | 24 | Replaces (incorrect) `absoluteSessionTimeoutMinutes` |

**Breaking change**: The old field names `sessionTimeoutMinutes` and `absoluteSessionTimeoutMinutes` are **rejected** (`JsonUnmappedMemberHandling.Disallow`). Update any existing `production.json` files.

## New test class

### `Lumos.Tests.Phase07Tests` (23 tests)

| Test | What it verifies |
|---|---|
| `BrowserGatewayOptions_FromProduction_UsesPublicOriginNotPort` | `FromProduction` with `browserPort=0` sets correct public origin |
| `HealthEndpoint_PermissionsPolicy_AllowsMicrophoneFromSelf` | Response contains `microphone=(self)` not `microphone=()` |
| `ProductionConfiguration_CorrectFieldNames_LoadsSuccessfully` | Valid JSON with correct field names loads without error |
| `ProductionConfiguration_CommentFields_ThrowsOnUnmappedMember` | `_comment` field throws `JsonException` |
| `ProductionConfiguration_OldFieldName_ThrowsOnUnmappedMember` | `sessionTimeoutMinutes` throws `JsonException` |
| `LocalCredentials_IsToken_Requires44CharBase64` | Token format validation |
| `LocalCredentials_DeviceTokens_RequiresJsonObject` | Comma-separated tokens rejected |
| `SchedulerRepository_ClaimTask_PreventsDoubleExecution` | Second claim on same task returns `false` |
| `SchedulerRepository_GetDueTasks_ExcludesRecentlyClaimed` | Recently claimed tasks excluded; stale claims reappear |
| `ReleaseTag_Validation_StableOnlyAccepted` (8 cases) | Semver tag regex |
| `SlipIo_HostnameDerivation_ReplacesDotsWithDashes` (3 cases) | IP-to-hostname conversion |
| `ProductionConfiguration_ValidateForProduction_AcceptsIpBasedOrigin` | IP URL accepted |
| `ProductionConfiguration_ValidateForProduction_AcceptsSlipIoOrigin` | sslip.io URL accepted |

## New deployment artifacts

| File | Description |
|---|---|
| `deploy/ubuntu/bootstrap.sh` | One-time VPS provisioning script |
| `deploy/ubuntu/deploy-helper.sh` | Recurring versioned release activation script |
| `deploy/ubuntu/config/persistence.example.json` | Template for `/etc/lumos/persistence.json` |
| `scripts/Setup-BrowserAuth.sh` | Linux browser-auth credential setup |
| `.github/workflows/lumos-release-deploy.yml` | GitHub Actions release pipeline |

## Modified deployment artifacts

| File | Change |
|---|---|
| `deploy/ubuntu/config/production.example.json` | Removed `_comment`/`_note` fields; corrected field names |
| `deploy/ubuntu/config/cloud.env.example` | Fixed `LUMOS_DEVICE_TOKENS` format and `LUMOS_DB_CONFIG` type |
| `deploy/ubuntu/sql/verify-schema.sql` | Fixed table names; added missing tables |
| `deploy/ubuntu/vps-preflight.sh` | Added Docker, SQL Server, port availability, and sslip.io checks |

## EF Core migration

A new EF Core migration is required for `ScheduledTask.ClaimedAtUtc`:

```bash
dotnet ef migrations add Phase07_ScheduledTaskClaimedAt \
  --project src/Lumos.Persistence \
  --startup-project src/Lumos.Cloud
```

Apply after deploying:
```bash
dotnet ef database update \
  --project src/Lumos.Persistence \
  --startup-project src/Lumos.Cloud
```
