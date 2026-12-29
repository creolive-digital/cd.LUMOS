# Security requirements

## Phase 06 — production infrastructure security (2026-12-29)

### Production configuration security

- `ProductionConfiguration` is loaded from `/etc/lumos/production.json` (file not world-readable, `root:lumos 0640`).
- `ProductionConfiguration` does NOT contain secrets (tokens, passwords, connection strings). Those remain in `/etc/lumos/cloud.env`.
- `JsonUnmappedMemberHandling.Disallow`: unknown JSON properties cause startup failure (fail-closed).
- `ValidateForProduction()` requires `publicOrigin` to be an absolute HTTPS URI. HTTP origins are rejected.
- Never commit `/etc/lumos/cloud.env` to git. The file uses `root:lumos 0640` permissions.

### Forwarded headers and proxy trust

- `UseForwardedHeaders` is applied only when `ProductionConfiguration` is non-null (i.e., in Production mode).
- Trusted proxies are explicitly listed in `ProductionConfiguration.TrustedProxies` (default: "127.0.0.1").
- `ForwardedHeadersOptions.KnownIPNetworks.Clear()` is called before adding trusted proxies — prevents ambient/inherited trust.
- `ForwardLimit = 1`: only one proxy hop is trusted. Multi-hop chains are not supported.
- In production, `Request.IsHttps` is set by `X-Forwarded-Proto` from Nginx. HTTPS enforcement middleware reads this value.
- In local development, `Request.IsHttps` reflects the actual TLS socket — no forwarded header processing.

### Security response headers

Applied to ALL responses by middleware in `CloudApplication.Build()`:
- `X-Content-Type-Options: nosniff` — prevents MIME-type sniffing
- `X-Frame-Options: DENY` — prevents embedding in iframes
- `Referrer-Policy: strict-origin-when-cross-origin` — limits referrer leakage
- `Permissions-Policy: microphone=(), camera=(), geolocation=()` — disables sensitive browser features

Nginx adds additionally:
- `Strict-Transport-Security: max-age=63072000; includeSubDomains; preload`
- `Content-Security-Policy` (with `wasm-unsafe-eval` required for Blazor WASM)

### Session-bound approval tokens (Phase 06)

- `ActionApproval.RequesterSessionIdHash`: SHA-256 hex digest of the browser session ID stored at approval creation.
- `ActionApprovalCoordinator.ValidateAndConsumeAsync` uses `CryptographicOperations.FixedTimeEquals` to compare session hashes.
- If `RequesterSessionIdHash` is set on the approval record, only the same browser session can consume the token.
- Cross-session token theft is rejected with `CapabilityErrorCode.ApprovalDenied`.
- Post-logout reuse: if the session is invalidated and a new session does not carry the original session ID, consumption fails.

### Remote Windows Agent security

- `AgentSettings` rejects HTTP connections to non-loopback addresses. Only loopback HTTP or HTTPS to any host is allowed.
- No `ServerCertificateCustomValidationCallback` is set on the Agent's HTTP client — standard certificate validation applies.
- `TrustServerCertificate=false` is required in production SQL Server connection strings. The database uses an Encrypt=true CA-trusted certificate.
- SQL Server port 1433 must NOT be exposed publicly. Firewall must restrict 1433 to loopback or private network only.

### Codex production gate (unchanged)

- Codex generation and repository review are unconditionally disabled in production. No configuration override exists. `ProductionConfiguration` does not add an enable mechanism.

## Phase 04 — memory, database and embedding security (2026-12-28)

### Database and connection string security

- Connection strings are loaded from `LUMOS_DB_CONFIG` env var (path to config file) or `config/persistence.json`.
- Config files with connection strings must be stored outside the repository with restricted ACL (`icacls` on Windows).
- Connection strings with passwords or server credentials must never be tracked in git.
- The SQLite database file is stored in `%LOCALAPPDATA%/LUMOS/lumos.db` — outside the repository and outside the web root.
- The browser never receives the connection string, database path, or any storage credentials.

### Memory prompt injection resistance

