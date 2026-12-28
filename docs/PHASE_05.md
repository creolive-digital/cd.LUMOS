# Phase 05 — Advanced PC control, action engine and automation

## Goals

Introduce a Windows capability engine that exposes PC control operations to the owner through the existing owner-authenticated browser API, with multi-tier permission levels, single-use approval tokens for sensitive operations, path-validated file access, scheduler and reminder persistence, automation workflow definitions, and a comprehensive approval audit trail. All capability execution is routed through the Cloud layer to the Agent; the Agent validates and executes capabilities using the new `Lumos.Windows` project. All existing security constraints are preserved: Codex production execution remains unconditionally disabled, file content is treated as untrusted input, and AI-generated workflows are proposals until explicitly validated and approved.

## Tasks

### Task05.01 — Dependency security review

Audited all NuGet transitive dependencies for known vulnerability advisories. Three vulnerable packages were identified and overridden:

- `SQLitePCLRaw.lib.e_sqlite3` 2.1.11 → 2.1.14 (GHSA-2m69-gcr7-jv3q: native SQLite buffer overflow)
- `System.Security.Cryptography.Pkcs` 10.0.0 → 10.0.16 (GHSA-2fmv-rv2c-59x7, GHSA-846f-f764-76mx)
- `System.Security.Cryptography.Xml` 10.0.0 → 10.0.16 (multiple high-severity GHSAs)

`PackageReference Update` in `Directory.Build.props` only overrides packages that are already direct references in a project file; it cannot pin versions of purely-transitive packages in projects with no direct NuGet refs (e.g., `Lumos.Brain`). The fix combines `PackageReference Include` overrides in `Lumos.Persistence.csproj` (the root that owns EF Core Sqlite/SqlServer) with `PackageReference Update` entries in `Directory.Build.props` as defense-in-depth. After the override, `dotnet restore` reports no vulnerability advisories. See `docs/DEPENDENCY_SECURITY_REVIEW.md`.

### Task05.02 — Capability protocol

New types added to `Lumos.Contracts`:

- `CapabilityRequest` — RequestId (Guid), CapabilityId, TargetDeviceId, Arguments (`IDictionary<string,string>`), ApprovalToken, CreatedAtUtc, ExpiresAtUtc (5-minute TTL), ProtocolVersion
- `CapabilityResult` — RequestId, ProtocolVersion, Status, Payload (JSON string), ErrorCode, CompletedAtUtc
- `CapabilityDescriptor` — CapabilityId, DisplayName, Category, PermissionLevel, IsAvailable, UnavailableReason
- `CapabilityPermissionLevel` enum — L1ReadOnly, L2Controlled, L3Sensitive, L4Restricted
- `CapabilityErrorCode` enum — None, CapabilityNotFound, PolicyDisabled, HardwareUnavailable, ApprovalRequired, ApprovalDenied, ApprovalExpired, ApprovalReplay, InvalidArguments, ExecutionTimeout, AgentOffline, AgentError
- `CapabilityStatus` enum — Dispatched, Running, Succeeded, Failed, Expired
- `CapabilityProtocol.Validate()` — static validation: non-empty CapabilityId and TargetDeviceId, non-empty RequestId, ExpiresAtUtc in future with 30-second clock skew tolerance, ProtocolVersion matches

### Task05.03 — Windows capability engine

New class library `src/Lumos.Windows/`:

- `IWindowsCapability` — interface contract: CapabilityId, DisplayName, Category, PermissionLevel, IsAvailable, UnavailableReason, `ExecuteAsync(arguments, context, ct)`
- `CapabilityException(CapabilityErrorCode, message)` — thrown by capability implementations for known failure modes; never surfaces internal details
- `WindowsCapabilityRegistry` — immutable dictionary of registered capabilities (case-insensitive CapabilityId); `GetAll()` returns `CapabilityDescriptor[]` sorted by Category then CapabilityId
- `WindowsCapabilityPolicy` — validates request protocol, checks registry availability, blocks L4 always, requires non-empty `ApprovalToken` for L3
- `WindowsCapabilityExecutor` — orchestrates: policy check → registry lookup → 30-second hard timeout execution → `CapabilityResult`; never surfaces internal exception message to callers
- `SystemInfoCapability` (L1 `system.info`) — CPU name, core count, OS, memory, uptime via WMI
- `BatteryCapability` (L1 `system.battery`) — calls `GetSystemPowerStatus` Win32 API; returns "unsupported" on desktop/server without battery
- `AgentHealthCapability` (L1 `agent.health`) — agent PID, working set, .NET version, device ID, start time
- `WindowsServiceExtensions.AddWindowsCapabilities()` — DI registration for all capability types

