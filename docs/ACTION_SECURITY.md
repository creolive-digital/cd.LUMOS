# Action security

Security model for Phase 05 PC control actions. This document consolidates the security constraints from the capability engine, approval system, and execution audit trail.

## Threat model

| Threat | Control |
|---|---|
| Unauthorized capability execution | All capability endpoints require `BrowserOwner` authentication. |
| Arbitrary process execution | Only registry-listed applications with pre-approved argument templates may be launched. |
| Directory traversal via file paths | `PathValidator` 8-step pipeline with canonical prefix check and reparse-point detection. |
| Symlink escape from workspace | `PathValidator` reparse-point check on every path segment within the workspace root. |
| Screenshot without owner knowledge | `screen.capture` is L3: requires a single-use, bound approval token before each capture. |
| Token replay | Approval tokens are single-use. `IsConsumed` is set atomically; replay returns `ApprovalReplay`. |
| Token substitution (different capability) | `ArgumentsHash` binds the token to the exact (capabilityId, targetDeviceId, arguments) tuple at request time. |
| Approval token interception | Tokens are 32-byte CSPRNG; only the SHA-256 hash is stored. The raw token is transmitted once over the loopback HTTPS connection. |
| AI-generated command injection | Arguments are bounded string dictionaries. No shell interpolation, no expression evaluation, no executable content. |
| Prompt injection via file content | The file assistant capability never forwards file content to Gemini. File content is returned to the browser caller, not injected into the AI context. |
| AI workflow claiming execution succeeded | Capability results are reported by the Agent via SignalR and polled by the browser from the Cloud's in-memory snapshot. An AI response alone is never treated as proof of execution. |
| Secure desktop capture (UAC prompts) | `ScreenCaptureCapability` checks for `Winlogon` desktop and blocks capture. |
| Capability denial-of-service | In-flight cap: 1024 concurrent requests. Dispatch timeout: 5 seconds. Execution timeout: 30 seconds. |
| Stale approvals enabling future unauthorized actions | 15-minute TTL on approvals. `ExpiresAtUtc` is checked on every validate-and-consume call. |

## Permission level summary

| Level | Name | Additional requirement | Use |
|---|---|---|---|
| L1 | ReadOnly | None | System info, battery, agent health |
| L2 | Controlled | Owner browser session | App launch/close, file read |
| L3 | Sensitive | Single-use approval token | Screen capture |
| L4 | Restricted | Permanently blocked | (none registered) |

## What L3 approval tokens do NOT protect against

- An approval binds to `capabilityId`, `targetDeviceId`, and `argumentsHash`. It does not bind to a session identifier, timestamp, or IP address. Any bearer of the token (within the loopback-only HTTPS surface) can redeem it.
- Approval tokens are transmitted in HTTP request bodies over the loopback interface (`127.0.0.1`). The loopback constraint is enforced by the Cloud server's Kestrel listener binding; it is not an application-layer check.
- Approval decisions are stored in the SQLite database. Database compromise allows historical decision records to be read but not token recovery (only hashes are stored).

## Audit trail

Every capability execution is recorded in `CapabilityExecution` with:
- `CapabilityId`, `TargetDeviceId`, `ArgumentsJson` (bounded, no credentials)
- `Status`, `ErrorCode`
- `ApprovalTokenHash` (for L3 executions — hash only, never raw token)
- `InitiatorType` (`"owner"`, `"scheduler"`, or `"workflow"`)
- `RequestedAtUtc`, `CompletedAtUtc`, `ElapsedMs`
- FK links to `WorkflowExecution` and `ScheduledTask` where applicable

Audit records are appended by `CapabilityExecutionRepository` and are not modifiable after creation.

## Codex production gate

The Phase 05 capability engine is **not an alternative path to execute raw AI-generated code**. `WindowsCapabilityExecutor` only calls `IWindowsCapability.ExecuteAsync` for registered, compiled capabilities. There is no code-generation, shell-execution, or dynamic capability registration path. The Task 02.04 Codex production execution block remains unconditionally in force.

## No automatic actions

No capability is executed automatically without an explicit owner request or a pre-configured scheduled task created by the owner. Cloud does not trigger capability executions in response to Gemini outputs directly; Gemini outputs are proposals that the owner reviews before execution.