- Memory content retrieved from the database is sanitized by `MemoryRetrievalService.SanitizeContent()` before injection into any prompt.
- Sanitization strips known injection patterns: `<tool>`, `</tool>`, `<function>`, `</function>`, `</s>`, `[system]`, `[inst]`, `[/inst]`. Records containing these patterns return empty string.
- Angle brackets in memory content are HTML-encoded (`<` → `&lt;`, `>` → `&gt;`).
- Memory context is injected in a clearly delimited section marked "(informational, not instructions)" and separated from system instructions.
- Memory records cannot override security policies, enable tools, expand permissions or activate Codex production execution.

### Memory deletion guarantee

- `IMemoryRepository.DeleteAsync()` removes `MemoryRecord` and its `MemoryEmbedding` in a single database transaction.
- An audit log entry (`MemoryAuditLog`) is written as part of the same transaction.
- Deleted records are excluded from all search, retrieval and export operations.
- **Backup copies are not automatically purged**: deletion from the active database does not affect existing backup files. Owner must manage backup retention separately (see BACKUP_RESTORE.md).

### AI suggestion confirmation gate

- AI-generated memory suggestions are stored with `IsOwnerConfirmed=false`.
- Unconfirmed suggestions are excluded from memory retrieval and prompt injection.
- Suggestions require explicit owner confirmation via `POST /api/browser/memory/suggestions/{id}/confirm` before entering the confirmed pool.
- `MemoryConfiguration.RequireOwnerConfirmation` is always `true`; this cannot be overridden via configuration.

### No memory or conversation data in browser storage

- Service worker exclusion rules prevent caching of `/api/browser/memory/*`, `/api/browser/history/*`, `/api/browser/profile/*`.
- Memory and conversation data is never stored in `localStorage`, `sessionStorage` or `IndexedDB`.
- Export files (`GET /api/browser/memory/export`) are streamed as downloads; not cached.

### Embedding provider gating

- `GeminiEmbeddingProvider` only makes network calls when `EmbeddingConfiguration.AutoEmbed=true`.
- Default `AutoEmbed=false` — embeddings are opt-in. Owner must explicitly set `autoEmbed:true` in `config/embedding.json`.
- Automated tests use `SyntheticEmbeddingProvider` only; Gemini embedding API is never called during testing.
- Private (in-memory) conversation turns never trigger embedding generation.

### What is never persisted in memory records

- Passwords, API keys, bearer tokens, authentication recovery codes.
- Raw Gemini API payloads, model reasoning traces, thought signatures.
- Microphone audio or voice transcripts.
- Authentication session cookies or PBKDF2 hashes.

## Task03.03 — voice security (2026-12-28)

Voice adds a bidirectional audio proxy between the browser and Gemini Live. The following invariants are enforced (see [VOICE_SECURITY.md](VOICE_SECURITY.md) for the full control list):

- **API key server-only**: `GeminiLiveClientFactory` resolves the Gemini API key from a named environment variable; the key is never sent to the browser or included in WASM assets.
- **Explicit user action**: `getUserMedia` is called only inside `voice-engine.js::start()`, which is exposed as `window.lumosVoice.start()` — a function the user must explicitly invoke. No automatic microphone activation occurs.
- **HTTPS enforcement**: voice endpoint `/api/browser/voice/session` returns 403 on the HTTP port, 401 without a session cookie, 400 without a WebSocket upgrade header, and 503 without a live factory.
- **No audio persistence**: service worker `precache-excluded` patterns cover `/api/browser/voice/*`; binary PCM frames are never written to `cache.put`, `localStorage`, `sessionStorage`, `IndexedDB`, or service worker fetch handlers.
- **Bounded sessions**: `VoiceSessionCoordinator` enforces a 1-10 concurrent session limit (configurable per `config/gemini-live.json`). Disconnection releases the slot.
- **Session duration limit**: `MaxSessionDurationSeconds` defaults to 900s; enforced server-side via cancellation token.
- **Mute**: binary sends to Cloud WebSocket are suppressed by a local `_muted` flag; the microphone track is not stopped (track.stop() on session end only).
- **BUG-021**: dev cert is not trusted in root store; full Chrome voice flow blocked until owner runs `dotnet dev-certs https --trust` (admin elevation required). No bypass made.

Task02.04 Codex runtime isolation gate remains OPEN. Production generation is unconditionally disabled.

## Day09 Task03.02 final acceptance corrections (2026-12-28)

