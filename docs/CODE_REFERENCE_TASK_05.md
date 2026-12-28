# Code reference — Phase 05 (Tasks 05.01–05.09)

Advanced PC Control, Action Engine and Automation.

---

## Lumos.Windows — `src/Lumos.Windows/`

New project added in Phase 05. Project reference: `Lumos.Contracts` only. Architecture tests verify `Agent → Windows` and `Windows → Contracts`.

---

### `IWindowsCapability` (interface)

Path: `Capabilities/IWindowsCapability.cs`

| Member | Type | Description |
|---|---|---|
| `CapabilityId` | string | Stable identifier (e.g. `"screen.capture"`). |
| `DisplayName` | string | Owner-visible name. |
| `Category` | string | Grouping category. |
| `PermissionLevel` | `CapabilityPermissionLevel` | L1–L4. |
| `IsAvailable` | bool | Hardware/OS availability at registration time. |
| `UnavailableReason` | string? | Null if available. |
| `ExecuteAsync` | `Task<string>` | Returns bounded JSON payload or throws `CapabilityException`. 30-second hard timeout enforced by executor. |

---

### `CapabilityException` (sealed class)

Path: `Capabilities/IWindowsCapability.cs`  
Constructor: `(CapabilityErrorCode code, string message)`  
Property: `ErrorCode` — allowed error code without sensitive detail. Exception message is logged server-side, never returned to the caller.

---

### `WindowsCapabilityRegistry` (sealed class)

Path: `Capabilities/WindowsCapabilityRegistry.cs`  
Implements: `ICapabilityRegistry`  
Constructed from `IEnumerable<IWindowsCapability>`. Builds an immutable case-insensitive dictionary keyed by `CapabilityId`.

| Method | Returns | Description |
|---|---|---|
| `GetCapability(id)` | `IWindowsCapability?` | Null if not found. |
| `GetAll()` | `IReadOnlyList<CapabilityDescriptor>` | All registered descriptors. |
| `IsRegistered(id)` | bool | — |

---

### `WindowsCapabilityPolicy` (sealed class)

Path: `Capabilities/WindowsCapabilityPolicy.cs`  
Implements: `ICapabilityPolicy`

`CheckAsync(request, ct)` → `CapabilityErrorCode`. Order of checks:
1. Protocol validation (`CapabilityProtocol.Validate`)
2. Capability registered
3. Capability available (`IsAvailable`)
4. L4 → always `PolicyDisabled`
5. L3 without `ApprovalToken` → `ApprovalRequired`
6. Returns `None` on pass

---

### `WindowsCapabilityExecutor` (sealed class)

Path: `Capabilities/WindowsCapabilityExecutor.cs`  
Implements: `ICapabilityExecutor`

`ExecuteAsync(request, ct)` → `CapabilityResult`. Sequence:
1. `policy.CheckAsync` — deny path returns `CapabilityStatus.Failed` without calling the capability.
2. `registry.GetCapability`
3. `cap.ExecuteAsync` with 30-second linked `CancellationToken`.
4. `CapabilityException` → `CapabilityStatus.Failed` + error code.
5. `OperationCanceledException` → `ExecutionTimeout`.
6. All other exceptions → `AgentError` (details logged, never surfaced).

`GetDescriptors()` → `registry.GetAll()`.

---

### `CapabilityExecutionContext` (record)

Path: `Capabilities/ExecutionContext.cs`  
Properties: `RequestId` (Guid), `TargetDeviceId` (string). Passed to `IWindowsCapability.ExecuteAsync`.

---

### System capabilities — `src/Lumos.Windows/System/`

All L1 ReadOnly. All registered as singletons via `WindowsServiceExtensions.AddWindowsCapabilities()`.

| Class | CapabilityId | Description |
|---|---|---|
| `SystemInfoCapability` | `system.info` | CPU name, cores, OS version, memory totals, uptime. WMI. |
| `BatteryCapability` | `system.battery` | Battery presence, percent, charge state. `GetSystemPowerStatus` Win32 API. |
| `AgentHealthCapability` | `agent.health` | Agent PID, start time, working set, thread count, .NET version, device ID. |

---

### Application capabilities — `src/Lumos.Windows/Applications/`

| Class | CapabilityId | Level |
|---|---|---|
| `ListApplicationsCapability` | `apps.list` | L2 |
| `ApplicationStatusCapability` | `apps.status` | L2 |
| `LaunchApplicationCapability` | `apps.launch` | L2 |
| `CloseApplicationCapability` | `apps.close` | L2 |

**`ApplicationRegistry`** (sealed class): loads `config/applications.json` at startup. `ResolveExecutable(appId)` → first path in `ExecutablePaths` where `File.Exists` = true, or `null`.

**`ApplicationDescriptor`**: `Id`, `DisplayName`, `ExecutablePaths`, `SupportedOperations`, `LaunchPermissionLevel`, `ClosePermissionLevel`, `ApprovedArgTemplates`.

---

### File assistant capabilities — `src/Lumos.Windows/Files/`

| Class | CapabilityId | Level |
|---|---|---|
| `ListWorkspacesCapability` | `files.workspaces` | L2 |
| `ListDirectoryCapability` | `files.list` | L2 |
| `ReadFileCapability` | `files.read` | L2 |
| `FileMetadataCapability` | `files.metadata` | L2 |
| `SearchFilesCapability` | `files.search` | L2 |

**`WorkspaceRegistry`** (sealed class): loads `config/workspaces.json` at startup.

**`WorkspaceDescriptor`**: `Id`, `DisplayName`, `LocalPath`, `AllowedExtensions`, `ExcludedPatterns`, `AllowWrite`.

