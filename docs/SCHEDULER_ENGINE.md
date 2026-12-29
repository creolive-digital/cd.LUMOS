# Scheduler engine

The scheduler engine provides durable scheduled capability execution. It persists schedule definitions and execution history in `Lumos.Persistence` via the `ScheduledTask` entity and `ISchedulerRepository`. The runtime service is `SchedulerService` (a `BackgroundService`) in `src/Lumos.Cloud/`.

## ScheduledTask entity

| Field | Type | Description |
|---|---|---|
| `Id` | Guid | Primary key. |
| `Title` | string | Display title for owner visibility. |
| `CapabilityId` | string | Capability identifier to execute (must be registered). |
| `TargetDeviceId` | string | Target device identity. |
| `ArgumentsJson` | string | JSON-serialized bounded argument dictionary. Never contains executable content. |
| `NextFireAtUtc` | DateTimeOffset | UTC time of the next scheduled fire. |
| `RecurrenceRule` | string? | Null = one-time. Format: `"daily"`, `"weekly:MON,WED"`, `"hourly:4"`. |
| `TimeZoneId` | string | Owner-specified time zone ID (IANA or Windows). Used for display only; UTC is authoritative. |
| `IsActive` | bool | Paused tasks do not fire. Default `true`. |
| `RequiresApproval` | bool | Whether this task requires an L3 owner approval at execution time. |
| `MaxRetries` | int | Maximum execution retries on failure. 0 = no retry. |
| `MissedRunPolicy` | string | `"skip"` (default) or `"run-once"`. Determines what happens when a scheduled fire is missed. |
| `CreatedAtUtc` | DateTimeOffset | UTC creation timestamp. |
| `UpdatedAtUtc` | DateTimeOffset | UTC last-modified timestamp. |
| `IsDeleted` | bool | Soft delete flag. |

## Recurrence rule format

| Rule | Meaning |
|---|---|
| `null` | One-time execution. After firing, `IsActive` is set to `false`. |
| `"daily"` | Once per day at the same time as `NextFireAtUtc`. |
| `"weekly:MON,WED,FRI"` | On specified days of the week. Day abbreviations: `MON`, `TUE`, `WED`, `THU`, `FRI`, `SAT`, `SUN`. |
| `"hourly:N"` | Every N hours. |

UTC is always authoritative for scheduling. `TimeZoneId` is stored for display purposes only.

## Missed-run policy

| Policy | Behaviour |
|---|---|
| `"skip"` | If a scheduled fire was missed (e.g., Agent was offline), skip to the next fire time. |
| `"run-once"` | If a fire was missed, execute once immediately upon resumption, then advance to the next scheduled time. |

## SchedulerService (Phase 06 update)

`SchedulerService` is a `BackgroundService` registered as a hosted service. As of Phase 06, it is **conditional**: it is only started when `ProductionConfiguration.SchedulerEnabled = true` (the default). In `LocalDevelopment` mode (no `ProductionConfiguration`), the scheduler starts unconditionally.

This allows disabling the scheduler without recompilation:

```json
// /etc/lumos/production.json
{ "schedulerEnabled": false }
```

Restart Cloud to apply the change.

### Crash-safety

If `SchedulerService.ExecuteAsync` throws an unhandled exception, the ASP.NET Core host calls `IHostApplicationLifetime.StopApplication`, which triggers systemd's `Restart=on-failure` policy. The service restarts automatically with a 5-second delay (`RestartSec=5s`).

## ISchedulerRepository

Defined in `src/Lumos.Persistence/Repositories/ISchedulerRepository.cs`. Key methods:

| Method | Description |
|---|---|
| `GetDueTasksAsync(now, limit, ct)` | Returns up to `limit` active, non-deleted tasks with `NextFireAtUtc ≤ now`. |
| `AdvanceNextFireAsync(id, nextFire, ct)` | Updates `NextFireAtUtc` for a recurring task after execution. |
| `DeactivateAsync(id, ct)` | Sets `IsActive = false` for a one-time task after execution. |
| `CreateAsync(task, ct)` | Persists a new scheduled task. |
| `GetAsync(id, ct)` | Retrieves a task by ID. |
| `ListAsync(includeInactive, ct)` | Lists all non-deleted tasks. |
| `UpdateAsync(task, ct)` | Updates an existing task. |
| `DeleteAsync(id, ct)` | Soft-deletes a task (`IsDeleted = true`). |

## Security constraints

- `ArgumentsJson` is bounded; it must not contain executable content, scripts, shell commands, or Gemini prompt text.
- Scheduler-triggered executions are attributed as `InitiatorType = "scheduler"` in `CapabilityExecution` audit records.
- Tasks with `RequiresApproval = true` and a capability at L3 permission level require the owner to issue a fresh approval token before each scheduled execution. The scheduler does not automatically generate or reuse approval tokens.
- Scheduled tasks are created by the owner, not by AI-generated requests. The scheduler does not accept workflow-generated task definitions.