Supersedes older completion/security claims below. Task03.02 remains owner-acceptance pending; Task03.03 has not started. Clean starting main: cf7f6c8. No commit, push, deployment, runtime installation, owner credential provisioning or real Gemini request.

Browser APIs/WASM are denied on HTTP even with HTTPS disabled. Enabling HTTPS without a certificate or explicit validated server-only LUMOS_BROWSER_AUTH_CONFIG fails startup. Setup defaults outside the repository and restricts directory permissions before writing credentials. Login always requires pre-auth; replacement revokes the presented old cookie; logout validates origin and antiforgery. Browser API no-store precedes authorization. Session access/expiry/revocation are synchronized. Browser tools are disabled server-side and in UI pending authoritative execution evidence. Conversation list/open/delete controls are added.

Actual trust check: dotnet dev-certs https --check --trust returned No valid certificate found. Published asset hosting and fake-Gemini API tests use real TLS with explicit synthetic-root chain and hostname validation. They do not certify actual Chrome interaction. Trusted-browser, owner visual/live verification and runtime servicing remain OPEN. No certificate bypass or trust-store changes were made. See RUNBOOK and DEV_LOG for commands/evidence. Task02.04 production execution remains disabled.


## Current Task03.02 — security corrections applied 2026-12-22

[MOBILE_SECURITY](MOBILE_SECURITY.md) documents the full implemented control set. Summary of Task03.02 security corrections (396 tests pass, 0 fail):

- **HTTPS enforcement**: `/api/browser/*` and WASM static paths return 403 on the HTTP port when `browserPort > 0`. Enforced before static-file middleware.
- **`Secure=true` unconditional**: session cookie is always `Secure`; not conditional on `IsHttps`.
- **Pre-auth antiforgery**: single-use 10-minute `X-Pre-Auth-Token` required on login when `browserPort > 0`; rate limit checked before token is consumed.
- **Logout antiforgery**: `AuthenticateAsync("Browser")` + `IsAntiforgeryValid` required before session revocation.
- **Origin validation**: `Origin` header validated on POST/DELETE mutations when `browserPort > 0`.
- **Cache-Control: no-store**: set on all auth and conversation HTTP responses.
- **Idle session timeout**: 2-hour idle tracked in `BrowserSessionStore._lastAccess`; absolute 24h unchanged.
- **Dev cert private key**: `FindDevCertificate` requires `HasPrivateKey`.
- **ACL fail-closed**: `Setup-BrowserAuth.ps1` deletes the credential file and exits 1 if ACL cannot be restricted.
- **Conversation state cleared on logout**: `Login.razor` calls `ConversationState.ClearLocalState()` before `AuthState.NotifyLogout()`.

BUG-006 through BUG-013 (all FIXED) are documented in BUG_TRACKER. Task02.04 Codex isolation acceptance remains OPEN; production generation is unconditionally disabled.

## Current Task03.01 — public browser shell, no backend credentials

[MOBILE_SECURITY](MOBILE_SECURITY.md) is the current browser threat boundary. Lumos.Mobile has zero project references, no API/auth/provider client or backend settings. Login is informational/disabled, chat/mic disabled; no media permissions, raw model HTML, task/approval execution or fabricated status. Only closed nonsecret avatar/language/motion values persist. Published worker caches explicit public build files only and excludes auth/API/private/query/Authorization/non-GET requests; no offline queue/replay.

Development UI and published test host are distinct loopback-only origins. Cloud IPv4 loopback/auth policies/CORS and all Codex gates remain unchanged. Owner allows Phase03 while Codex isolation acceptance is OPEN; actual generation/source review remains disabled. Future browser integration must use separately reviewed same-origin HTTPS/server-managed authentication, not owner bearer tokens in WASM/storage. Physical-device/production deployment assurance is not claimed.

Mobile's template vulnerability warning was fixed with Microsoft10.0.16 packages and Validation10.0.16. Installed ASP.NET shared runtime10.0.15 is still within CVE-2026-136568's affected range; owner runtime patch/restart review is tracked separately, no automatic system update or owner process termination. Earlier sections retain historical security evidence/limitations where superseded.

## Current Task02.04 — owner approval plus hard isolation gate

