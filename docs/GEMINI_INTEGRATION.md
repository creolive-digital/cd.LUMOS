# Gemini provider infrastructure — Task 02.01

## Task 02.03 — GenerateContent functions

The existing REST integration now supports authorized typed functionDeclarations with parametersJsonSchema, single complete functionCall and typed functionResponse continuation. Roles/system instructions remain structured; text-only requests/smoke tests are unchanged. Current official reference links and selected fields are documented in FUNCTION_CALLING. Opaque signed model parts stay internal and are preserved only within the same pinned-provider operation; no HTTP/history/log exposure.

Existing singleton quota/billing hold, explicit availability-only retry/failover gates, lazy credential resolution, cancellation/deadlines and usage accounting remain. Each successful function reply counts as a successful model round; final generation.usage is only the last round, aggregate provider usage covers all attempts. No tool replay on provider failure. Normal tests use synthetic secret stores/fake HTTP only.

Owner provider and text-conversation live evidence remains preserved; live AI tools are a separate pending check. See scripts/Verify-AITools.ps1 and RUNBOOK. No automatic live calls, key lookup/change, project rotation or Task02.04. Earlier text-only/pending-conversation statements are historical.

## Task02.02 Cloud integration (current)

Cloud now references Brain and registers long-lived provider/session services. Construction/config load/health/usage do not resolve keys or send requests; an owner message POST triggers generation. Missing/invalid optional setup preserves SignalR. Local Cloud opts into Process-first/Windows User reference resolution. Tests inject synthetic stores and fake HTTP only.

GenerationRequest keeps its original three positional parameters/one-shot REST shape; optional Context carries separate system instructions and structured alternating visible messages. Adapter maps User→user, Assistant→model; systemInstruction is a separate text Content. No concatenated transcript, tools, voice, PC-data collection or thought signatures. Active-key echo redaction remains; thought=true text is excluded and malformed flags refused. Thought-only responses cannot become assistant answers.

Google's [generateContent request reference](https://aistudio.google.com/api-reference/generate-content/generate-content) defines contents/system instructions; its [Content/Part reference](https://aistudio.google.com/api-reference/caching) defines user/model roles and thought metadata. No new model choice or automatic live request occurred.

Typed google.rpc.ErrorInfo/API_KEY_INVALID maps to AuthenticationFailed with HTTP400/INVALID_ARGUMENT; ordinary INVALID_ARGUMENT remains InvalidRequest. Restriction precedence and no project rotation remain. Seven synthetic diagnostic cases pass. Earlier standalone/live-pending text below is retained Task02.01 history, superseded by owner evidence and current integration. Live conversation verification remains pending; see CONVERSATION_ENGINE and BUG_TRACKER.


## Owner live provider verification — 2026-12-21, 09:50

Owner-reported actual execution: `./scripts/Verify-GeminiProviders.ps1 -AllowApiCharges`. This was executed by the owner, not the implementation agent.

| Provider | Status | Elapsed ms | Input tokens | Output tokens | Total tokens | Thought tokens | Cached tokens |
|---|---|---:|---:|---:|---:|---:|---:|
| gemini-primary | Succeeded | 1560 | 6 | 2 | 8 | 0 | 0 |
| gemini-secondary | Succeeded | 1173 | 6 | 1 | 7 | 0 | 0 |
| gemini-backup | Succeeded | 1109 | 6 | 2 | 8 | 0 | 0 |
| Total | Three successful independent probes | — | 18 | 5 | 23 | 0 | 0 |

This verifies the three providers at that time; it does not establish continuous availability, pricing, conversation behavior or production security. Historical pending-live statements below describe earlier checkpoints and are superseded for the provider smoke only. Live conversation verification remains pending owner execution. Real credential values were not supplied or inspected. See [BUG_TRACKER.md](BUG_TRACKER.md) for the resolved configuration incident.


Scope: standalone `Lumos.Brain` library and owner-only `Lumos.GeminiVerify` console. Existing Cloud/Agent SignalR endpoints do not call Gemini. There is no conversation history, conversation orchestration, model-to-tool bridge, Codex runtime, mobile, desktop, database or deployment. No new HTTP endpoint/listener is exposed.

## Provider configuration

`config/gemini.providers.json` contains nonsecret policy and references only:

| Provider | Priority | Credential reference | Model |
|---|---:|---|---|
| gemini-primary | 10 | LUMOS_GEMINI_KEY_01 | gemini-3.5-flash-lite |
| gemini-secondary | 20 | LUMOS_GEMINI_KEY_02 | gemini-3.5-flash-lite |
| gemini-backup | 30 | LUMOS_GEMINI_KEY_03 | gemini-3.5-flash-lite |

The owner reported all three Windows User references nonempty and belonging to separate Google Cloud projects. Values were not inspected or independently validated. Model is configurable per provider and overridable for an owner smoke run. Google currently lists [Gemini 3.5 Flash-Lite in its model catalog](https://aistudio.google.com/docs/models); project access/credential validity remain unverified until owner execution. Do not assume older model aliases remain unchanged.

| Property | Default / bounds / meaning |
|---|---|
| Providers | Required array,1–16 entries; manager copies it |
| Id | Required unique `gemini-` prefix, lowercase ASCII letters/digits/hyphen,8–64 chars; safe diagnostic name |
| CredentialReference | Required unique logical name, uppercase letters/digits/underscore,1–128 chars, cannot start with a digit; no credential-value property |
| Model | Required `gemini-` model identifier,1–128 chars, ASCII letters/digits/._-; no path/query/URL |
| Priority | Unique nonnegative integer; lower first |
| AllowTransientFailoverTarget | false; explicit target approval, not permission to evade limits |
| RequestsPerMinute | 10, range1–1000; local attempt ceiling, not Google's published quota |
| InputUsdPerMillion | null (unknown); optional0–1000000 USD rate for uncached prompt tokens |
| CachedInputUsdPerMillion | null (unknown); optional same bounds for cached prompt tokens |
| OutputUsdPerMillion | null (unknown); optional same bounds for candidate plus thought tokens |
| RequestTimeoutMilliseconds | 30000, range100–120000; whole operation including waiting, backoff and network |
| MaxAttemptsPerProvider | 2, range1–3; explicit transient service failures only; smoke overrides to1 |
| BaseBackoffMilliseconds | 250, range1–10000 |
| MaxBackoffMilliseconds | 5000, ≥base and≤30000; does not shorten server Retry-After |
| CircuitFailureThreshold | 3, range1–10 consecutive service-availability failures |
| CircuitOpenMilliseconds | 30000, range100–3600000; minimum open duration |

JSON is case-insensitive for property names, rejects unknown properties, and is limited to64 KiB. Invalid configuration yields fixed messages without values. Prices are deliberately not populated from guesses; pricing/model changes require owner-maintained configuration and review. No credential is resolved at configuration load or manager construction.

## Architecture and request sequence

```mermaid
flowchart LR
    C[Nonsecret provider JSON] --> M[ProviderManager / serialized state]
    R[Bounded one-shot request] --> M
    M --> K[ProviderCredentialResolver]
    K --> S[ISecretStore]
    S --> E[Process / optional Windows User]
    S -. future adapter .-> V[Production vault]
    M --> T[IProviderTransport / GeminiTransport]
    T -->|HTTPS / x-goog-api-key header| G[Gemini Developer API]
    M --> U[Per-provider usage / nullable cost estimate]
    O[Owner charge acknowledgment] --> P[ProviderSmokeVerifier]
    P -->|one provider per diagnostic manager / one attempt| M
    F[Synthetic stores and mocked HTTP] --> X[Automated tests]
```

```mermaid
sequenceDiagram
    participant O as Explicit caller
    participant M as ProviderManager
    participant R as Credential resolver
    participant T as GeminiTransport
    participant G as Gemini API
    O->>M: GenerateAsync(request, cancellation)
    M->>M: Validate / deadline / state gate / priority / local rate
    M->>R: Resolve configured provider reference
    R-->>M: Opaque redacted lease or missing
    M->>T: One attempt with linked token
    T->>G: POST generateContent / header key / bounded text
    G-->>T: Response / usage / Retry-After
    T-->>M: Safe status, untrusted text, nullable usage
    M->>M: Account attempt / update health and circuit
    alt Quota, billing, permission or policy restriction
        M->>M: Manager-wide hold; no retry or alternate project
    else Explicit service availability failure
        M->>M: Bounded jitter/backoff or authorized target failover
    else Success or nontransient/uncertain outcome
        M-->>O: Safe result; no automatic replay
    end
```

REST contract: fixed `https://generativelanguage.googleapis.com/v1beta/models/{model}:generateContent`; `x-goog-api-key` header, never query credentials. Body contains one user contents/parts/text value and generationConfig.maxOutputTokens/candidateCount=1. Prompt1–8192 chars, output1–1024 tokens for library callers; smoke fixed harmless `Reply with only OK.`/128. No tools/system commands/history are supplied. Response body is capped at1 MiB and returned text at65536 chars. Unknown raw Google error messages/exceptions are never exposed. STOP/MAX_TOKENS text is untrusted data; functionCall or safety-blocked output is refused, never executed. Missing usage remains unknown. See [Google generateContent reference](https://aistudio.google.com/api-reference/generate-content) for provider schema.

Redirects and cookies are disabled on standard handlers; endpoint cannot be changed by configuration. HTTP transport performs one SendAsync, with no application retry. Manager owns retry policy. Normal tests inject a handler that cannot access the network. A custom transport/handler is trusted code and must obey cancellation and single-attempt semantics.

## State and retry behavior

```mermaid
stateDiagram-v2
    [*] --> Closed
    Closed --> Closed: success / reset failure count
    Closed --> Open: transient failure threshold
    Open --> Open: cooldown not elapsed / no call
    Open --> HalfOpen: next eligible request after cooldown
    HalfOpen --> Closed: one serialized probe succeeds
    HalfOpen --> Open: probe fails availability
```

Health separately records Unknown, Healthy, Degraded, CredentialUnavailable, Restricted or RateLimited. Snapshots describe locally observed state, not live service health. State is guarded by one SemaphoreSlim; operations serialize across the collection, so half-open probes cannot race. Snapshot reads wait with cancellation and observe completed operations. No background health probes incur charges. Cooldown expiration is evaluated lazily on a request.

Local exponential delay = min(maxBackoff, base ×2^(attempt−1) ×(1+0.25×jitter)); jitter is [0,1] nonsecurity randomness. Server Retry-After delta-seconds or HTTP-date is a minimum, never shortened to fit a deadline. Extreme valid waits remain a hold; if another retry cannot fit the logical deadline, return DeadlineExceeded. HTTP Retry-After is supported; Google body-specific RetryInfo is not interpreted. Per-provider local attempt-per-minute limits reject the operation without routing to another project.

Failover requires **both** request.AuthorizeTransientFailover=true and target.AllowTransientFailoverTarget=true, and is permitted only after explicit transient availability (HTTP500/502/503/504 unless a known restriction status overrides it) or an availability circuit/cooldown. Default targets are disabled. Missing credentials, authentication, request/content errors, uncertain transport failures and deadlines never trigger automatic alternate routing. 402/403/429 or RESOURCE_EXHAUSTED/PERMISSION_DENIED/FAILED_PRECONDITION set UsageRestricted and a manager-wide PolicyHold, including future requests. A hold never silently clears or switches projects; operator intervention after the upstream condition is actually resolved is required. Do not recreate/reconfigure a manager to bypass quotas, billing or policy. [Google documents rate limits per project, not per key](https://aistudio.google.com/docs/rate-limits).

Retries may still incur charges and do not establish request idempotency. Cancellation cannot retract work already accepted upstream. Attempt/cost metadata may be unknown. In-memory circuit/rate/usage/hold state does not survive restart, is not distributed and is not a production enforcement boundary. No billing-limit bypass, automatic project rotation or provider-output execution is implemented.

## Owner-only live verification

The PowerShell script and console both require explicit charge acknowledgment before store construction/lookup/network. ProviderSmokeVerifier adds a tested acknowledgment guard and overrides retries to1/target failover false/request failover false. It constructs one independent diagnostic manager per configured provider; each receives the same fixed harmless probe and yields only provider/status/elapsed/token metadata. Results do not forward a failed functional request to another key. A quota failure in one diagnostic is not permission to route real work to another project. Cancellation prevents remaining probes; each attempted provider has a configured deadline.

Live verification is **pending owner execution**, not established by nonempty variables, mocked success, static parsing or the CLI's refusal check. Use RUNBOOK commands, acknowledge possible charges, and supply sanitized statuses only. Do not paste credentials, generated content or raw auth exceptions.
