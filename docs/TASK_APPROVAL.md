# Task approval — Codex Task 02.04

Gemini may propose, never approve or launch. CodexReviewRequest contains TargetDeviceId, WorkspaceId, bounded Instruction, TimeoutSeconds and ReadOnlyReview kind. Cloud validates the assigned Agent's approved synthetic workspace, creates a unique ID and freezes UTC deadlines. Ownership derives from authenticated claims, stored separately.

Owner reads/reviews the exact proposal and POSTs CodexApproveRequest with identical Proposal and ConfirmReadOnlyReview=true. Any mutation, false confirmation, expired/foreign/unknown task or duplicate decision is rejected. A unique ApprovalId is consumed atomically before dispatch. No model approval/cancellation tool exists. Reviews may use Codex account allocation or incur charges; owner must understand this before approval.

```mermaid
sequenceDiagram
    actor Owner
    participant Gemini
    participant API as Owner API
    participant Store as Cloud task coordinator
    participant Agent
    participant Runtime
    Gemini->>Store: Opted-in proposal only
    Store-->>Gemini: AwaitingApproval metadata
    Owner->>API: GET exact owned proposal
    API-->>Owner: Device workspace kind instruction deadlines
    Owner->>API: Approve exact proposal and confirm
    API->>Store: Ownership expiry equality single-use checks
    Store->>Store: Reserve ApprovalId and Approved state
    Store->>Agent: Typed immutable approved dispatch
    API-->>Owner:202 without waiting for complete execution
    Agent->>Store: Correlated Queued
    Agent->>Runtime: Revalidate workspace expiry isolation
    alt Production unverified
        Runtime-->>Store: Failed IsolationUnverified, no process
    else Fake verified test
        Agent->>Store: Running
        Runtime-->>Store: Verified exit0 numeric result
    end
    Owner->>API: GET status or result
    API-->>Owner: Authoritative evidence
```

## Lifecycle

```mermaid
stateDiagram-v2
    [*] --> Proposed
    Proposed --> AwaitingApproval: Valid immutable proposal
    AwaitingApproval --> Approved: Exact Owner decision
    AwaitingApproval --> Rejected: Owner declines
    AwaitingApproval --> Cancelled: Owner cancels before dispatch
    AwaitingApproval --> TimedOut: Decision expired
    Approved --> Queued: Assigned Agent receipt
    Approved --> Failed: Definite refusal
    Approved --> Uncertain: Ambiguous delivery
    Queued --> Running: Authorized local runtime
    Queued --> Failed: Workspace isolation capacity or quarantine
    Queued --> Cancelled: Proven no start
    Queued --> TimedOut: Expired before start
    Running --> Succeeded: Exit0 valid completion result tree proof
    Running --> Failed: Definite process or output failure
    Running --> Cancelled: Confirmed owned termination
    Running --> TimedOut: Confirmed deadline termination
    Running --> Uncertain: Cannot establish termination
    Uncertain --> Cancelled: Later correlated terminal evidence
    Uncertain --> Succeeded: Later valid timely completion
    Uncertain --> Failed: Later definite failure
```

Proposed is a validation-stage enum; stored creation is atomic AwaitingApproval. Uncertain forbids replay/revival; the same assigned approval may reconcile terminal evidence. Approval expiry before dispatch is definite TimedOut; absolute expiry after dispatch is Uncertain, not invented termination. CancellationRequested records intent separately from proof. Completed work may win a cancellation race.

Reports require current authenticated device connection, assignment, exact task/approval/protocol, bounded UTC time and valid state/result. Success requires prior Running or uncertain reconciliation, timely report and exit/count/event bounds. Other devices/unknown tasks/contradictions cannot overwrite results. Device credentials cannot authorize Owner HTTP operations.

## Owner-only API

| Method/path | Input | Output/effect |
|---|---|---|
| GET /api/codex/{deviceId}/availability |safe registered ID |CodexDiscoveryResponse availability; no generation/auth query |
| GET /api/codex/{deviceId}/workspaces |device ID |approved IDs/labels/synthetic only, no paths |
| POST /api/codex/tasks |CodexReviewRequest |201 CodexTaskOutcome/AwaitingApproval, no launch |
| GET /api/codex/tasks/{taskId} |owned UUID |200 exact proposal/status/evidence; foreign/unknown404 |
| POST /api/codex/tasks/{taskId}/approve |exact Proposal plus ConfirmReadOnlyReview |202 consumed decision/dispatch, not success proof |
| POST /api/codex/tasks/{taskId}/reject |strict{} |200 Rejected or409 already decided |
| POST /api/codex/tasks/{taskId}/cancel |strict{} |202 approved-work intent;200 definite preapproval cancellation |
| GET /api/codex/tasks/{taskId}/result |owned UUID |200 numeric CodexResultResponse after success;409 otherwise |

All require Owner; Device403, missing/invalid401. Unknown JSON fields rejected;8192-byte HTTP/hub bounds preserved. Invalid request/workspace400; duplicate/invalid decision409; capacity429; offline/unavailable/uncertain503; caller cancellation499. Offline approval does not consume a decision. Duplicate approval never dispatches twice.

Owner can view bounded instructions to review approval. Gemini gets only task/device/workspace/state/code, never ApprovalId, full request, instruction, result/raw output or local content. Numeric owner result deliberately withholds detailed findings/source in this initial integration.

Cloud defaults128 retained tasks,120-second approval/600-second absolute expiry; Agent separately bounds queue/records. No database, durable audit/recovery/deduplication or restart-safe exactly-once. Lost approval HTTP reply may mean decision consumed: inspect state before action. Never infer nonexecution from restart or automatically resubmit. Live generation stays blocked by WORKSPACE_SECURITY regardless of approval. See CODE_REFERENCE_TASK_0204 and RUNBOOK.
