# Phase 02 / Task 01 — Gemini provider infrastructure

Owner authorization: 2026-12-20 implementation addendum. Phase 01 closure is explicitly approved; retain all prior evidence and security limitations. The earlier request for a missing task brief is resolved by the addendum's actionable scope. This task implements provider infrastructure only: secure referenced credentials, configurable Gemini providers, conservative authorized resilience, usage/cost estimates and an owner-only live smoke script. No conversation orchestration, model tool execution, Codex runtime, mobile, desktop, database or VPS work; no automatic commit/push.

Credentials are already configured by the owner in Windows User environment. Do not inspect values, regenerate or modify them. References: gemini-primary→LUMOS_GEMINI_KEY_01, gemini-secondary→LUMOS_GEMINI_KEY_02, gemini-backup→LUMOS_GEMINI_KEY_03. Resolver reads Process first and optionally Windows User only when an explicitly invoked provider operation needs the secret. Automated tests inject synthetic stores and mocked HTTP; no live API execution by the implementation agent.

Architecture choice: standalone Lumos.Brain library plus a small owner-invoked verification console under tools; existing Cloud/Agent wire endpoints are unchanged. Default model is configurable gemini-3.5-flash-lite, listed in Google's current model catalog; availability for the owner's projects is unverified. API calls use HTTPS fixed Google origin, header credentials, bounded output/body/deadlines and no raw diagnostics. The smoke path requires explicit charge acknowledgment and makes at most one generation attempt for each configured provider, independently, without retries/failover.

Resilience: ordered priority; explicit per-request and target-configuration authorization for failover on transient availability only; local rate gates, Retry-After, exponential jittered backoff and Closed/Open/HalfOpen circuit state. Quota/billing/permission/policy restrictions stop the request and place a manager-wide hold; no cross-project escape. Authentication/configuration failures and ambiguous network/timeouts do not cause automatic failover. Usage is per provider/attempt; unavailable counts/costs stay unknown, not zero. No production secret vault or billing ledger is claimed.

The acceptance evidence below records actual build/tests and source review. Live Gemini verification remains **pending owner execution**; nonempty variables reported by the owner do not prove credential validity, model access, quota or billing status.

## Task 02.01 acceptance evidence

- [x] Baseline independent build0 warnings/errors and45 tests passed before implementation.
- [x] Secure lazy Process/optional Windows User references and future-vault interface implemented; synthetic resolution/redaction/missing-credential tests pass.
- [x] Configurable priority collection, explicit availability failover gates and manager-wide quota/billing/policy stop implemented/tested.
- [x] Local rate, Retry-After, jittered exponential backoff, circuit/cooldown, deadlines/cancellation implemented/tested.
- [x] Per-provider attempt/token/nullable cost accounting implemented/tested.
- [x] Smoke script/console/helper require charge acknowledgment; mocked helper proves one attempt/provider; script parsed only and CLI refusal checked without opt-in.
- [x] Complete six-project Debug build0 warnings/errors;121 automated cases pass (real local SignalR retained, Gemini transport/store mocked).
- [x] Documentation, configuration reference, diagrams, source/diff review and command evidence prepared.
- [ ] Owner executes live Gemini smoke successfully and provides sanitized evidence.
- [ ] Owner reviews Task02.01 implementation and limitations.

Implementation is available for review; no live success or whole-phase completion is claimed. New classes reside in Brain plus a development verification console; no Cloud model endpoint or conversation/tool integration exists. No new NuGet dependencies. The one intermediate unreachable-code compiler warning was corrected; final build is clean. All real credential references are names only in tracked changes. Source/commands/results and baseline/historical owner evidence are in DEV_LOG.