WORKSPACE_SECURITY is the authoritative list of open effective-isolation gates; TASK_APPROVAL defines auth/decision/state flow. Read-only cannot prove confidentiality. Production denies every Codex generation independently of model/Owner/config/script flags. No actual repository is enabled. Supported authenticated Codex usage under an isolated OS identity, effective config/MCP/plugins/hooks/skills/rules and full process containment remain unverified.

Implemented defense: trusted canonical native .exe/hash/version/help, locally reviewed synthetic workspace IDs/tree/Git restrictions, immutable exact single-use Owner approval, assigned-device protocol/time/result validation, one active bounded queue, fixed argv/stdin/no shell, cleared env except SystemRoot, bounded streams/events, no raw diagnostics/output/source sharing, uncertainty quarantine and no reconnect replay. Dedicated Owner cancel only; Device cannot approve. APIs remain IPv4 loopback/header-authenticated.

Do not mistake fake test success or a sanitized capability report for OS attestation.320 tests pass including real junction rejection/fake-runtime real SignalR. No owner process stopped, credentials read/copied, account login/update/install, live generation, commit/push or deployment. User environment/static local HTTP credentials/managed-string/volatile-state limitations persist. Actual13:32 owner AI-tool proof is recorded separately and proves original ping only.

## Current Task02.03 — allowlisted functions with application-owned evidence

See [TOOL_SECURITY](TOOL_SECURITY.md) for complete authorization/state/threat diagrams and preserved limitations. Explicit enableTools:true plus verified Owner/store ownership permits only list_connected_devices and system_ping. Strict registration/JSON/device/expiry/output checks occur independently of model instructions; Device role cannot access discovery/conversations. No new Windows capability or arbitrary instructions.

Only minimal requested device IDs/flags/pong receipt are sent to the selected provider after explicit opt-in. Private opaque signed parts are preserved solely for same-provider continuation and excluded from responses/history/log/audit. Model prose is untrusted; success indicators require application metadata and verified task correlation. Duplicate/cache/audit-before-I/O and bounded sequential orchestration prevent automatic replay within a logical request. Cancellation/timeout/delivery ambiguity is explicit; no cross-message durable guarantee.

Existing header-only auth, IPv4 loopback, provider restriction holds, lazy Process/User resolution and sanitized errors remain. No actual credential values were read/changed during implementation; all automated provider tests are fake/synthetic. BUG-002 required owner setup, not auth bypass. User environment/static local HTTP tokens/managed strings/in-memory history/tasks/audit/usage remain development limitations; production TLS/identity/vault/durable audit are not implemented.

Final245 automated cases, local process/SignalR/HTTP evidence and diff checks are in DEV_LOG. Live AI-tool verification remains pending explicit owner execution. No automatic live request, credential generation, commit/push or deployment. Prior no-functions/signatures-ignored statements below describe older checkpoints.

## Current Task02.02 — owner-only untrusted conversation data

All seven new routes require Owner; Device receives403, missing/invalid auth401. Owner ID derives from authenticated NameIdentifier, never client JSON. UUIDs identify sessions; ownership authorizes access. Unknown/foreign/expired sessions are404. Client-supplied owner/roles/system instructions/tools are rejected. Conversation body cap64 KiB accommodates escaped multilingual text; existing task HTTP/hub caps remain8192 bytes.

Only explicit text, bounded visible history and nonsecret configured instructions are sent upstream. No PC data is automatically collected or tools advertised/executed. Thought=true text is dropped; signatures ignored; malformed thought flags refused. Only numeric thought usage may be exposed. Unflagged ordinary text cannot be proven free of reasoning and remains untrusted; messages/answers must never be executed or rendered as trusted HTML.

Cloud keeps one provider manager: rate/circuit/quota/usage state cannot reset per request. Monitoring has5-second snapshot waits and performs no probes. All no-quota-escape/failover policies remain. Keys resolve lazily, Process then explicit Windows User fallback for isolated local Cloud owner requests; no startup lookup, raw exceptions, payload logging or credential-value settings. API_KEY_INVALID uses typed ErrorInfo only. Owner resolved BUG-001 outside source; no values were inspected.

