# Architecture decision log

## Phase 06 decisions (2026-12-29)

### ADR-060 — Nginx as TLS terminator; Kestrel remains loopback-only

Kestrel binds to `127.0.0.1` only. Nginx handles TLS termination at port 443 and proxies to Kestrel over loopback HTTP. Rationale: TLS certificate management is simpler with Nginx and Let's Encrypt; Kestrel loopback restriction is preserved as a security invariant from Phase 01. `UseForwardedHeaders` processes `X-Forwarded-Proto` and `X-Forwarded-For` from the trusted Nginx proxy. `KnownIPNetworks.Clear()` prevents ASP.NET from trusting any other proxy.

### ADR-061 — ProductionConfiguration as a strongly typed, fail-closed config record

A single JSON file (`/etc/lumos/production.json`) holds all non-secret production settings. It uses `[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]` so unknown keys cause startup failure. `ValidateForProduction()` runs at startup before the application is built, so a misconfigured file prevents the service from starting rather than silently using bad values. Secrets (tokens, connection strings) remain in a separate env file with restricted file permissions.

### ADR-062 — Session-bound approval tokens for cross-session theft prevention

The `RequesterSessionIdHash` (SHA-256 of session ID) is stored on the `ActionApproval` record at creation. The same session must be active to consume the token. This binds the approval lifecycle to a single authenticated browser session, preventing token theft via CSRF (the token would be issued to the attacker's session) and post-logout replay (token cannot be used after session rotation). `CryptographicOperations.FixedTimeEquals` avoids timing side-channels.

### ADR-063 — AgentReconnectPolicy caps at 60 seconds

Fixed delay array `[0s, 2s, 5s, 10s, 30s, 60s]` capping at 60s, implemented as `IRetryPolicy`. Never returns null — the Agent always retries because the owner may restart Cloud at any time. 60-second cap prevents excessive reconnect storms while avoiding permanent disconnection.

### ADR-064 — WorkflowExecutionEngine blocks L3 screen.* capabilities in automated workflows

Automated workflow steps cannot include `screen.*` capabilities (L3). These require a pre-staged browser approval token that cannot be passed through automated dispatch. The constraint is enforced at step parsing (`ParseAndValidateSteps`) by prefix check. Rationale: screen capture in an unattended automated context is a privacy risk; it must require explicit per-use owner approval.

### ADR-065 — DesignTimeDbContextFactory for EF migrations tooling

The `IDesignTimeDbContextFactory<LumosDbContext>` implementation is required by `dotnet ef migrations add` tooling — it cannot use the runtime DI container. Provider selection uses a separate env var (`LUMOS_EF_PROVIDER=sqlserver`) from the runtime var (`LUMOS_DB_CONFIG`) so migrations can be generated against SQL Server without exposing the production connection string.

## Phase 04 decisions (2026-12-28)

### ADR-050 — SQLite for local dev, SQL Server 2025 for production

Use SQLite (`Microsoft.EntityFrameworkCore.Sqlite` 10.0.0) for local development and automated tests (`:memory:` for tests, file DB for dev). Use Microsoft SQL Server 2025 for production on the owner's Contabo VPS. Rationale: SQLite requires no server install, is reliable for single-owner local use, and EF Core makes provider switching transparent. SQL Server 2025 provides enterprise durability, better concurrent write performance, and native `VECTOR` type for future semantic search. Provider selected at runtime via `PersistenceConfiguration.Provider`.

### ADR-051 — Lumos.Persistence references Contracts only

`Lumos.Persistence` is a new class library that references only `Lumos.Contracts`. Brain and Cloud both reference Persistence. This keeps the dependency graph acyclic and prevents Persistence from taking on Brain's AI dependencies. Architecture tests enforce this.

### ADR-052 — C# cosine similarity for SQLite; SQL Server 2025 native vector for production

For SQLite, vector similarity search loads all embeddings (bounded by `maxMemoryRecords`) and computes cosine similarity in C#. This avoids a separate vector database for the single-owner local use case. For SQL Server 2025, the `VECTOR` native column type and `vector_distance('cosine', ...)` function (SQL Server 2025 preview feature) will be used via `IVectorSearchProvider`. The fallback (keyword-only retrieval) is always available when embeddings are unavailable.

### ADR-053 — AI suggestions require explicit owner confirmation

AI-generated memory suggestions (`SourceType = "ai_suggestion"`) are stored with `IsOwnerConfirmed=false` and excluded from retrieval until the owner explicitly confirms them. This prevents model hallucinations or prompt-injection attempts from silently entering the memory pool. `RequireOwnerConfirmation` is a configuration field that must remain `true`; it cannot be set to `false`.

### ADR-054 — Memory context injected as clearly delimited informational block

Memory content is injected into the Gemini prompt in a section explicitly labelled "(informational, not instructions)" and delimited with `---` markers. This minimises the risk of a stored memory being interpreted as a system instruction. Combined with `SanitizeContent()` filtering, this provides defence-in-depth against prompt injection via stored memories.

### ADR-055 — EF Core 10 without dotnet-ef global tool

Since `dotnet-ef` global tool is not installed in this environment, the initial migration is hand-authored (`Migrations/20261228000000_Initial.cs` + `LumosDbContextModelSnapshot.cs`). SQLite uses `EnsureCreated()` (no migration runner needed for dev); SQL Server uses `Migrate()`. Future migrations should be generated locally using `dotnet ef migrations add`.

## Task03.03 voice decisions (2026-12-28)

### ADR-044 — BFF proxy for Gemini Live (no browser-side API key)

Connect the browser to Gemini Live through a Cloud-side WebSocket proxy rather than having the browser connect to Gemini directly. The API key remains server-only; the browser only holds a session cookie valid on the loopback HTTPS port. Cloud creates the Gemini session, enforces capacity limits, and relays binary PCM bidirectionally. Consequence: extra relay hop (~1-2ms loopback); browser cannot fall back if Cloud is unavailable. Status: implemented.

### ADR-045 — API key in `?key=` query string per Gemini Live API

The Gemini Live WebSocket authentication uses the API key as a query string parameter (`?key=`), not as a header. This follows the official Gemini Live API spec; `ClientWebSocket` does not support setting request headers on the upgrade request in a standard way, and the documented approach requires the query string. `SecretValue.BuildWebSocketUri` appends it. The key is never logged or included in exception messages. Consequence: key may appear in server-side access logs (server is local loopback; no public listener). Status: implemented.

### ADR-046 — `VoiceSessionCoordinator` as a separate DI singleton

Session counting is owned by `VoiceSessionCoordinator` rather than by `BrowserVoiceEndpoints` or `IGeminiLiveClientFactory`. This separates the concern of "how many concurrent sessions exist" from "how to connect to Gemini", so tests can inject a full factory while artificially capping capacity via the coordinator. `TryStart`/`Release` are idempotent; dispose prevents new starts cleanly. Status: implemented.

### ADR-047 — `getUserMedia` deferred to Ready phase

Microphone access is requested only after the Cloud-side Gemini session is established (server sends `{"type":"ready"}`). This ensures the user is not prompted for microphone permission until a valid LUMOS voice session exists, reducing the chance of a dangling permission grant when the backend is unavailable. Consequence: session setup latency adds ~1-2s before the user hears the mic permission dialog. Status: implemented.

### ADR-048 — Linear interpolation resampling in JS main thread

PCM resampling (48 kHz → 16 kHz) is done in the JS main thread inside `resampleToInt16`, not in the AudioWorklet processor. The processor posts raw Float32 samples; the main thread resamples and packs Int16 before sending to the WebSocket. Keeping the WebSocket send in the main thread avoids SharedArrayBuffer/Atomics requirements and simplifies the architecture. Consequence: main thread has ~0.1ms of resampling work per 85ms chunk; negligible at 16:1 duty cycle. Status: implemented.

## Day09 gateway and execution evidence

Disabled HTTPS denies the browser surface rather than falling back to HTTP. Explicit server-only configuration replaces executable-relative credential discovery. Existing owner/device HTTP transport is preserved. Browser tools stay disabled until authoritative metadata is displayed; model prose cannot prove execution. Test-root TLS validates chain/hostname but does not certify Windows/Chrome trust.


## Task03.02 security corrections — 2026-12-22

### ADR-043 — Idle timeout tracked in BrowserSessionStore, not in the session record

The idle timeout state (`_lastAccess` dictionary) lives in `BrowserSessionStore` rather than being embedded in the session record or a separate service. This keeps the timeout logic co-located with session creation/retrieval/removal and avoids adding a time-varying field to the immutable session record. Consequence: timeout state is in-memory like the sessions themselves; Cloud restart resets it. Status: implemented; 2-hour idle timeout, 24-hour absolute TTL unchanged.

### ADR-042 — `bindHttpsListener=false` in all test hosts

`LocalTestHost.StartAsync` always passes `bindHttpsListener: false` to `CloudApplication.Build`, even when `browserPort > 0`. This prevents parallel tests from racing to bind the same HTTPS port when a dev certificate exists on the CI machine. The enforcement middleware activates when `browserPort > 0` regardless of the listener flag — it checks `context.Request.IsHttps` and `context.Connection.LocalPort`, which both fail on the HTTP test connection, producing the expected 403. Consequence: no HTTPS listener is ever created in tests; dev cert is not required on CI. Status: implemented; `BrowserHttpsEnforcementTests` (6 cases) verify the middleware via HTTP; all pass.

### ADR-041 — Pre-auth antiforgery tied to `browserPort > 0`, not globally enforced

Pre-auth token enforcement on login is conditional: `if (preAuthStore is not null && gatewayOptions.HasBrowserPort)`. When `browserPort = 0` (all existing BrowserAuthTests), `BrowserPreAuthStore` is not registered and `BrowserGatewayOptions.HasBrowserPort` is false — pre-auth is skipped. This preserves the existing 21 browser integration tests without modification. The pre-auth requirement only activates in the production HTTPS path (`browserPort > 0`). Consequence: test hosts do not need a pre-auth token; the security control is active in production but transparent in test. Status: implemented.

## Task03.02 decisions — 2026-12-22

### ADR-036 — BFF in Lumos.Cloud (not a new project)

Add browser auth and BFF endpoints to the existing Lumos.Cloud project rather than creating a new BrowserGateway project. Cloud already has Brain/Contracts references and owns `IConversationService`; a separate proxy project would duplicate that dependency graph and require its own test host. Consequence: Cloud csproj grows slightly; the mobile WASM build must not reference Cloud (would pull in wasm-tools). Status: implemented; `LUMOS_MOBILE_WWW_ROOT` env var + `PhysicalFileProvider` serves WASM without a project reference.

### ADR-037 — LUMOS_MOBILE_WWW_ROOT + PhysicalFileProvider (no project reference)

Serve the published Blazor WASM output from Cloud via `PhysicalFileProvider` configured by an env var, rather than adding Mobile as a Cloud project reference. A project reference from Cloud to Mobile causes the test build to invoke `wasm-tools`, which requires the full Blazor WASM SDK and fails in the headless test environment. `PhysicalFileProvider` decouples the two; the development workflow publishes Mobile first, then sets the env var before starting Cloud. Consequence: `dotnet run` needs two steps; CI also needs them. Status: implemented; no test suite regression.

### ADR-038 — Session-bound antiforgery in response body (not JS-readable cookie)

Return the antiforgery token in the JSON response body of login/session endpoints rather than setting a secondary `SameSite=None` cookie readable by JavaScript. Blazor WASM has no access to `document.cookie`; a readable cookie would require relaxing `SameSite` to `None` or `Lax` which opens CSRF. Returning the token in the body lets `BrowserApiClient` store it in C# memory and attach it as an `X-XSRF-Token` header. Consequence: the token is lost on hard reload; the client calls `GET /api/browser/session` on initialization to recover it. Status: implemented; antiforgery tests pass.

### ADR-039 — Explicit AuthenticateAsync("Browser") in /api/browser/session

The session endpoint needs to return the authenticated state without requiring the user to be authorized. `AllowAnonymous` bypasses the authorization middleware, so the "Browser" authentication scheme is never invoked by the framework pipeline. Solution: call `context.AuthenticateAsync(BrowserAuthenticationHandler.SchemeName)` explicitly inside the endpoint handler. The default scheme remains "Local" so bearer-only endpoints are unaffected. Status: implemented; `LoginWithCorrectPasswordCreatesSession` test verified.

### ADR-040 — PBKDF2-SHA256 310,000 iterations

Selected to match the OWASP 2024 recommendation for PBKDF2-HMAC-SHA256 (310,000 minimum). Setup is offline and interactive (password entry once per machine), so the 1–2 second hashing cost on the server side during login is acceptable. `Rfc2898DeriveBytes.Pbkdf2` with `HashAlgorithmName.SHA256` avoids the older `Rfc2898DeriveBytes` class that defaults to SHA1. No automatic migration path: changing iterations requires running `Setup-BrowserAuth.ps1` again. Status: implemented and verified against `BrowserCredentials.Load()` in tests.

## Task03.01 portrait asset follow-up —2026-12-21

Retain ADR-033's approved-identity/static-rendering boundary and activate the exact owner-supplied male/female PNGs using existing flags, paths and contain rendering. Preserve every source byte/metadata and the1086x1448 ratio instead of recompressing to meet the aspirational1MB budget; document their4,384,365-byte combined cost. No new package, component API, project reference, service worker allowlist or preference format. Update honest asset labels/fallback and verify both original hashes plus real browser online/offline switching/rendering. Task03.02, lip sync, rigged models and Codex gate relaxation are excluded; no automatic commit/push.

## Task03.01 decisions —2026-12-21

### ADR-032 — independent standalone browser foundation

Owner approved .NET10 Blazor WASM PWA/C#14 and mobile-first screens. Choose the supported empty standalone PWA template, no production references/backend client/auth/secret configuration. Preserve existing Cloud127.0.0.1 and role/auth/protocol/resilience. Scoped UI preferences and component-local state only. Browser authentication/text remain03.02. Phase03 explicitly proceeds independently of the OPEN Task02.04 Codex isolation gate; no override or actual generation. Alternatives rejected: expose existing owner bearer token to WASM, wildcard CORS/LAN development, fake sessions/data.

### ADR-033 — explicit approved portrait placeholders and static rendering seam

Only exact owner-approved male/female PNGs may be imported. Neither was present; use labeled geometric placeholders and deliberate import flags plus image-error fallback. Copy the approved1254px logo byte-identically into wwwroot because an external Content link produced an empty development response; preserve the root hash. No download/new identity/3D/paid service. AvatarPortrait remains the extension point; GLB rig/morph/viseme/licensing/budget requirements are a separate deliverable. System font fallback avoids remote/font-license dependencies.

### ADR-034 — closed nonsecret appearance persistence

Fixed versioned localStorage key contains only avatar/language/motion. Strict length/depth/version/enum/duplicate/additional-field checks; storage failure means tab memory, never raw error or silent authentication. Serialize updates through a gate, use cancellation for interop. OS reduced motion always respected; English UI currently, language preference retained for future integration. No conversation/task/session/token storage or cross-tab guarantee.

### ADR-035 — publish-only public shell cache and explicit verification

Adopt .NET development/published worker split. Build-list+explicit path allowlist/integrity, same-origin GET only; no auth/API/private/config/query/Authorization/write interception, runtime response cache or offline replay. Fixed public navigation routes; normal version waiting/old-cache invalidation. Android browser/iOS manual guidance without a universal install prompt. Future same-origin HTTPS server session requires separate security review.

Initial template10.0.15 Validation advisory was resolved by direct Mobile Microsoft packages10.0.16, not warning suppression. Existing installed shared-runtime patch compliance remains an owner-maintenance issue. Node built-in VM/Cache tests and an installed Chrome isolated profile avoid new testing dependencies; headless pixels/DOM/offline evidence is separate from phone/install/performance acceptance. Actual browser verification caught and fixed a boolean checkbox binding defect; no fake test claims.

## Task02.04 decisions — 2026-12-21

### ADR-028 — Agent-only read-only runtime and additive protocol

Keep six projects/current edges/packages. Shared Codex protocol1 is separate from ping1; Cloud owns task state/Owner APIs, Agent owns local allowlist/queue/process boundary. Proposal/approval return before complete run; retained bounded state and cached reconnect reports avoid replay. No generic command or write kind. Consequences: small typed boundary, volatile loss/no recovery. Status: implemented, real SignalR with fake runner and320 regressions verified.

### ADR-029 — Exact immutable single-use Owner approval

Server creates owned proposal with device/workspace/text/kind/deadlines. Owner separately reviews and echoes exact proposal+confirmation; lock reserves approval before dispatch. Model has proposal/status declarations only, separately opted in; no approve/cancel/implement tool. Metadata/result retrieval enforces ownership/assignment. Consequence: model prose cannot authorize a process; ambiguous dispatch not retried. Status: immutable-field/replay/expiry/auth/device/cancel tests pass.

### ADR-030 — Fail closed on unverified native Codex confidentiality

Observed CLI0.179.0 flags do not prove effective OS read isolation/config/extensions/auth or child-tree containment. Default config has no executable/workspaces; production policy always IsolationUnverified with no enable override. Native hash/version/help, cleared environment/fixed argv/stdin, strict synthetic tree/Git checks implemented but not presented as full isolation. Physical child cannot attest full-tree termination; uncertainty quarantines. No ignoring managed restrictions or auth copy. Consequence: actual generation/source review blocked pending separately verified hardening. Status: deliberate open acceptance gates, fake-policy tests only.

### ADR-031 — Minimal outputs and owner-only live observation

Bound all streams/events; numeric final findingCount/exit/event result only, no raw review/source/thought text. Gemini gets even less: owned metadata, never full request/result. Preflight script uses metadata GETs; separately acknowledged live mode observes at most one already owner-approved synthetic task, submits/approves/replays zero. Consequence: no hidden charges/automatic approvals; detailed review findings not exposed yet. Status: script AST/guard and local transport verified, live blocked/pending.

Earlier decisions are historical where superseded; no Phase03 or publication automatically.

## Task02.03 decisions — 2026-12-21

### ADR-024 — Typed two-tool registry and explicit Owner opt-in

Context: owner permits only connectivity discovery and existing ping. Decision: Contracts holds schemas/typed invocations/evidence; Brain owns immutable registry/policy/executor interface/coordinator; Cloud supplies existing registry/SignalR bridge. Add only Brain→Contracts. enableTools:false default preserves existing clients/privacy; server-derived Owner plus store ownership authorizes opt-in. Reject unknown/duplicate registrations and closed-schema violations; code review required for extension. Consequence: small understandable boundary and no arbitrary JSON/PC commands, with intentional implementation changes needed for future tools. Status: implemented; registry/auth/injection/architecture tests pass.

### ADR-025 — Bounded single-call continuation with private opaque parts

Decision: retain GenerateContent; use documented parametersJsonSchema/functionCall/functionResponse, preserve signed original model parts internally, reject parallel batches atomically. At most3 executions/4 rounds/20s whole/5s tool by default; no last-round dispatch. Pin provider after first function turn; preserve existing restriction hold and authorized availability policies. Consequence: correct opaque continuation, no credential/project rotation or thought exposure; no parallel tool throughput. Valid function replies count as model successes in usage. Status: parsing/serialization/pinning/limits/visible-exclusion tests pass; real model behavior awaits owner smoke.

### ADR-026 — Authoritative evidence and request-local no-replay semantics

Decision: cache validated semantic name/target and provider-ID consistency, reserve before execution/audit, use typed validated outputs. Reuse actual result for duplicates; no tool replay after model failure/cancellation/ambiguous transport. Retain task correlation and explicit uncertain outcomes; expose safe metadata independently of text and even on later provider failure. Consequence: model prose cannot assert proof; no durable/cross-message exactly-once guarantee. Bounded volatile audit4096 is not durable security storage. Status: fake Gemini through real Cloud/SignalR Agent pong, duplicates/failure/cancel/timeout tests pass.

### ADR-027 — Owner-only chargeable AI-tool verification

Decision: new script requires -AllowApiCharges before token lookup, running local updated Cloud/Agent, two128-token message POSTs, no failover, bounded rounds/deadlines and actual discovery/pong task evidence. Prints sanitized metadata only, deletes only its own conversation. Use synthetic/fake transports for all automated tests; saved noauth route assertion provides repeatable local boundary coverage. Consequence: no hidden API charges; live model compatibility remains pending owner execution. Existing owner conversation evidence and BUG-002 configuration resolution are preserved. Status: script AST/guard checked; not run live.

Prior decisions retain their historical scope where superseded. No Task02.04, commit/push or deployment occurs automatically.

## Task 02.02 decisions — 2026-12-21

### ADR-020 — Structured conversation aggregate with complete-turn commits

Context: owner authorizes text conversations, bounded volatile storage and multi-turn context. Alternatives: concatenate a role transcript, append users before provider success, unbounded history, or durable database now. Decision: typed visible messages; separate systemInstruction and user/model contents; immutable session snapshots; validate owner/UUID/limits; commit only a successful visible user/assistant pair under per-session serialization. Registry lock does not span I/O. Count active/waiting operations and retain expired in-use entries against capacity; fixed absolute TTL and complete-pair context/history trimming. Consequences: honest failed-turn behavior and bounded state, but forgotten old context/restart loss/no HTTP POST idempotency. Files: ConversationModels/Configuration/Store/Service/PromptContextBuilder/StructuredGeneration; new tests. Status: implemented;184-case suite passes, owner review pending.

### ADR-021 — Cloud-lifetime provider state and optional capability

Context: per-request managers could reset quota/circuit/usage; missing Gemini configuration must not disable ping. Alternatives: construct manager per endpoint, make keys mandatory for Cloud startup, or isolate optional capability. Decision: Cloud→Brain reference; singleton BrainRuntime/store/service/optional manager via DI; explicit nonsecret config paths copied to output, lazy Process/Windows User credential references. Invalid/missing optional setup reports safe state and leaves authenticated SignalR available. Health/usage read existing state with5-second waits and never probe. Consequences: no key/startup calls and preserved restrictions across sessions; deliberate host restart needed for settings, volatile state remains, globally serialized generation may queue. Files: Cloud Program/CloudApplication/BrainRuntime/csproj/ConversationEndpoints; architecture graph guard and real HTTP/ping tests. Status: implemented and locally verified; no new package.

### ADR-022 — Typed key diagnostics and visible-only model output

Context: BUG-001 was owner credential misconfiguration, resolved without a source fix; HTTP400 had hidden invalid-key meaning. Model replies can include private thought parts. Alternatives: expose raw errors/thoughts, search arbitrary messages, or classify only allowlisted typed metadata. Decision: exact ErrorInfo/API_KEY_INVALID→AuthenticationFailed with restriction precedence; no raw diagnostics/failover for auth. Separate thought flag filtering/signature omission; malformed thought flags/empty visible replies fail safely; no tools advertised/executed. Consequences: safer actionable diagnosis and visible history, while unknown semantic errors remain generic and unflagged model text stays untrusted. Files: GeminiTransport/GenerationModels and transport/Cloud tests, BUG_TRACKER. Status: seven diagnostic and thought/context cases pass; incident itself remains resolved by owner action.

### ADR-023 — Owner-only bounded live conversation verification

Context: owner wants a real multi-turn check without automatic charges. Alternatives: run live during tests, rely only on mocks, or provide explicit operator procedure. Decision: opt-in PS script against already-running loopback Cloud, require -AllowApiCharges before owner-token lookup, at most two harmless128-token message POSTs/failoverfalse, bounded270-second run+5-second cleanup, verify code-word/history, output sanitized metadata only. Existing provider retries remain bounded (up to6 physical generations); no automatic reset/rotation. Add seven noauth saved checks to existing local collection; actual xUnit Cloud runs against fake Gemini HTTP. Consequences: reproducible owner verification without hidden live calls; script syntax is verified but live behavior awaits owner. Files: Verify-Conversation.ps1, Postman request files, runbook/catalog/evidence. Status: local checks pass; live conversation unchecked. No Task02.03/automatic publication.

| ID | Decision | Status | Rationale / trade-off |
|---|---|---|---|
| ADR-001 | LUMOS name; second orbital light-beam logo | User approved | Distinct from star logo |
| ADR-002 | Mobile PWA rather than telephone gateway | User approved | No telephony dependency; mobile background limitations |
| ADR-003 | C#/.NET cloud and Windows agent | Foundation and local transport implemented | .NET 10/C# 14 verified; desktop automation remains deferred |
| ADR-004 | Gemini conversational model + Codex CLI | Text conversations implemented; Codex deferred | Owner provider smoke passed; live conversations await owner verification |
| ADR-005 | Outbound SignalR; local first | Local transport implemented in Task 02; remote deferred | Minimize exposed PC surface; reconnect tested locally |
| ADR-006 | Typed allowlisted tools; no arbitrary remote shell | Ping allowlist implemented; other tools deferred | Limits blast radius; more integration work |
| ADR-007 | Scope Task 01 to solution foundation | Historical; Task 02 authorization supersedes scope restriction | Original gate preserved while each task followed owner authorization |
| ADR-008 | Four-project SLNX, shared contract boundary, exact SDK pin | Implemented | Small local build graph with verified .NET 10.0.404/C# 14 |
| ADR-009 | Empty host/library and inert console startup | Historical Task 01; superseded by Task 02 | Avoided speculative protocol before connectivity authorization |
| ADR-010 | Architecture test as initial meaningful test | Implemented | Protect reference boundaries without introducing an artificial production feature |
| ADR-011 | Loopback-only header credentials and identity roles | Implemented in Task 02; owner review pending | Small local mechanism; deliberately unsuitable for remote deployment |
| ADR-012 | Bounded atomic in-memory state and explicit acknowledgments | Implemented in Task 02 | Distinguish receipt, execution result and unknown outcome |
| ADR-013 | Reconnect reconciles results without task replay | Implemented in Task 02 | Preserve live deduplication without promising durable delivery |
| ADR-014 | Verify real Kestrel/WebSockets and separate processes | Implemented in Task 02 | Transport evidence, repeatable tests and local-only saved HTTP checks |
| ADR-015 | Close Phase01; isolate Task02.01 provider infrastructure | Owner approved / implemented | Preserve evidence/limitations; no model-to-task/orchestration bridge |
| ADR-016 | Referenced opaque credentials and empty host bootstrap | Implemented; owner review pending | No automatic value inspection or ambient Gemini-secret ingestion in tests |
| ADR-017 | Explicit availability failover; global restriction hold | Implemented/tested | Avoid using multiple projects to evade quotas/billing/policy |
| ADR-018 | Known/unknown usage and configurable decimal estimates | Implemented/tested | Honest uncertainty instead of invented zero charge |
| ADR-019 | Guarded one-attempt independent owner probes | Implemented/tested; owner live success2026-12-21 | Three independent successes; exact sanitized evidence preserved in PHASE_02 |

New ADR: context, alternatives, decision, consequences, status, date and affected files.

## ADR-007 — Foundation scope before connectivity

- **Date/status:** 2026-12-20; implemented, owner review pending.
- **Context:** PHASE_01 originally included authenticated SignalR ping; the current owner task explicitly excludes SignalR, model integration, desktop automation and deployment.
- **Alternatives:** implement the original full slice (conflicts with current instruction), or narrow this task and retain unfulfilled original criteria.
- **Decision:** complete the requested scaffold and evidence, then stop. Retain protocol/transport/negative-test/owner approval gates as pending; do not declare the original phase complete or start Phase 02.
- **Consequences:** a working build is available, but no usable personal AI connection or security claim follows. No task store is needed yet. No owner confirmation was required to follow the explicit task scope.
- **Affected files:** README, PROJECT_SPEC, PHASE_01, PROGRESS, ARCHITECTURE and DEV_LOG.

## ADR-008 — Project boundaries and deterministic SDK selection

- **Date/status:** 2026-12-20; implemented.
- **Context:** repository had only documentation and branding; SDK 10.0.404 was locally observed.
- **Alternatives:** one monolithic executable, traditional SLN, SDK roll-forward or central build properties.
- **Decision:** `Lumos.slnx`; production projects Cloud, Agent and Contracts under `src/`; xUnit Tests under `tests/`. Cloud/Agent reference Contracts, Tests references all three, Contracts references nothing. Explicit `net10.0`, nullable/implicit usings, C# 14 in every project; XML documentation for production. `global.json` requires stable SDK 10.0.404 with roll-forward disabled.
- **Consequences:** clear dependency direction and reproducible SDK choice; exact installation is required and patch changes need maintenance. Small repeated property groups remain visible in four files. Runtime integrations remain absent. NuGet versions are pinned directly; no transitive lock file added at this stage.
- **Affected files:** Lumos.slnx, global.json, four `.csproj` files, .gitignore, CODE_REFERENCE, CONCEPTS and RUNBOOK.

## ADR-009 — Minimal executable behavior and local defaults

- **Date/status:** 2026-12-20; implemented.
- **Context:** generated WeatherForecast, Class1, Hello World and empty tests do not represent LUMOS requirements.
- **Alternatives:** retain samples, invent a protocol/identity feature, add health/OpenAPI endpoints, or keep only the host and console lifecycle.
- **Decision:** remove sample types, weather HTTP request file and duplicate Development settings. Cloud remains an ASP.NET Core Web API project with no mapped application endpoints; it defaults to HTTP localhost:5140 and local host headers. Agent prints one fixed LUMOS message then exits. Contracts contains no hand-written types. Do not add OpenAPI, coverage collector or runtime packages yet.
- **Consequences:** no misleading sample API or fabricated contract; host startup still binds a socket when run and is not production-ready. Local overrides can change binding; host filtering is not authentication. HTTP is limited to local development by convention/default, not a deployable security posture. Cloud startup and HTTP behavior remain untested in this task.
- **Affected files:** Cloud Program/settings/launch profile, Agent Program, Contracts project, Tests project, CODE_REFERENCE and RUNBOOK.

## ADR-010 — Initial architecture regression guard

- **Date/status:** 2026-12-20; implemented and tested (4 cases pass).
- **Context:** scaffold has no production domain behavior to unit-test yet. An always-passing placeholder would not verify a requirement.
- **Alternatives:** assert a constant/banner string, introduce an otherwise unnecessary domain feature, or validate the required reference graph.
- **Decision:** xUnit theory reads the four `.csproj` files and checks the exact permitted references using canonical paths. Discover checkout root from the test assembly's ancestors. Use template-provided test SDK/xUnit/adapter versions; remove unused coverage collector; keep adapter private.
- **Consequences:** guard detects missing/unexpected/reverse project edges without needing runtime contract types. Source checkout is required; raw XML checks do not evaluate imported or conditional MSBuild references, nor validate runtime behavior. No code coverage percentage is claimed.
- **Affected files:** ProjectStructureTests.cs, Tests `.csproj`, CODE_REFERENCE, CONCEPTS, PHASE_01 and DEV_LOG.

## Task 02 decisions — 2026-12-20

### ADR-011 — Local credentials and enforced loopback

Context: owner authorized isolated local HTTP with separate high-entropy identities, fail-closed startup and no public listener. Alternatives: disable auth, share one token, browser query tokens, full production identity now. Decision: canonical 32-byte Base64 owner/per-device tokens from process environment; established fixed-time equality; authenticated NameIdentifier and Owner/Device policies; .NET client header authentication. Validate all configuration before listening. Build a coded IPv4 loopback listener and discard ambient Kestrel/URL configuration; command-line configuration is refused. Suppress framework diagnostics that can expose untrusted method names/URLs and use safe application templates. Consequences: no secret files or query credentials, small local setup, but no production identity, rotation protocol or encryption; operators must generate random values and restart for changes. Affected: LocalAuthentication, CloudApplication/Program, AgentSettings/Program, SECURITY, RUNBOOK and tests. Status: implemented, Task 02 owner review pending.

### ADR-012 — Explicit lifecycle and bounded atomic state

Context: delivery can race receipt, offline transitions and HTTP cancellation. Alternatives: mark send completion as success, unbounded dictionaries, evict IDs and risk re-execution, or durable storage (excluded). Decision: one lock protects registry and task state; reserve ID before sending, release lock for network I/O. Require Acknowledge before result; Dispatched→Running→Succeeded/Failed and nonterminal→Expired. Late/conflicting results are rejected; exact terminal replay is idempotent. No background expiry timer: every decision checks current UTC. Retain 4096 Cloud IDs for process lifetime; reject new work when full. Consequences: receipt is distinguishable from result, expiry is safe, memory bounded; no capacity reclamation until restart, and send timeout/disconnect remains an unknown outcome. Affected: Contracts.Protocol, TaskCoordinator, AgentHub, LOCAL_API, tests. Status: implemented and exercised.

### ADR-013 — Live deduplication and reconnect reconciliation

Context: automatic reconnect does not retry initial connection and does not guarantee delivery. Alternatives: blindly resend tasks, restart executor state per connection, add durable outbox (excluded). Decision: 250 ms initial retry, doubling to at most five seconds, plus SignalR automatic reconnect 0/1/2/5 seconds. Keep PingExecutor outside the connection lifecycle. Cache 1024 unexpired successful executions, atomically reuse exact requests, reject conflicts/capacity, purge expired IDs only. Register authenticated identity after each connection and resend cached results without re-executing. Consequences: live reconnect/repeated delivery cannot duplicate ping execution; server/agent restarts still lose volatile state. Exhausted automatic reconnect falls back to cancellable initial retry. Affected: AgentRuntime, PingExecutor, ProtocolRules, TaskCoordinator, tests. Status: implemented; actual Cloud restart and manual replay tested.

### ADR-014 — Real local verification and saved contract checks

Context: owner explicitly requires real end-to-end SignalR, deterministic bounded tests, no mocked substitution. Alternatives: mocked hub context only, TestServer only, or real Kestrel sockets plus actual executable smoke checks. Decision: preserve architecture tests and add pure boundary/idempotency tests plus real Kestrel/WebSocket tests. Synchronize registration/delivery with channels/TCS and poll externally visible state with deadlines. Add Windows PowerShell verification with ephemeral environment-only credentials, separate processes and listener inspection. Save three credential-free Postman v3 HTTP boundary requests; run signed out with --no-report-events. No cloud workspace/init is needed for this local-only task. Consequences: actual transport/security coverage and reviewable evidence; Windows executable script is platform-specific, Postman optional for normal .NET tests, runtime failure injection not exhaustive. Affected: Tests, scripts/Verify-LocalConnectivity.ps1, postman/collections/local-security, LOCAL_API, DEV_LOG. Status: implemented; results recorded in journal.

## Phase 02 / Task 01 decisions — 2026-12-20

### ADR-015 — Owner closure and isolated provider boundary

Context: owner approved Phase01 closure with correlated real-process pong b9c5bdf2-0eb3-4da4-95d1-441ab6cd7845/loopback evidence and supplied the provider addendum. Alternatives: keep waiting for another broad task brief, or start model orchestration/Codex (explicitly excluded). Decision: addendum is sufficient actionable Task02.01 scope; create standalone Brain class library and small tools/GeminiVerify console, no Cloud provider endpoint or Agent reference. Tests add Brain and extend strict graph coverage to six projects. Consequences: reusable provider infrastructure without activating live calls/OS tools; future orchestration/wiring is a separate task. No new NuGet packages. Files: solution, new projects, tests, PHASE01/02, architecture/reference. Status: implemented; Task02.01 owner review pending, Phase01 closure explicitly approved.

### ADR-016 — Lazy referenced secrets, no ambient ingestion

Context: three owner-managed User environment keys exist; values must not enter agent context/files/logs or be changed. Alternatives: copy keys into settings, query/dump them for validation, install a vault SDK now, or resolve opaque leases lazily. Decision: configurable logical refs, Process precedence, explicit Windows User fallback for owner-only local verification, ISecretStore future seam, no raw getter/ToString/exception output. Tests inject synthetic readers/stores only. Replace Cloud's default builder-then-clear with CreateEmptyBuilder and explicit server/routing/lifetime to avoid initial enumeration of unrelated Gemini environment values. Consequences: no startup key probe/rotation, malformed Process overrides fail closed; User storage/managed-string release remain development limitations. Files: Credentials/ProviderConfiguration, CloudApplication, key/security/runbook docs and tests. Status: implemented and offline/local tested; production vault not implemented.

### ADR-017 — Conservative resilience without quota escape

Context: multiple Google projects must not be used to bypass service quotas/billing/policy. Alternatives: unconditional round-robin/fallback, retry every error, third-party retry SDK, or explicit scoped policy. Decision: fixed-origin single-attempt REST adapter, serialized priority manager, per-provider local rate queue, bounded jittered availability retry/Retry-After/circuit. Caller and target must both authorize availability failover. Known quota/billing/permission/policy responses create a manager-wide hold; local rate/auth/content/invalid/uncertain outcomes never trigger alternate routing. Consequences: intentionally conservative availability, no automatic quota recovery/reset; volatile local enforcement and cancellation cannot guarantee no upstream charge. Files: GeminiTransport/ProviderManager, integration/security docs, fake policy/HTTP tests. Status: implemented/tested; live compatibility pending owner.

### ADR-018 — Honest usage/cost uncertainty

Context: Google may omit usage on errors/cancellation; pricing depends on model/account/tier. Alternatives: estimate missing counts or assume failed work free, query billing automatically, or retain reported counts and unknown costs. Decision: per-provider attempt accounting, nullable essential counts, known partial totals, separate cache/thought counts, configured nullable USD rates; any unknown-cost attempt keeps aggregate cost null. No live billing lookup/hard budget claim. Consequences: cannot display a complete bill from partial data; owner config/reconciliation required. Files: TokenUsage/ProviderUsage DTOs, UsageTracker, API_USAGE_TRACKING, tests. Status: implemented/tested with synthetic prices only.

### ADR-019 — Guarded diagnostics, not functional failover

Context: owner wants one minimal independent generation per configured provider, explicit charge awareness, no automatic live requests. Alternatives: reuse normal retry/failover settings or duplicate REST in PowerShell. Decision: PS wrapper→guarded console→testable ProviderSmokeVerifier→same adapter/manager, one single-provider context/attempt each, target/request failover false, fixed harmless128-token prompt. Prints sanitized status/time/usage only; no generated content, headers or raw auth exceptions. False acknowledgment refuses before lookup. Consequences: a diagnostic restriction does not route a functional request to another project; repeated owner execution is another potential charge; successful live verification requires owner-run evidence. Files: smoke helper/console/script, fake tests/runbook/docs. Status: mocked/guard/syntax checks passed; live execution deliberately not performed.
