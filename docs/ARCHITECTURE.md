# Architecture — proposed, not implemented
```mermaid
flowchart TD
  M[Mobile PWA] -->|HTTPS / authenticated voice and text| C[ASP.NET Core cloud API]
  C --> G[Gemini Live / tool calling]
  C --> Q[(Task store and audit)]
  A[Windows user-session agent] -->|Outbound authenticated SignalR| C
  A --> T[Allowlisted tools]
  T --> X[Codex CLI in approved workspace]
```
## Responsibilities
- Lumos.Contracts: task envelopes, result/status DTOs, protocol version.
- Lumos.Cloud: user/device authentication, task orchestration, dispatch, audit, persistence.
- Lumos.Agent: outbound connection, validation, deduplication, execution, cancellation.
- Lumos.Mobile: PWA, voice/text UI, status and approval screens.
- Lumos.Brain: model adapter and structured tool requests; never directly executes OS actions.
- Lumos.Codex: bounded process adapter, approved workspace and output capture.
- Lumos.Tests: unit and integration tests.

## Task lifecycle
Queued -> Dispatched -> Running -> Succeeded / Failed / Cancelled / Expired. Acknowledgment and result are separate; disconnect does not establish failure. Unknown outcome must be reconciled before retrying a side-effecting operation. Use unique task IDs, expiry and deduplication. Model output is untrusted; policy validation happens outside the model at both cloud and agent boundaries.

## Initial storage
In-memory task state only for local Phase 1 spike, explicitly not durable. Add PostgreSQL before promising restart-safe tasks. No vector database until memory retrieval requires it.
