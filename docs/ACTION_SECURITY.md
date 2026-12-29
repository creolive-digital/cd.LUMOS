# Action security

Security model for PC control actions. This document consolidates the security constraints from the capability engine, approval system, and execution audit trail.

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
| Cross-session token theft | `RequesterSessionIdHash` binds the token to the browser session that requested it. A different session's consume attempt returns `ApprovalDenied`. Validated via `CryptographicOperations.FixedTimeEquals`. |
| Post-logout token use | Session binding enforced at consume time; token is unusable after logout invalidates the session. |
| Approval token interception | Tokens are 32-byte CSPRNG; only the SHA-256 hash is stored. The raw token is transmitted once over TLS. |
| AI-generated command injection | Arguments are bounded string dictionaries. No shell interpolation, no expression evaluation, no executable content. |
| Prompt injection via file content | The file assistant capability never forwards file content to Gemini. |
| AI workflow claiming execution succeeded | Capability results are reported by the Agent via SignalR and polled from Cloud's in-memory snapshot. An AI response alone is never treated as proof of execution. |
| Secure desktop capture (UAC prompts) | `ScreenCaptureCapability` checks for `Winlogon` desktop and blocks capture. |
| Capability denial-of-service | In-flight cap: 1024 concurrent requests. Dispatch timeout: 5 seconds. Execution timeout: 30 seconds. |
| Stale approvals enabling future unauthorized actions | 15-minute TTL on approvals. `ExpiresAtUtc` is checked on every validate-and-consume call. |
| L3 capabilities in automated workflows | `WorkflowExecutionEngine.ParseAndValidateSteps` blocks any step whose `CapabilityId` starts with `screen.` (and all L3 prefixes). Automated workflows cannot supply pre-staged approval tokens. |

## Permission level summary

| Level | Name | Additional requirement | Use |
|---|---|---|---|
| L1 | ReadOnly | None | System info, battery, agent health |
| L2 | Controlled | Owner browser session | App launch/close, file read |
| L3 | Sensitive | Single-use session-bound approval token | Screen capture |
| L4 | Restricted | Permanently blocked | (none registered) |

## Session binding (Phase 06)

When an approval is requested via the browser, `BrowserApprovalEndpoints` extracts the `session-id` claim from the authenticated browser session, computes `HashSessionId(sessionId)` (SHA-256 hex), and stores it as `RequesterSessionIdHash` on the `ActionApproval` record.

At consume time, `ValidateAndConsumeAsync` re-hashes the current session's ID and verifies it matches using `CryptographicOperations.FixedTimeEquals` (constant-time comparison). Mismatch returns `ApprovalDenied`.

If `RequesterSessionIdHash` is null (legacy/non-browser context), session binding is skipped.

## Argument binding

Arguments are hashed as:
```
canonical = sort by key → join as "key1=val1&key2=val2"
hash      = SHA256(UTF8(canonical)) expressed as lowercase hex
```

Any argument change between request and execution returns `ApprovalDenied`.

## Audit trail

Every capability execution is recorded in `CapabilityExecution` with:
- `CapabilityId`, `TargetDeviceId`, `ArgumentsJson` (bounded, no credentials)
- `Status`, `ErrorCode`
- `ApprovalTokenHash` (for L3 executions — hash only, never raw token)
- `InitiatorType` (`"owner"`, `"scheduler"`, or `"workflow"`)
- `RequestedAtUtc`, `CompletedAtUtc`, `ElapsedMs`

## Codex production gate

`WindowsCapabilityExecutor` only calls `IWindowsCapability.ExecuteAsync` for registered, compiled capabilities. There is no code-generation, shell-execution, or dynamic capability registration path. The Task 02.04 Codex production execution block remains unconditionally in force.

## No automatic actions

No capability is executed without an explicit owner request or a pre-configured scheduled task created by the owner. Cloud does not trigger capability executions in response to Gemini outputs directly.
