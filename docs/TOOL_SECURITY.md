# Tool security — Task 02.03

## Day09 current boundary

Browser Task03.02 now rejects both EnableTools and EnableCodexTools at the browser endpoint before provider invocation. Browser tool discovery returns an empty list until authoritative execution evidence can be displayed. Existing bearer Owner tooling and production Codex denial are unchanged.

## Task02.04 — proposals are not approval

Codex declarations require a second explicit Owner opt-in; no approval/cancellation/implementation tool exists. ProposalOnly creates an immutable task awaiting a dedicated Owner API decision. Exact echo, UTC expiry, task/device/workspace/kind/instruction binding and single-use approval are enforced in application code. Device credentials cannot access Owner routes; assigned current device/approval correlation protects reports.

Agent revalidates allowlist/wire/expiry/isolation before runner; production isolation always denies generation. No config/API flag bypasses it. The fixed process candidate uses no shell/remote flags/inherited keys; output is bounded and numeric only. This does not establish profile/registry confidentiality or whole-tree containment: WORKSPACE_SECURITY records unresolved acceptance gates. No actual source review or real authenticated generation.

Gemini receives only Codex IDs/capabilities/workspace labels/state/code, never raw output/source/results/full instructions/approval. Status is authoritative application evidence, not prose. Uncertain termination quarantines further Agent execution; reconnect reports state only. See TASK_APPROVAL/CODEX_RUNTIME for diagrams and limits; prior two-tool/no-Codex notes remain historical.

## Authorization flow

HTTP claims create ConversationCaller and ToolExecutionContext; body/model arguments never confer privilege. The store separately checks session ownership. Only authenticated Owner plus explicit enableTools:true advertises tools. Device tokens cannot discover tools or access conversation APIs. The plain-owner-string SendAsync overload cannot opt in.

```mermaid
flowchart TD
    R[Message] --> A{Authenticated Owner}
    A -->|No| X[401 or 403]
    A -->|Yes| S{Owned active session and resource limits}
    S -->|No| Y[Safe error no tool]
    S -->|Yes| O{Explicit opt in}
    O -->|No| T[Text only]
    O -->|Yes| D[Policy-filtered declarations]
    D --> M[Structured model proposal]
    M --> V{Known name closed arguments expiry Owner policy}
    V -->|No| J[Rejection metadata]
    V -->|Yes| C{Cache and budgets}
    C -->|Duplicate| E[Reuse evidence without dispatch]
    C -->|Conflict or limit| J
    C -->|New| B[Audit reserve and typed execution]
    B --> P{Actual correlated verified result}
    P -->|Yes| K[Completed evidence]
    P -->|No| U[Explicit safe non-success or uncertain]
```

OwnerToolAuthorizationPolicy requires authenticated Owner, safe server owner ID, nonempty conversation/operation GUIDs, bounded future UTC expiry, allowlisted known registration, Owner role and ReadOnly risk. CloudToolExecutor checks policy again, then the server credential map. This is a trusted in-process application boundary, not a malicious-plugin sandbox.

## Authoritative state

ToolExecutionMetadata contains only operation/invocation IDs, known tool name or null, valid target or null, task correlation or null, enum status/code and nonnegative elapsed milliseconds. Unknown model names, raw arguments/outputs/exceptions, credentials, connection IDs and opaque provider metadata are absent.

```mermaid
stateDiagram-v2
    [*] --> Rejected: Permission arguments identity conflict or budget
    [*] --> Cancelled: Proven cancellation before dispatch
    [*] --> TimedOut: Expired before dispatch
    [*] --> Executing: Validated authorized audited reserved
    Executing --> Completed: Verified typed result
    Executing --> Offline: Target disconnected
    Executing --> Failed: Definite task failure or invalid output
    Executing --> Rejected: Unsupported identity or definite dispatch refusal
    Executing --> TimedOut: Verified task expiry
    Executing --> Cancelled: Proven no reservation
    Executing --> Uncertain: Ambiguous delivery cancellation or timeout
    Completed --> [*]
    Offline --> [*]
    Failed --> [*]
    Rejected --> [*]
    TimedOut --> [*]
    Cancelled --> [*]
    Uncertain --> [*]
```

Executing exists in internal audit only; exposed in-flight reconciliation becomes Uncertain/DeliveryUncertain. Reserved task correlation is retained if a response wait cancels. Uncertain never means completed. Deadline races may yield definite expiry or uncertainty; cancellation cannot retract delivered work or charges.

DevicesListed proves only a registry snapshot. PongVerified requires original task, assigned authenticated device/current connection, accepted state/expiry, matching protocol/task/target, Succeeded/None and exact pong. Model prose, HTTP200 and provider success prove none of this. A later model failure does not erase actual evidence.

## Threat controls

| Threat | Enforced application boundary |
|---|---|
| Prompt injection asks for shell or new privileges | Two compiled read-only registrations; no prose parser, shell executor or remote registration |
| Unknown/model-generated name | Exact lookup; no dispatch; unrecognized name not reflected |
| Extra/duplicate JSON fields, nested program or command | Closed schema/type/property count and device-ID validation |
| Device forges another device's result | Existing authenticated identity/assignment/current connection/state/protocol/UTC checks |
| Model supplies functionResponse or executableCode | Adapter rejects these shapes; model text cannot create execution metadata |
| Tool-result injection | Only bounded valid IDs/flags or exact typed pong; validate output before provider continuation |
| Duplicate/changed call, cancellation or provider failure | Canonical request cache and call-ID consistency; reserve before I/O; never replay tools |
| Parallel/endless calls | Reject batch before any execution; hard3 executions/4 rounds plus deadlines |
| Quota/billing restrictions | Existing singleton policy hold, throttle/circuit/cooldown; no alternate project evasion |
| Thought/signature leakage | Private bounded ephemeral protocol, JsonIgnore/redacted diagnostics and exclusion tests |
| Resource flooding | Bounded sessions/gates/history/transcript/audit4096/task4096; trusted immutable registry |

No automatic PC file/system data collection occurs. enableTools:true permits the explicitly requested minimal connectivity/ping result to reach the selected model provider. Clients must treat prose and output as untrusted data and use metadata for indicators. A model can still make a false claim in ordinary text; no application execution success flag accompanies it without evidence.

## Preserved limitations

Loopback HTTP/static high-entropy header credentials are isolated local-development controls, not production identity. User environment variables are not an encrypted vault; local same-user processes may access them and managed strings cannot promise erasure. Actual owner credentials were not read/modified. Remote use requires TLS, production identity and secret storage.

Sessions/provider hold/usage/tasks/audit are volatile. The cache lasts one logical message; deliberate resubmission after lost HTTP response creates a new operation. No durable deduplication, recovery, persistent memory, exactly-once HTTP, hard spending cap or durable audit exists. The bounded audit evicts old records; eviction never permits redispatch. Task slots4096 are not reclaimed until restart. Polling every20 ms is deadline-bounded; no recovery worker exists.

Fake provider tests prove policy/transport, not current Gemini model behavior or availability. Owner live AI-tool verification remains pending. No shell, filesystem modification, desktop control, Codex, voice, database, PWA, public listener or deployment is included. See [RUNBOOK](RUNBOOK.md) and [exact catalog](CODE_REFERENCE_TASK_0203.md).