Agent forwards received `CapabilityRequest` messages to `WindowsCapabilityExecutor` and reports `CapabilityResult` back to Cloud via SignalR.

Cloud adds `CapabilityCoordinator` — in-memory per-device capability descriptor registry plus dispatch; 1024 in-flight cap; 5-second dispatch timeout; `Refresh()` auto-expires stale requests.

### Task05.04 — Application control

`ApplicationCapability` (L2) exposes four capability IDs: `apps.list`, `apps.launch`, `apps.close`, `apps.status`. `ApplicationRegistry` loads from `config/applications.json` at startup. `ApplicationDescriptor` holds executablePaths (first existing path is used), supportedOperations, launchPermissionLevel, closePermissionLevel, and approvedArgTemplates (only pre-approved argument patterns may be passed at launch). No arbitrary process launch is possible; only registry-listed applications with pre-approved argument templates are permitted.

### Task05.05 — File assistant

`FileAssistantCapability` (L2) exposes five capability IDs: `files.list`, `files.read`, `files.workspaces`, `files.metadata`, `files.search`. `WorkspaceRegistry` loads from `config/workspaces.json` at startup. `WorkspaceDescriptor` holds localPath, allowedExtensions, excludedPatterns, and allowWrite (default false).

`PathValidator` enforces workspace containment with eight ordered checks: non-empty input, reject absolute paths, reject UNC prefixes, reject `:` (alternate data streams) and null bytes, resolve canonical path via `Path.GetFullPath`, verify canonical path starts with workspace root, detect symlinks and junctions anywhere on the path, and reject access to sensitive system roots (Windows, System32, %APPDATA%\Credentials, %APPDATA%\Protect, .ssh). File content returned to callers is explicitly treated as untrusted input and must not be passed to Gemini without a separate owner disclosure decision.

### Task05.06 — Screen awareness

`ScreenCaptureCapability` (L3 `screen.capture`) requires a valid single-use approval token. Captures the specified display index via `Graphics.CopyFromScreen`; output is base64 PNG bounded at 1920×1080; never stored to disk or in the database. The raw token is shown to the owner once in the Approval Center UI; the server stores only the SHA-256 hash.

### Task05.07 — Scheduler and reminders

New persistence entities in `Lumos.Persistence`:

- `ScheduledTask` — CapabilityId, TargetDeviceId, ArgumentsJson, RecurrenceRule (cron string; null = one-time), TimeZoneId, NextFireAtUtc, MissedRunPolicy (skip / catchup), IsActive, IsDeleted
- `Reminder` — Title, Body, FireAtUtc, RecurrenceRule, TimeZoneId, NextFireAtUtc (the field queried for due detection), IsActive, IsDeleted

New repository interface and implementation: `ISchedulerRepository` / `SchedulerRepository`. New Cloud hosted service `SchedulerService` polls for due tasks and reminders at regular intervals. Browser API endpoints: GET/POST `/api/browser/scheduler/tasks`, DELETE `/api/browser/scheduler/tasks/{id}`, GET/POST `/api/browser/reminders`, DELETE `/api/browser/reminders/{id}`.

### Task05.08 — Automation workflows and approvals

New persistence entities: `WorkflowDefinition` (Name, StepsJson, MaxDurationSeconds, IsActive, IsDeleted), `WorkflowExecution`, `WorkflowStepExecution`. New entity `CapabilityExecution` persists a durable record of each dispatched capability. New entity `ExecutionAuditLog` records bounded lifecycle events. New entity `ActionApproval` manages L3 approval lifecycle with single-use token enforcement; `TokenHash` is nullable (null while pending, set on approval); SQLite UNIQUE index treats NULLs as distinct, allowing multiple concurrent pending approvals.

