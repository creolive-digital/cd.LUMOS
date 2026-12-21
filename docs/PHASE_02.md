# Phase 02 / Task 01 — Gemini provider infrastructure

## Active Task 02.02 — owner authorized2026-12-21

This task supersedes the historical standalone/no-conversation boundary for Cloud→Brain integration only. Preserve Phase01 transport and provider resilience. No Task02.03, tools, voice, Codex, database, mobile, deployment or automatic publication.

- [x] Exact owner provider verification/latency/token evidence recorded; BUG-001 incident resolved by owner without a source fix.
- [x] Seven typed API_KEY_INVALID regression cases pass; ordinary invalid requests and restriction precedence preserved.
- [x] Modular conversation engine, configurable LUMOS personality and structured multi-turn context implemented/tested.
- [x] Bounded session/history/text/context/queues/expiry and per-session synchronization verified.
- [x] Seven owner-authenticated endpoints; server-derived ownership; Device role rejected.
- [x] Singleton provider state survives requests; missing optional configuration preserves actual SignalR ping.
- [x] Baseline restore/build succeeded with0 warnings/errors; all121 existing tests passed before implementation.
- [x] Final complete build0 warnings/errors;184 tests passed,0 failed/skipped.
- [x] Fresh separate-process matching pong/IPv4 loopback;10 saved local HTTP assertions passed.
- [x] Documentation/XML/catalog/diagrams, bounded owner-only smoke and source review prepared.
- [ ] Owner executes live conversation verification and supplies sanitized evidence.
- [ ] Owner reviews Task02.02 acceptance and limitations.

Sessions, circuits, usage and quota hold are volatile; restart loses them. Cancellation cannot retract charged work or a prior commit. No HTTP message idempotency/durable recovery exists. LUMOS/Anuradha identity and Sinhala/English/mixed-language instructions are configurable; live language quality is unverified. Task02.01 statements below are historical where superseded by this task/evidence.


## Owner live provider verification — 2026-12-21, 09:50

Owner-reported actual execution: `./scripts/Verify-GeminiProviders.ps1 -AllowApiCharges`. This was executed by the owner, not the implementation agent.

| Provider | Status | Elapsed ms | Input tokens | Output tokens | Total tokens | Thought tokens | Cached tokens |
|---|---|---:|---:|---:|---:|---:|---:|
| gemini-primary | Succeeded | 1560 | 6 | 2 | 8 | 0 | 0 |
| gemini-secondary | Succeeded | 1173 | 6 | 1 | 7 | 0 | 0 |
| gemini-backup | Succeeded | 1109 | 6 | 2 | 8 | 0 | 0 |
| Total | Three successful independent probes | — | 18 | 5 | 23 | 0 | 0 |

This verifies the three providers at that time; it does not establish continuous availability, pricing, conversation behavior or production security. Historical pending-live statements below describe earlier checkpoints and are superseded for the provider smoke only. Live conversation verification remains pending owner execution. Real credential values were not supplied or inspected. See [BUG_TRACKER.md](BUG_TRACKER.md) for the resolved configuration incident.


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
- [x] Owner executed live Gemini smoke successfully2026-12-21 at09:50; exact evidence above.
- [ ] Owner reviews Task02.01 implementation and limitations.

Implementation is available for review; no live success or whole-phase completion is claimed. New classes reside in Brain plus a development verification console; no Cloud model endpoint or conversation/tool integration exists. No new NuGet dependencies. The one intermediate unreachable-code compiler warning was corrected; final build is clean. All real credential references are names only in tracked changes. Source/commands/results and baseline/historical owner evidence are in DEV_LOG.