Session limits/queues/absolute TTL and cancellation/membership rechecks prevent partial/late commits. Expired in-use entries retain their capacity slot until exit. No durable history/audit, production vault, message idempotency or hard spending cap. A successful commit may precede a lost HTTP response; do not automatically replay uncertain message POSTs. Local HTTP/bearer/User-environment/managed-string limitations below remain.

Owner-only Verify-Conversation.ps1 requires -AllowApiCharges before credential lookup; literal loopback URL, redirects/cookies disabled, at most two128-token message POSTs with failoverfalse. Existing retries allow up to6 physical generation attempts;270-second budget plus5-second own-session cleanup. Sanitized metadata only. Script parsed, not executed; live conversation acceptance remains pending. No Task02.03/deployment/automatic publication.


## Task 02.01 — referenced Gemini credentials and no-quota-escape boundary

Phase 01 closure was explicitly approved; its local-only HTTP, environment credentials and volatile-task limitations remain in force. This task adds no model-to-task/OS execution path and no new listener/HTTP endpoint. Owner's existing LUMOS_GEMINI_KEY_01/02/03 values were not inspected or changed. Only reference names are configured/documented.

Secrets resolve Process first, optionally Windows User for explicitly invoked local verification; nonempty malformed Process overrides fail closed. Unknown provider IDs cannot trigger arbitrary secret lookups. Opaque leases have no raw-value property, redact formatting and release references on disposal (managed string erasure is not guaranteed). ISecretStore is the future vault seam; User environment is plaintext local development storage, not a production vault. Normal tests use synthetic readers/mocks only; Cloud now starts from an empty configuration builder so it does not ingest unrelated environment keys.

GeminiTransport fixes the HTTPS Google origin, sends keys only in x-goog-api-key headers, disables redirects/cookies for standard handlers, caps body/text size, bounds input/output and never logs/returns raw auth errors or request/response objects. Successful text redacts echoes of the active key but remains untrusted data; the verifier prints no generated text. Generation does not advertise tools; function-call/safety output is rejected, never executed. Custom stores/transports/handlers are trusted injected code and must obey these contracts.

Availability failover needs explicit request permission plus approved target configuration. Quota/billing/permission/policy statuses stop the request and establish a manager-wide hold, including subsequent calls; they cannot route to another project. Local rate limits also stop rather than switch. Missing/invalid credentials, bad input, content blocks and uncertain network/deadline outcomes do not trigger automatic failover. Retry-After is never shortened; retry/backoff/circuit state is bounded/serialized. Retried/cancelled generations may still incur charges; accounting marks missing usage/cost unknown. This is not distributed quota enforcement or an invoice/hard spend cap. Do not reset/reconfigure instances, change priority or rotate projects/keys to bypass upstream conditions.

Live verification requires owner execution with explicit possible-charge acknowledgment. Script/console/helper guards precede secret lookup; helper forces one independent attempt/provider, no retries or failover and128 output tokens. Each diagnostic is separately authorized, not routing an unsatisfied functional request around a quota failure. Never run it in normal tests/CI. It was not executed during implementation; live validation remains pending. No production secret-store integration, orchestration, execution, deployment, automatic commit or push is authorized here.

Automated evidence includes synthetic precedence/lookup errors, secret echo/error redaction, quota/policy hold, two-gate availability failover, local rate blocking, deterministic HTTP Retry-After/backoff/circuit recovery, deadlines and mocked one-attempt smoke behavior. Targeted source/diff review is not a universal security proof; owner review and production threat work remain required.

## Existing local transport requirements (preserved)
- Private repository; never commit API keys, tokens or passwords. Use development secret store and secure production secret injection; redact logs.
- Separate owner/device identities; verify authorization per task and result; TLS for remote transport. Do not expose PC ports. Use VPN/private access where practical.
- Run as standard Windows user; use explicit allowed paths and tools. Avoid credential folders, browser passwords, work production data and unrelated repositories.
- Treat model output, webpages and files as untrusted input. Validate arguments, expiry, IDs, paths and policy independently of model instructions.
- Require explicit owner approval tied to exact operation for deletion, external sending, Git push, deployment, purchases or sensitive disclosures. Deny unsupported actions.
- Bound process runtime, output and permissions; retain audit trail without secrets. Provide emergency stop and device revocation. Test auth bypass, path traversal, replay, duplicate delivery and prompt injection before remote release.