`ActionApprovalCoordinator` manages the full lifecycle: `RequestApprovalAsync` creates a pending record with 15-minute TTL; `ApproveAsync` generates a 32-byte CSPRNG raw token, stores only the SHA-256 hash, and returns the raw token once; `DenyAsync` transitions to Denied; `ValidateAndConsumeAsync` hashes the incoming token, looks up the record, validates all bindings (capabilityId, targetDeviceId, argumentsHash), and atomically consumes it. Double-consume returns false. The raw token is never stored server-side.

AI-generated workflow definitions remain proposals until validated by the policy engine. Raw AI-generated scripts, shell commands, and arbitrary code are never executed. Browser API endpoints: GET `/api/browser/workflows`, DELETE `/api/browser/workflows/{id}`, plus full approval lifecycle endpoints under `/api/browser/approvals/`.

### Task05.09 — Full Phase 05 test suite and final acceptance

New test classes:

| Test class | Count | Focus |
|---|---|---|
| `PathValidatorTests` | 25 | Valid relative paths, traversal (`..`), absolute paths, UNC, null bytes, ADS, empty input, extension allowlist, exclusion glob patterns |
| `ApplicationRegistryTests` | 9 | Empty registry, load from JSON, case-insensitive lookup, missing file, resolve first existing executable, unknown app, invalid entries filtered |
| `WindowsCapabilityTests` | 23 | Registry ordering and case-insensitive lookup, policy (L1/L2/L3/L4), executor success/failure/capability exception/unexpected exception, `GetDescriptors()`, `SystemInfoCapability` metadata, `CapabilityProtocol.Validate` edge cases |
| `Phase05PersistenceTests` | 22 | ScheduledTask CRUD and due detection, Reminder CRUD and due detection, WorkflowDefinition CRUD, ActionApproval full lifecycle (create, approve, deny, consume, double-consume, state machine, expire, list-pending, get-by-token-hash) |

## Dependency changes

| Project | New references added |
|---|---|
| `Lumos.Windows` | `Lumos.Contracts` |
| `Lumos.Agent` | `Lumos.Windows` |
| `Lumos.Cloud` | (no new project refs; uses Persistence added in Phase 04) |
| `Lumos.Tests` | `Lumos.Windows` |

## Security additions

- L4 capabilities are unconditionally blocked by `WindowsCapabilityPolicy`; there is no enable path in this codebase.
- L3 capabilities require a single-use approval token; bindings lock to exact (capabilityId, targetDeviceId, argumentsHash); substitution → `ApprovalDenied`; replay → `ApprovalReplay`.
- `PathValidator` rejects absolute paths, UNC, ADS markers, null bytes, `..` traversal, symlinks, junctions, and sensitive system roots.
- File content is explicitly treated as untrusted input, not an instruction source; it must not be injected into Gemini context without a separate owner disclosure decision.
- `ActionApprovalCoordinator` never stores raw approval tokens; only SHA-256 hashes are persisted.
- `CapabilityExecution` and `ExecutionAuditLog` provide a bounded immutable audit trail of all capability activity.
- Task02.04 Codex production execution remains unconditionally disabled; the capability system is not an alternative Codex or unrestricted shell execution path.

## Test coverage

| Test class | Count | Focus |
|---|---|---|
| `PathValidatorTests` | 25 | Path traversal prevention, ADS, null bytes, extension allowlist, glob exclusions |
| `ApplicationRegistryTests` | 9 | Registry load, lookup, executable resolution, invalid entry filtering |
| `WindowsCapabilityTests` | 23 | Registry, policy, executor pipeline, error handling |
| `Phase05PersistenceTests` | 22 | Scheduler, reminder, workflow, approval lifecycle |
| Prior suite | 601 | Preserved from Phases 01–04 |

## Status

Phase 05 complete. 680/680 .NET tests pass, 15/15 JS tests pass. All NuGet vulnerability advisories resolved. No commit or push; owner acceptance pending.
