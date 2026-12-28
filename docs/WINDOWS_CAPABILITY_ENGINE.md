# Windows capability engine

The Windows capability engine is the execution layer that handles owner-initiated PC control requests. It runs entirely within the Agent process and is isolated from Cloud and Brain; the Cloud layer only dispatches requests and collects results.

## Architecture

```
[Owner browser] → [Cloud BrowserCapabilityEndpoints]
                → [CapabilityCoordinator.SubmitAsync]
                → [SignalR → AgentHub → Agent]
                → [WindowsCapabilityExecutor.ExecuteAsync]
                   → [WindowsCapabilityPolicy.CheckAsync]
                   → [WindowsCapabilityRegistry.GetCapability]
                   → [IWindowsCapability.ExecuteAsync]
                → [CapabilityResult → AgentHub → CapabilityCoordinator.Report]
                → [Browser polls GET /api/browser/capabilities/execution/{requestId}]
```

All types live in `src/Lumos.Windows/`.

## Permission levels

| Level | Name | Approval required | Description |
|---|---|---|---|
| L1 | ReadOnly | No | Read-only system information queries (CPU, memory, uptime, battery, agent health). No side effects. |
| L2 | Controlled | No (owner auth required) | Controlled actions with limited scope: application launch/close, file read within approved workspaces. |
| L3 | Sensitive | Yes (single-use token) | High-sensitivity operations: screen capture, file write. Owner must explicitly approve each individual request before execution. |
| L4 | Restricted | Permanently blocked | Reserved. L4 capabilities are unconditionally rejected by `WindowsCapabilityPolicy`; there is no enable path in this codebase. |

## Request lifecycle

1. **Submit** — `BrowserCapabilityEndpoints` creates a `CapabilityRequest` (Guid RequestId, ExpiresAtUtc = now+5 min) and calls `CapabilityCoordinator.SubmitAsync`.
2. **Validate** — `CapabilityProtocol.Validate` checks: non-empty CapabilityId and TargetDeviceId, valid RequestId, ExpiresAtUtc in future (30-second clock skew tolerance), ProtocolVersion matches.
3. **Dispatch** — `CapabilityCoordinator` looks up the target device's SignalR connection and sends `ReceiveCapabilityRequest` with a 5-second deadline.
4. **Policy check** — `WindowsCapabilityPolicy.CheckAsync` validates: protocol integrity, capability registered, capability available, permission level not L4, approval token present if L3.
5. **Execute** — `WindowsCapabilityExecutor` calls `IWindowsCapability.ExecuteAsync` with a 30-second `CancellationToken` deadline.
6. **Result** — Agent sends `CapabilityResult` back to Cloud via `AgentHub.ReportCapabilityResult`. Cloud records the result in `CapabilityCoordinator._inflight`.
7. **Poll** — Browser polls `GET /api/browser/capabilities/execution/{requestId}` until status is terminal or the request expires.

## Error codes

| Code | Meaning |
|---|---|
| `None` | Success. |
| `CapabilityNotFound` | No capability with the given ID is registered on the target device. |
| `PolicyDisabled` | L4 capability or coordinator at capacity (1024 in-flight). |
| `HardwareUnavailable` | Capability is registered but reports `IsAvailable = false`. |
| `ApprovalRequired` | L3 capability was requested without an approval token. |
| `ApprovalDenied` | Approval token was invalid, expired, or bound to a different operation. |
| `ApprovalExpired` | The approval has passed its TTL. |
| `ApprovalReplay` | The approval token was already consumed. |
| `InvalidArguments` | Protocol validation failed or duplicate RequestId. |
| `ExecutionTimeout` | Capability execution exceeded 30 seconds. |
| `AgentOffline` | Target device has no active SignalR connection. |
| `AgentError` | Capability threw an unexpected exception; details are logged server-side, not returned. |

## Stale request expiry

`CapabilityCoordinator.Refresh()` is called on every `Get` or `Recent` access. If a request is in `Dispatched` or `Running` status and its `ExpiresAtUtc` has passed, it is transitioned to `Expired` in memory. The in-flight map has a 1024-entry cap; when reached, `SubmitAsync` returns `PolicyDisabled`.

## Adding a new capability

1. Implement `IWindowsCapability` in `src/Lumos.Windows/`.
2. Assign a stable `CapabilityId` string (e.g., `"category.action"`), a `PermissionLevel`, and set `IsAvailable` based on hardware/OS conditions.
3. Throw `CapabilityException(CapabilityErrorCode, message)` for known failures; let unexpected exceptions propagate (the executor catches them and returns `AgentError`).
4. Register the implementation in `WindowsServiceExtensions.AddWindowsCapabilities()`.
5. Add the capability to `docs/CAPABILITY_REGISTRY.md`.
6. Add tests in `WindowsCapabilityTests.cs`.