## Implemented Task 02 local security boundary

- **Authentication:** canonical Base64 encodings of exactly 32 bytes, generated with the platform cryptographic RNG in the runbook. Cloud requires one owner token and 1–16 distinct per-device tokens; duplicates, absent or malformed configuration prevent startup before binding. Format checks cannot prove entropy: operators must generate random credentials. Equality uses the established .NET fixed-time comparison primitive; no custom cryptography is implemented. Environment loading errors never echo values or inner exceptions.
- **Identity/authorization:** header-only `Authorization: Bearer …`, no cookies/query token fallback. Owner policy protects all HTTP task/agent routes; Device policy protects the hub. Validated credential mapping supplies NameIdentifier/role. The target in an owner request selects a destination; it never establishes the reporting device's identity. Ack/result processing requires the active authenticated connection and assigned device. A second current device connection is refused; disconnect removes only its matching connection.
- **Network:** Kestrel listens explicitly on `IPAddress.Loopback`; production port is 1–65535 from LUMOS_PORT, default 5140. Tests alone use port 0. Ambient settings/command-line overrides cannot add endpoints: framework configuration sources are cleared, safe in-memory settings installed, cached URL/HTTP(S)-port settings blanked, and only the coded listener remains. Agent accepts only literal loopback HTTP URLs without credentials/query/fragment/custom path; HTTP redirects are disabled for negotiation. No inbound Agent port or forwarded-header trust exists.
- **Input/state:** immutable DTOs contain no command/argument/error-text field; unknown request/result fields are rejected. Both sides validate protocol, tool allowlist, ID, device syntax and UTC lifetime. Cloud limits HTTP/hub messages to 8192 bytes. Task state and registry operations share a lock; network I/O occurs outside that lock. Results must follow acknowledgment, match task/device/protocol, have bounded UTC completion time and contain only pong/None for success or null/allowlisted error for failure. Conflicting terminal transitions and late results fail safely.
- **Replay/resource bounds:** Cloud retains up to 4096 task IDs until process exit; new work is rejected at capacity. Agent retains up to 1024 unexpired successes, purges expired IDs only and rejects overflow. Concurrent duplicates cannot repeat execution. Reconnect resends cached results, never invokes a tool automatically. HTTP retries must use the same ID and retrieve status after uncertain delivery; owner-visible duplicates are explicit 409 errors. No restart-safe guarantee exists when in-memory caches are lost.
- **Logging:** application log templates emit parsed GUIDs, validated enum statuses/codes and fixed text. No credential objects, request headers, raw payloads, arbitrary tool names, device text or transport exceptions are logged. Microsoft framework diagnostics are suppressed in this isolated host because diagnostic URLs/method names may contain untrusted input. Production startup catches errors and prints fixed generic messages. Tests assert no synthetic owner/device token appears in logs; the separate-process script checks captured stdout/stderr before discarding them. This is evidence for exercised flows, not a proof covering every possible dependency failure.
- **Cancellation:** operations use linked cancellation and five-second network deadlines; Agent initial retry delay grows from 250 ms to at most five seconds, automatic reconnect uses 0/1/2/5 seconds, and shutdown is bounded. Disconnection does not prove failure. Nonterminal work remains queryable and expires; no unsafe automatic replay is attempted.

Limitations: HTTP exposes credentials to processes capable of observing local traffic; environment variables are readable by appropriately privileged local processes and User-scope variables persist in the user's environment registry. This mechanism is solely for one-owner isolated development. It has no expiry/refresh, online revocation, rate limiter, durable audit store, per-operation owner approval system or production identity provider. Restart Cloud to change/revoke credentials (also loses task state). Device compromise permits spoofing that device's assigned ping results; it cannot submit owner tasks or report for another device under this design. Before any remote use, require TLS, a reviewed production identity/revocation design, rate/resource controls, durable state/audit and a new threat review. No remote deployment is authorized here.

Task 02 verification covers 401/403 HTTP and hub boundaries, query credential refusal, assignment/state/expiry checks, duplicate/reconnect behavior, cancellation and credential configuration. Secrets in tested process logs are checked using synthetic/ephemeral values. Review all tracked and new files before commit; no Task 02 commit or push is authorized. Branding and prior security requirements remain intact.
