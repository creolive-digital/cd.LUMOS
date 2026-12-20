# Development tracker
Current evidence (2026-12-20): foundation reviewed for Task 02 authorization; authenticated local connectivity implemented and verified, final owner review pending. Estimates below remain historical planning ranges, not guarantees.

| Phase | Deliverable | Target effort (days) | Status | Evidence / actual |
|---|---|---:|---|---|
| 00 | Planning and starter documentation | — | Draft ready | This pack; owner review pending |
| 01 | Foundation and authenticated local API/agent; no VPS work | 1–2 | Task 02 verified; owner exit review pending | Build 0 warnings/errors; 45 tests pass; real WebSocket and separate-process correlated pong |
| 02 | Gemini tools and constrained Codex | 1–2 | Not started | — |
| 03 | Mobile PWA and voice | 2–3 | Not started | — |
| 04 | Desktop/browser automation | 3–5 | Not started | — |
| 05 | Durable tasks, memory, reminders | 2–4 | Not started | — |
| 06 | UI/branding polish | 1–2 | Not started | — |
| 07 | Security, deployment, end-to-end tests | 2–3 | Not started | — |

Total estimated implementation effort: 12–21 development days; 21-day target is provisional. Early demo around day 5 is a stretch target for text, safe PC tools and basic voice/Codex integration; full voice reliability and automation may take longer.

## Daily metrics
Record planned hours, actual hours, completed acceptance criteria, test evidence, blockers and next action. Completion percentage = verified acceptance criteria / total defined criteria; do not use time elapsed as progress. Later phases need detailed acceptance criteria before reporting an overall percentage.

## Phase entry template
Phase / owner / start / target / actual finish / status / acceptance criteria / evidence / blockers / next step.

## Phase 01 — historical foundation evidence

Owner: repository owner; implementation: coding agent. Start and verification date: 2026-12-20. Actual hours and deadline were not measured; phase finish is not declared.

| Current task acceptance criterion | Result | Evidence |
|---|---|---|
| All four required projects | Verified | `dotnet sln Lumos.slnx list` lists Cloud, Agent, Contracts and Tests |
| Correct project references | Verified | Four cases in `ProjectStructureTests.ProjectReferencesRespectLayerBoundaries` pass |
| Successful solution build | Verified | `dotnet build Lumos.slnx --no-restore`: 0 warnings, 0 errors |
| All current tests pass | Verified | `dotnet test Lumos.slnx --no-build --no-restore --logger 'console;verbosity=normal'`: 4 passed, 0 failed, 0 skipped |
| Documentation updated | Implemented; owner review pending | README and specification, architecture, reference, concepts, decisions, runbook, journal, phase and tracker updated |
| Existing branding preserved | Verified | Logo SHA-256 unchanged; tracked asset absent from diff |

Five criteria have executable/file evidence; documentation has been updated and awaits owner review. No overall phase completion percentage is asserted. Authentication, ping, validation, offline/reconnect tests and owner phase exit approval are unverified. No blocking implementation issue was observed. Exact SDK pin needs 10.0.404 installed; the architecture tests require the source checkout. CLI version differed from the supplied environment (observed 0.179.0). Next: owner reviews foundation diff and the pending connectivity exit criteria; no next phase was started.

## Phase 01 / Task 02 evidence

| Acceptance criterion | Verified evidence |
|---|---|
| Baseline rechecked before changes | Build 0 warnings/errors and original four architecture cases pass |
| New source builds cleanly | Debug/net10.0 build 0 warnings/errors |
| Existing/new tests pass | 45 passed, 0 failed, 0 skipped; real socket tests included; TRX under ignored artifacts/task02 |
| Authenticated ping and correlation | Real AgentRuntime/WebSocket test and separate Cloud/Agent process verification return pong with matching IDs |
| Reject unauthorized/invalid work | HTTP/hub 401/403; malformed/unsupported 400; duplicate 409; expired 410; offline 503; assignment/state tests |
| Offline/reconnect/cancellation | Cloud socket restart/re-registration/new ping; prior execution count unchanged; connected and initial-retry cancellation |
| Documentation and source hygiene | Current reference catalog, local API, diagrams/runbook/security/decisions/evidence updated; no reusable secrets added; logo hash unchanged |
| Owner exit review | Pending; subsequent GitHub publication separately authorized; no Phase 02 or deployment |

No percentage or phase advancement is inferred from elapsed time. In-memory recovery, durable deduplication, full production identity/TLS and additional tools are not implemented. There is no known remaining build/test blocker. Next action is owner review of Task 02 and the Phase 01 exit gate.
