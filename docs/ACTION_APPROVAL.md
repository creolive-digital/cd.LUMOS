# Action approval

The action approval system controls access to L3 (Sensitive) capabilities. Each approval is a durable, single-use, cryptographically bound record. The raw token is never stored; only its SHA-256 hash is persisted.

## Overview

1. The owner (or an AI on the owner's behalf) requests an approval for a specific L3 capability on a specific device with specific arguments.
2. The owner reviews the pending request at `/approvals` and either approves or denies it.
3. On approval, Cloud generates a 32-byte CSPRNG token, stores only the SHA-256 hash, and returns the raw token to the owner once.
4. The owner supplies the token when submitting the capability via `POST /api/browser/capabilities/submit`.
5. `ActionApprovalCoordinator.ValidateAndConsumeAsync` verifies the token hash, checks all bindings, and atomically marks it consumed.
6. Only then is the capability dispatched to the Agent.

## ActionApproval entity

| Field | Type | Description |
|---|---|---|
| `Id` | Guid | Primary key. |
| `TokenHash` | string? | SHA-256 hash of the single-use token (hex string). Null while pending; set only on approval. |
| `CapabilityId` | string | Capability this approval is bound to. |
| `TargetDeviceId` | string | Device this approval is bound to. Case-insensitive. |
| `ArgumentsHash` | string | SHA-256 hash of the sorted key=value argument string. Binds approval to exact arguments; prevents substitution attacks. |
| `ResourceIdentifier` | string | Resource path/ID within the capability (e.g., workspace path, app ID). |
| `OperationName` | string | Operation name (e.g., `"capture"`, `"read"`, `"launch"`). |
| `Description` | string | Owner-visible description shown at the Approval Center before the owner decides. |
| `Status` | ApprovalStatus | `Pending`, `Approved`, `Denied`, `Expired`, or `Consumed`. |
| `RequestedAtUtc` | DateTimeOffset | UTC time of the approval request. |
| `ExpiresAtUtc` | DateTimeOffset | TTL expiry (default: 15 minutes from request time). |
| `DecidedAtUtc` | DateTimeOffset? | UTC time the owner approved or denied. |
| `ConsumedAtUtc` | DateTimeOffset? | UTC time the token was consumed by an execution. |
| `IsConsumed` | bool | Single-use enforcement flag. Set atomically on first use. |
| `ConsumedByExecutionId` | Guid? | Capability execution that consumed this approval. |

## ApprovalStatus lifecycle

```
Pending → Approved → Consumed
        → Denied
        → Expired  (if TTL passes before decision)
```

Transition to `Consumed` requires that `IsConsumed = false` at the time of the atomic consume operation. Any second attempt on the same token hash returns `ApprovalReplay`.

## Token generation and storage

```
rawToken  = 32 bytes from RandomNumberGenerator.Fill (cryptographically secure)
tokenHash = SHA256(UTF8(rawToken)) expressed as lowercase hex string
```

The raw token is returned to the owner exactly once (the `ApproveAsync` response). It is never logged, never stored, and never re-derivable from stored data.

## Argument binding

Arguments are hashed as:
```
canonical = sort by key → join as "key1=val1&key2=val2"
hash      = SHA256(UTF8(canonical)) expressed as lowercase hex string
```

This binds the approval to the exact argument set supplied at request time. Any argument change between request and execution causes `ApprovalDenied`.

## ActionApprovalCoordinator

| Method | Description |
|---|---|
| `RequestApprovalAsync` | Creates a `Pending` approval record. Returns the approval ID. |
| `ApproveAsync` | Generates a token, stores its hash, transitions to `Approved`. Returns the raw token once. |
| `DenyAsync` | Transitions to `Denied`. |
| `ValidateAndConsumeAsync` | Validates all bindings; atomically consumes. Returns `CapabilityErrorCode`. |
| `ListPendingAsync` | Returns all pending approvals for the owner UI. |

## TTL and expiry

The default TTL is 15 minutes from `RequestedAtUtc`. Requests older than their `ExpiresAtUtc` are rejected with `ApprovalExpired` even if the status is `Approved`.

## Database index

`LumosDbContext` defines a unique index on `TokenHash` allowing multiple NULL values (one per pending request), enforcing uniqueness only on non-null hashes (one hash = one record). This is required because SQLite and SQL Server treat multiple NULL values as distinct in UNIQUE indexes.

## Approval Center (UI)

The owner manages approvals at `/approvals`. Pending approvals show the `Description`, `CapabilityId`, `TargetDeviceId`, `OperationName`, and `ExpiresAtUtc` before the owner decides. The raw token is shown once after approval; the owner copies it and uses it in the capability submission.
