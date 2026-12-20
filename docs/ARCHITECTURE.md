# Architecture — implemented foundation and proposed runtime

## Implemented foundation (2026-12-20)

`Lumos.slnx` contains three production projects under `src/` and one test project under `tests/`, all targeting `net10.0` with C# 14. Each project explicitly enables nullable analysis and implicit usings. Each production project generates its own XML documentation file.

| Project | Implemented responsibility | Project references |
|---|---|---|
| Lumos.Contracts | Empty shared class library; reserves the transport-independent contract boundary | None |
| Lumos.Cloud | Empty ASP.NET Core Web API host; default HTTP loopback port 5140; no application routes | Lumos.Contracts |
| Lumos.Agent | Console executable; writes a fixed foundation message and exits | Lumos.Contracts |
| Lumos.Tests | xUnit dependency-boundary theory with four cases | Lumos.Cloud, Lumos.Agent, Lumos.Contracts |

Cloud and Agent do not reference each other. Contracts does not depend on either executable. Tests read checked-in project metadata to guard the declared reference graph, including references that an empty assembly would not emit. See CODE_REFERENCE for exact signatures and dependencies, and DECISIONS ADR-007 through ADR-010 for rationale.

The owner narrowed the active task to solution foundation. The original Phase 01 transport plan below remains proposed. No task state, protocol messages, hub, authentication, tools, model integration, background agent, mobile project or infrastructure deployment is implemented.

## Proposed runtime architecture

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
Proposed for the later local connectivity slice: in-memory task state only, explicitly not durable. Foundation currently has no task store. Add PostgreSQL before promising restart-safe tasks. No vector database until memory retrieval requires it.