**`PathValidator`** (static class): `Validate(requestedPath, approvedRoot)` → canonical path or `PathValidationException`. `IsExtensionAllowed(filePath, allowedExtensions)`. `IsExcluded(fileName, excludedPatterns)`.

**`PathValidationException`** (sealed class): `(string message)`. Mapped to `InvalidArguments` by executor.

---

### Screen capability — `src/Lumos.Windows/Screen/`

**`ScreenCaptureCapability`** (sealed class): CapabilityId `screen.capture`, Level L3Sensitive.  
Constants: `MaxDimension = 2560`, `MaxOutputBytes = 5 * 1024 * 1024`.  
Arguments: `displayIndex` (default 0), `maxWidth` (100–2560), `quality` (20–95).  
Returns JSON `{ captured, format, imageBase64, metadata }`.  
`IsSecureDesktopActive()` checks `GetUserObjectInformationW` for `"Winlogon"` or `"Screen-saver"` desktop; blocks capture if active.

---

### `WindowsServiceExtensions` (static class)

Path: `WindowsServiceExtensions.cs`

`AddWindowsCapabilities(services, appRegistryConfigPath?, workspaceRegistryConfigPath?)` — registers all capabilities, registries, policy, and executor as singletons. Registries load synchronously with 10-second timeout during DI build.

---

## Lumos.Persistence — Phase 05 additions

### New entities

| Entity | Table | Description |
|---|---|---|
| `ScheduledTask` | `ScheduledTasks` | Durable scheduled capability execution. |
| `Reminder` | `Reminders` | In-app notification at a specified time. |
| `WorkflowDefinition` | `WorkflowDefinitions` | Ordered capability step sequence. |
| `WorkflowExecution` | `WorkflowExecutions` | One execution attempt of a workflow. |
| `WorkflowStepExecution` | `WorkflowStepExecutions` | Per-step execution record within a workflow. |
| `CapabilityExecution` | `CapabilityExecutions` | Durable record of a single capability execution attempt. |
| `ExecutionAuditLog` | `ExecutionAuditLogs` | Append-only audit log for execution lifecycle events. |
| `ActionApproval` | `ActionApprovals` | Single-use L3 approval record. UNIQUE index on `TokenHash` allowing multiple NULLs. |

### New repositories

| Interface | Implementation | Key method |
|---|---|---|
| `ISchedulerRepository` | `SchedulerRepository` | `GetDueTasksAsync(now, limit, ct)`, CRUD for `ScheduledTask` and `Reminder` |
| `IWorkflowRepository` | `WorkflowRepository` | CRUD for `WorkflowDefinition`, `WorkflowExecution` |
| `ICapabilityExecutionRepository` | `CapabilityExecutionRepository` | `CreateAsync`, `GetAsync`, `ListRecentAsync` |
| `IActionApprovalRepository` | `ActionApprovalRepository` | `CreateAsync`, `ApproveAsync`, `DenyAsync`, `ConsumeAsync`, `GetByTokenHashAsync` |

### NuGet security overrides (Task 05.01)

Added direct `PackageReference Include` in `Lumos.Persistence.csproj` to pin vulnerable transitives:
- `SQLitePCLRaw.lib.e_sqlite3` / `bundle_e_sqlite3` / `core` / `provider.e_sqlite3` → 2.1.14
- `System.Security.Cryptography.Pkcs` → 10.0.16
- `System.Security.Cryptography.Xml` → 10.0.16

---

## Lumos.Cloud — Phase 05 additions

### `ActionApprovalCoordinator` (sealed class)

Path: `ActionApprovalCoordinator.cs`  
Injected: `IServiceScopeFactory`, `TimeProvider`, `ILogger`.

| Method | Returns | Description |
|---|---|---|
| `RequestApprovalAsync(capId, deviceId, args, resource, operation, description, ct)` | `Guid` | Creates a `Pending` approval record. |
| `ApproveAsync(id, ct)` | `(string? Token, string? Error)` | Generates CSPRNG token; stores SHA-256 hash only. Returns raw token once. |
| `DenyAsync(id, ct)` | `bool` | Transitions to `Denied`. |
| `ValidateAndConsumeAsync(rawToken, capId, deviceId, args, resource, operation, ct)` | `(Guid? ApprovalId, CapabilityErrorCode)` | Validates all bindings; atomically consumes. |
| `ListPendingAsync(ct)` | `IReadOnlyList<ActionApproval>` | Pending approvals for owner UI. |

Token: 32 bytes `RandomNumberGenerator.Fill` → `Convert.ToBase64String`. Hash: `SHA256(UTF8(token))` → lowercase hex. Arguments hash: sorted `key=value&...` → `SHA256` → lowercase hex.

### New browser endpoints

| Class | Route prefix | Description |
|---|---|---|
| `BrowserCapabilityEndpoints` | `/api/browser/capabilities` | Capability listing, dispatch, execution polling |
| `BrowserApprovalEndpoints` | `/api/browser/approvals` | Approval CRUD and owner decisions |
| `BrowserWorkflowEndpoints` | `/api/browser/workflows` | Workflow definition CRUD and execution history |
| `BrowserSchedulerEndpoints` | `/api/browser/scheduler` | Scheduled task and reminder CRUD |

---

## Lumos.Mobile — Phase 05 additions

### `LumosBottomNavigation.razor`

Added `<AuthorizeView><Authorized>` section with a `pc-controls-navigation` secondary nav. Nine NavLinks for Phase 05 pages: `/pc-status`, `/applications`, `/workspaces`, `/reminders`, `/workflows`, `/executions`, `/capability-settings`, `/screenshot`, `/approvals`.
