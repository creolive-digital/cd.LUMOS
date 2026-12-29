# Architecture — implemented foundation and proposed runtime

## Phase 06 — Ubuntu production infrastructure (2026-12-29)

Phase 06 adds production deployment support without changing the nine-project structure. New classes in `Lumos.Cloud.Configuration` (DeploymentMode, ProductionConfiguration), `Lumos.Cloud.Health` (HealthEndpoints), and `Lumos.Cloud.Workflow` (WorkflowStepDefinition, WorkflowExecutionEngine). New classes in `Lumos.Agent` (AgentReconnectPolicy). New class in `Lumos.Persistence` (DesignTimeDbContextFactory).

**Production stack (Ubuntu VPS):**

```
Client Browser / Remote Agent (Windows)
        ↓ HTTPS 443 (TLS 1.2+, Let's Encrypt)
     Nginx (reverse proxy, security headers, WebSocket upgrade)
        ↓ HTTP 127.0.0.1:5140 (loopback only)
   Kestrel / Lumos.Cloud (UseForwardedHeaders → KnownIPNetworks = 127.0.0.1)
        ↓ EF Core 10 / SQL Server 2025
   SQL Server (127.0.0.1:1433, Encrypt=true, never publicly exposed)
```

**ProductionConfiguration** (loaded from `/etc/lumos/production.json`, fail-closed):
- `publicOrigin`: required absolute HTTPS URI
- `trustedProxies`: comma-separated IPs to trust for forwarded headers (default "127.0.0.1")
- `schedulerEnabled`: whether SchedulerService background service starts
- `deploymentVersion`: surfaced in `/health/status` response
- `JsonUnmappedMemberHandling.Disallow`: unknown JSON properties fail closed

**Health endpoints** (src/Lumos.Cloud/Health/HealthEndpoints.cs):
- `GET /health/live` — anonymous; always 200 if process is running
- `GET /health/ready` — anonymous; 503 if BrainRuntime not initialized
- `GET /health/status` — Owner auth; version, activeAgents, providerStatus, persistenceEnabled
- `GET /health/db` — Owner auth; tests `LumosDbContext.Database.CanConnectAsync`

**WorkflowExecutionEngine** (src/Lumos.Cloud/Workflow/WorkflowExecutionEngine.cs):
- Executes `WorkflowDefinition` steps via `CapabilityCoordinator.SubmitAsync`
- Background execution (StartAsync returns immediately, RunAsync in background Task)
- Blocks `screen.*` capabilities in automated workflows (L3 requires pre-staged browser approval)
- 20-step maximum; per-step timeout 1–300s

**Session-bound approval tokens** (Phase 06 security addition):
- `ActionApproval.RequesterSessionIdHash`: SHA-256 hex of browser session ID; stored on creation
- `ActionApproval.RequestCorrelationId`: caller-supplied correlation ID
- `ValidateAndConsumeAsync` enforces same session must consume via `CryptographicOperations.FixedTimeEquals`
- Prevents cross-session token theft and post-logout token use

**Remote Windows Agent** (Phase 06):
- `AgentSettings.IsRemoteHttps`: allows `https://` scheme for remote VPS; HTTP restricted to loopback
- `AgentReconnectPolicy`: bounded backoff `[0s, 2s, 5s, 10s, 30s, 60s]`, caps at 60s, never stops retrying
- No `ServerCertificateCustomValidationCallback` bypass

## Phase 05 — Lumos.Windows and capability engine (2026-12-28)

Phase 05 adds `Lumos.Windows` as a ninth project and wires it into `Lumos.Agent`. The Windows capability engine runs on the Agent host (a standard Windows user) and executes bounded, policy-checked OS operations in response to capability requests dispatched from Cloud via SignalR.

**Updated project table:**

| Project | Type | References |
|---|---|---|
| `src/Lumos.Contracts` | Class library | _(none)_ |
| `src/Lumos.Brain` | Class library | Contracts, Persistence |
| `src/Lumos.Cloud` | ASP.NET Core Web API | Brain, Contracts, Persistence |
| `src/Lumos.Agent` | Console | Contracts, **Windows** |
| `src/Lumos.Mobile` | Blazor WASM PWA | _(zero project references)_ |
| `src/Lumos.Persistence` | Class library | Contracts only |
| `src/Lumos.Windows` | **Class library** | **Contracts, Persistence** |
| `tests/Lumos.Tests` | xUnit | Cloud, Agent, Brain, Contracts, Persistence, **Windows** |
| `tools/Lumos.GeminiVerify` | Console (owner-only) | Brain |

Architecture tests verify: Windows → Contracts, Persistence only; Mobile → ∅ unchanged.

**Capability permission levels:**

| Level | Name | Description | Approval |
|---|---|---|---|
| L1 | ReadOnly | System info, battery, agent health | None |
| L2 | Controlled | App launch/close/list, file read/list | Owner auth only |
| L3 | Sensitive | Screen capture, future file write | Single-use owner approval token |
| L4 | Restricted | Permanently disabled | Never |

**Capability request lifecycle:**
1. Browser submits `CapabilityRequest` to Cloud `/api/browser/capabilities/execute`
2. Cloud `CapabilityCoordinator` validates protocol + dispatches over SignalR to Agent
3. Agent `WindowsCapabilityExecutor` runs: policy check → 30s timeout → result
4. Agent reports `CapabilityResult` back over SignalR
5. Browser polls `/api/browser/capabilities/execution/{requestId}` for the result

**L3 approval flow** (before step 1 above):
1. Browser requests an approval at `/api/browser/approvals` (creates pending row, `TokenHash = null`)
2. Owner reviews and approves in Approvals center — Cloud generates 32-byte CSPRNG token, stores SHA-256 hash only, returns raw token once
3. Browser includes raw token in `CapabilityRequest.ApprovalToken`
4. `ActionApprovalCoordinator.ValidateAndConsumeAsync` hashes the token, matches the approval record, checks all bindings (capabilityId, deviceId, argumentsHash), atomically consumes it (single-use)

**Automation:**
- `ScheduledTask` and `Reminder` entities persisted in `Lumos.Persistence`
- `SchedulerService` (hosted service in Cloud) polls for due tasks/reminders
- `WorkflowDefinition` stores AI-proposed automation as proposals; must be validated by policy before execution
- AI-generated workflows remain proposals — never executed as raw scripts or commands

## Phase 04 — Lumos.Persistence (2026-12-28)

Phase 04 adds `Lumos.Persistence` as an eighth project. It is a class library that owns all EF Core DbContext, entities, repositories and search services.

**Updated project table:**

| Project | Type | References |
|---|---|---|
| `src/Lumos.Contracts` | Class library | _(none)_ |
| `src/Lumos.Brain` | Class library | Contracts, **Persistence** |
| `src/Lumos.Cloud` | ASP.NET Core Web API | Brain, Contracts, **Persistence** |
| `src/Lumos.Agent` | Console | Contracts |
| `src/Lumos.Mobile` | Blazor WASM PWA | _(zero project references)_ |
| `src/Lumos.Persistence` | **Class library** | **Contracts only** |
| `tests/Lumos.Tests` | xUnit | Cloud, Agent, Brain, Contracts, **Persistence** |
| `tools/Lumos.GeminiVerify` | Console (owner-only) | Brain |

Architecture tests verify: Persistence → Contracts only; no Persistence → Brain/Cloud/Mobile; Mobile → ∅ unchanged.

**Database providers (config-driven):**
- Local dev: SQLite — file at `%LOCALAPPDATA%/LUMOS/lumos.db` (outside repo)
- Production: Microsoft SQL Server 2025 — connection string from env var or restricted config file
- Provider selected by `LUMOS_DB_CONFIG` → `config/persistence.json` → `"provider"` field

**New env vars:** `LUMOS_DB_CONFIG`, `LUMOS_MEMORY_CONFIG`, `LUMOS_EMBEDDING_CONFIG`.

**SQL Server 2025 vector support (future):** `VECTOR` native column type + `vector_distance('cosine', ...)` for server-side semantic search. Current implementation: C# cosine similarity over bounded embedding set.

## Task03.03 — Gemini Live voice gateway (2026-12-28)

Browser WebSocket connects to Cloud at `/api/browser/voice/session` (HTTPS + session cookie required). Cloud acts as a BFF proxy: it authenticates the browser, creates a Gemini Live WSS session on behalf of the client, and bidirectionally relays PCM audio. The Gemini API key never leaves the server.

```mermaid
flowchart LR
    Browser[Browser voice-engine.js\nWebSocket client] -->|wss://localhost:5141/api/browser/voice/session\nHTTPS + session cookie| Gateway[BrowserVoiceEndpoints\nCloud BFF gateway]
    Gateway --> Coordinator[VoiceSessionCoordinator\nbounded 1-10 sessions]
    Gateway -->|GeminiLiveClientFactory\nresolves API key server-side| GeminiLive[Gemini Live WSS\nwss://generativelanguage.googleapis.com]
    Gateway -->|binary PCM 16kHz| GeminiLive
    GeminiLive -->|binary PCM 24kHz + events| Gateway
    Gateway -->|binary PCM 24kHz| Browser
    Brain[Lumos.Brain\nLiveSessionConfiguration\nGeminiLiveClient] -.-> Gateway
    Contracts[Contracts] -.-> Brain
```

New components:
- `src/Lumos.Brain/Live/LiveSessionConfiguration.cs` — `LiveProviderConfiguration`, `LiveSessionOptions`
- `src/Lumos.Brain/Live/GeminiLiveClient.cs` — `IGeminiLiveClientFactory`, `IGeminiLiveSession`, `GeminiLiveClientFactory`, `GeminiLiveSession`
- `src/Lumos.Cloud/Voice/VoiceSessionCoordinator.cs` — bounded concurrent session registry
- `src/Lumos.Cloud/Voice/BrowserVoiceEndpoints.cs` — WebSocket proxy endpoint and `VoiceProxy`
- `src/Lumos.Mobile/Voice/VoicePhase.cs`, `VoiceState.cs` — Blazor voice service with JSInvokable callbacks
- `src/Lumos.Mobile/wwwroot/js/voice-engine.js` — WebSocket bridge + PCM resample + gapless playback
- `src/Lumos.Mobile/wwwroot/js/pcm-capture-processor.js` — AudioWorklet mic capture

No new project references. Brain ← Contracts unchanged. Cloud ← Brain ← Contracts unchanged. Mobile remains isolated (zero project references). Tests add LiveTestDoubles, LiveProtocolTests, VoiceSessionTests, VoiceGatewayTests.

## Day09 Task03.02 final acceptance corrections (2026-12-28)

Supersedes older completion/security claims below. Task03.02 remains owner-acceptance pending; Task03.03 has not started. Clean starting main: cf7f6c8. No commit, push, deployment, runtime installation, owner credential provisioning or real Gemini request.

Browser APIs/WASM are denied on HTTP even with HTTPS disabled. Enabling HTTPS without a certificate or explicit validated server-only LUMOS_BROWSER_AUTH_CONFIG fails startup. Setup defaults outside the repository and restricts directory permissions before writing credentials. Login always requires pre-auth; replacement revokes the presented old cookie; logout validates origin and antiforgery. Browser API no-store precedes authorization. Session access/expiry/revocation are synchronized. Browser tools are disabled server-side and in UI pending authoritative execution evidence. Conversation list/open/delete controls are added.

Actual trust check: dotnet dev-certs https --check --trust returned No valid certificate found. Published asset hosting and fake-Gemini API tests use real TLS with explicit synthetic-root chain and hostname validation. They do not certify actual Chrome interaction. Trusted-browser, owner visual/live verification and runtime servicing remain OPEN. No certificate bypass or trust-store changes were made. See RUNBOOK and DEV_LOG for commands/evidence. Task02.04 production execution remains disabled.


## Task03.01 approved portrait follow-up

The shared AvatarPortrait now selects the exact imported male/female PNGs through existing AvatarAssets flags. No project reference/service/route/interop/storage/cache-policy change. Existing static object-fit:contain preserves image aspect ratio; failures fall back locally and never authorize anything. Both public assets enter the generated hash/version shell manifest at their already allowlisted paths. Owner preference selects the image; no voice/3D/lip-sync engine exists. Task03.02 and the unchanged Codex isolation gate remain outside this follow-up.

## Current Task03.01 — isolated browser-only PWA

Lumos.slnx now contains seven projects. Lumos.Mobile is a standalone Microsoft Blazor WebAssembly PWA with **zero project references**, two Microsoft10.0.16 packages and no HttpClient/auth/provider/Agent/runtime service. Existing edges remain exactly Cloud→Brain/Contracts, Brain→Contracts, Agent→Contracts, GeminiVerify→Brain and Tests→the four backend projects. Tests compile-link the actual Mobile preference/asset files to avoid a test-to-WASM executable reference; a seventh architecture guard verifies zero Mobile edges.

Mobile mounts App/Router/MainLayout with scoped PreferenceStore and component-local state. Its only JS boundary is nonsecret fixed-key storage plus public-shell registration. Rendering remains static; AvatarPortrait is the replacement seam for a future reviewed disposable WebGL adapter, not an implementation of Three.js/voice/animation. MOBILE_PWA contains the current architecture/preference sequence diagrams, AVATAR_ENGINE the future renderer seam, and MOBILE_SECURITY the proposed future same-origin HTTPS server-session boundary.

Development UI listens only127.0.0.1:5180; optional published-shell host only127.0.0.1:5181. No Cloud listener/route/auth/CORS/provider state or Codex gate changed. No Mobile→Cloud traffic exists now; future same-origin HTTPS integration requires Task03.02 approval. Manifest/versioned cache holds only public build assets, never private runtime responses. Task02.04 generation/repository review remains unconditionally disabled; Phase03 does not certify its isolation. Earlier diagrams/counts below are historical checkpoints where superseded.

## Current Task02.04 — Agent-local review, Cloud approval

No project edges/packages added; six projects and architecture guards preserved. Contracts adds separate Codex protocol1/typed states/requests/evidence. Cloud registers singleton CodexTaskCoordinator/limits and Owner routes, shares existing authenticated device registry. Agent owns queue/workspace/process boundary. Brain only proposes/observes through existing tool interface; no Agent or process reference in Cloud/Brain.

See CODEX_RUNTIME architecture/process diagrams and TASK_APPROVAL sequence/state diagrams. Runtime defaults1 active/4 queued/128 retained IDs; Cloud128 retained proposals,120s decision/600s expiry. No lock across async I/O; Ready barrier orders Queued before Running. Cached state replay only after reconnect, no execution replay. Uncertainty quarantines the Agent runtime. Existing provider singleton/quota/circuit/usage remains.

Typed SignalR callbacks GetCodexInfo/ReceiveCodexTask/CancelCodexTask and ReportCodexUpdate preserve identity/assignment/task/approval/version/UTC boundaries; ping unchanged. Production generation always denied until WORKSPACE_SECURITY gates are implemented/verified, not merely configured. Raw source/review/thought output never reaches Gemini; numeric results owner-only. Earlier no-Codex diagrams describe historical checkpoints.

## Current Task 02.03 — layered allowlisted function bridge

Brain→Contracts is the only added project edge. Cloud→Brain/Contracts and Agent→Contracts remain; six projects/no new packages. New types use System.Text.Json, CancellationToken, TimeProvider and existing ASP.NET Core DI/SignalR. Registry/policy/audit/executor/coordinator/orchestrator are host singletons; ToolOperation/cache/context are per-message. Existing ProviderManager remains singleton, preserving quota/circuit/usage across all requests. ConfigureTools wires the already-created service once before listening, avoiding a cyclic service graph.

```mermaid
flowchart LR
    Owner[Authenticated owner] --> API[Loopback Cloud conversation API]
    API --> Store[Owner isolated bounded session store]
    API --> Brain[Brain conversation and function orchestrator]
    Brain --> Registry[Immutable registry and independent Owner policy]
    Brain --> Manager[Singleton provider manager]
    Manager --> Resolver[Lazy Process or User secret resolver]
    Manager --> Gemini[HTTPS Gemini structured REST]
    Brain --> Coordinator[Per operation cache and safe bounded audit]
    Coordinator --> Executor[Cloud typed tool executor]
    Executor --> Devices[Connected device registry]
    Executor --> Tasks[Existing task coordinator]
    Tasks <-->|Authenticated SignalR ping and correlated pong| Agent[Standard user Agent]
    Contracts[Contracts DTOs and enums] -.-> Brain
    Contracts -.-> Executor
    Contracts -.-> Agent
```

Only explicit enableTools:true owner requests can disclose minimal requested connectivity/ping data to the selected provider. Complete visible pairs and sanitized execution metadata are stored; raw signed parts stay ephemeral. Continuation pins provider after first call, no tool replay. Parallel calls are rejected atomically; default3 executions/4 rounds/20s whole/5s tool inside existing deadlines.

See FUNCTION_CALLING sequence and TOOL_SECURITY state/authorization diagrams. Missing Gemini does not break direct ping or authenticated tool discovery. No persistent storage/recovery/audit, durable idempotency or new PC capability. Prior diagrams below remain historical where they show no function tools or Brain having no Contracts reference.

## Current Task 02.02 — Cloud/Brain conversations

Cloud adds its permitted reference to Brain; Agent still references only Contracts. Six projects, no new NuGet packages. DI registers one BrainRuntime, IConversationStore and IConversationService; configured ProviderManager is a singleton shared by all requests/monitoring. Program loads only explicit nonsecret files, without enumerating environment variables, resolving keys or making startup probes. Missing/invalid optional setup disables generation without breaking authenticated SignalR.

```mermaid
flowchart LR
    O[Authenticated owner / loopback] --> E[Conversation API]
    E --> S[ConversationService / request deadline]
    S --> R[Owner-isolated bounded session store]
    S --> C[Structured context / configurable personality]
    S --> P[Singleton ProviderManager]
    P --> K[Lazy credential resolver]
    P --> T[HTTPS Gemini adapter]
    T --> G[Gemini generateContent]
    E --> M[Sanitized health and usage]
    M --> P
    A[Authenticated Windows Agent] --> H[Existing SignalR hub]
    H --> Q[Existing ping coordinator]
```

A short registry lock protects membership/capacity; a per-session semaphore serializes read/update/delete without holding that registry lock over I/O. Counted active/waiting operations pin expired entries until exit. Complete user/assistant turns commit only while membership/expiry/cancellation permit. List exposes committed metadata; physical history and context trim complete oldest pairs independently. ConversationService cannot access TaskCoordinator, AgentHub or OS tools.

Payload has user/model contents plus separate systemInstruction; null Context preserves one-shot behavior. Flagged thought parts/signatures are not visible/stored. Typed invalid-key classification and all restriction/failover policies remain safe. See CONVERSATION_ENGINE and CODE_REFERENCE_TASK_0202; older standalone/foundation sections below are retained history.


## Task 02.01 — standalone Gemini provider boundary

Owner approved Phase 01 closure and this task on2026-12-20. `Lumos.Brain` is an independent class library with no project/NuGet dependencies; the existing SignalR Contracts remain separate. `Lumos.GeminiVerify` (tools console) references Brain. Tests reference Brain in addition to the previous three production projects; strict architecture cases now cover all six projects. Cloud/Agent continue to reference only Contracts. No provider HTTP endpoint, conversation or tool bridge is introduced. New architecture, request/credential flows and circuit transition diagrams are in GEMINI_INTEGRATION and API_KEY_MANAGEMENT.

```mermaid
flowchart LR
    C[Cloud] --> K[Contracts]
    A[Windows Agent] --> K
    V[Owner-only GeminiVerify console] --> B[Lumos.Brain]
    B --> E[Opaque referenced credentials]
    B --> H[Single-attempt fixed-origin HTTPS adapter]
    H --> G[Gemini Developer API]
    T[Tests / synthetic stores and HTTP handlers] --> B
```

ProviderManager serializes local state with a cancellable semaphore: priority, local rate queue, observed health, availability circuit/cooldown and usage. Keys resolve lazily through ISecretStore only for the selected provider. Quota/billing/permission/policy rejection establishes a manager-wide hold; failover needs both caller and target configuration authorization and only covers availability failures. No hidden SDK retries, credential rotation or project-limit evasion. Default alternate targets disabled. Smoke creates independent diagnostic managers with one attempt each, fixed harmless text and capped output, after explicit owner charge acknowledgment.

Cloud composition now uses WebApplication.CreateEmptyBuilder, explicit Kestrel/routing/console lifetime and in-memory safe settings. This removes ambient environment enumeration before source clearing, including unrelated Gemini credentials during normal transport tests. Existing loopback/role routes are unchanged;121 tests and a fresh separate-process local ping verify compatibility. No Gemini client/store is registered in Cloud or Agent. Existing in-memory task recovery/dedup limitations remain; new provider rate/circuit/usage state is also volatile and not a billing ledger. Live Gemini/project/model access remains unverified.

## Task 02 — implemented local connectivity

The owner authorized Steps 2–4 on 2026-12-20. Project references are unchanged. Contracts contains transport-independent immutable DTOs, lifecycle/error enums and pure validation. Cloud composes a singleton credential set, singleton TaskCoordinator (registry plus atomic task store), header authentication, Owner/Device policies, HTTP routes and AgentHub. Agent has validated environment settings, outbound WebSocket SignalR lifecycle and PingExecutor/PingTool. The shared ASP.NET framework supplies server SignalR; Agent explicitly references SignalR.Client and Logging.Console 10.0.15. Tests use real sockets, not TestServer or transport mocks.

```mermaid
flowchart LR
    O[Local owner client] -->|Bearer owner token / HTTP| A[Owner policy / API]
    D[Windows standard-user Agent] -->|Bearer device token / outbound WebSocket| H[Device policy / AgentHub]
    A --> S[TaskCoordinator / locked task state]
    H --> S
    S --> R[Current authenticated connection registry]
    S -->|ReceiveTask / typed DTO| D
    D --> V[Shared validation / bounded deduplication]
    V --> P[PingTool / fixed pong]
    P -->|Acknowledge then correlated result| H
    C[Environment credential mapping] --> A
    C --> H
```

All Cloud listeners are explicitly IPv4 loopback. Ambient URL/Kestrel configuration and command-line overrides cannot add listeners. Environment credentials are loaded before building/listening; no query-string auth or free-form instruction fields exist. Connection identity is derived from validated claims. A second simultaneous connection for the same device is rejected; old disconnect callbacks cannot remove another current connection.

```mermaid
sequenceDiagram
    participant O as Owner HTTP client
    participant C as Cloud API / coordinator
    participant H as Device-only AgentHub
    participant A as Authenticated Agent
    participant P as PingExecutor / PingTool
    A->>H: Connect / Authorization bearer device token
    H->>C: Register validated identity and connection
    A->>H: GetConnectionInfo
    H-->>A: Validated identity / version / UTC connection time
    O->>C: POST /api/tasks with owner token and TaskRequest
    C->>C: Validate UTC/version/tool, online device, unique ID; reserve Dispatched
    C->>A: ReceiveTask(request) over WebSocket
    C-->>O: 202 / Location / snapshot
    A->>A: Validate task and target identity
    A->>H: Acknowledge(taskId)
    H->>C: Verify current connection, assignment, expiry; transition Running
    H-->>A: None
    A->>P: Deduplicate ID; execute allowed ping
    P-->>A: Cache TaskResult(taskId, Succeeded, pong)
    A->>H: ReportResult(result)
    H->>C: Verify identity, correlation, payload and Running state
    C->>C: Store terminal result atomically
    H-->>A: None
    O->>C: GET /api/tasks/taskId with owner token
    C-->>O: Succeeded / matching taskId / pong
    Note over H,A: Reconnect registers identity again and resends cached results only
```

The 202 response can race acknowledgment/completion: the snapshot may already be Running or terminal. Dispatched and Running are nonterminal; query/ack/report lazily transitions expired work to Expired. No timer is needed to prevent expired execution: both boundaries check wall-clock expiry. Identical terminal reports are accepted; altered terminal reports cannot change state. Disconnect/send timeout is an unknown outcome, not proof of failure; submitted state remains queryable. Offline submissions return 503 AgentOffline and reserve nothing.

Cloud caps tasks at 4096 and keeps IDs for its process lifetime; reaching capacity requires operator review/restart rather than silently forgetting deduplication history. Agent caps unexpired cached successes at 1024, purges only expired IDs and rejects capacity overflow. There is no durable task store, retransmission queue, restart-safe deduplication, automatic task replay or execution beyond ping. Terminal results from a restarted Cloud may be UnknownTask; this is logged as a safe code and cannot trigger tool execution. Remaining model/mobile/automation architecture below is still proposed.

## Historical foundation checkpoint (2026-12-20)

`Lumos.slnx` contains three production projects under `src/` and one test project under `tests/`, all targeting `net10.0` with C# 14. Each project explicitly enables nullable analysis and implicit usings. Each production project generates its own XML documentation file.

| Project | Implemented responsibility | Project references |
|---|---|---|
| Lumos.Contracts | Empty shared class library; reserves the transport-independent contract boundary | None |
| Lumos.Cloud | Empty ASP.NET Core Web API host; default HTTP loopback port 5140; no application routes | Lumos.Contracts |
| Lumos.Agent | Console executable; writes a fixed foundation message and exits | Lumos.Contracts |
| Lumos.Tests | xUnit dependency-boundary theory with four cases | Lumos.Cloud, Lumos.Agent, Lumos.Contracts |

Cloud and Agent do not reference each other. Contracts does not depend on either executable. Tests read checked-in project metadata to guard the declared reference graph, including references that an empty assembly would not emit. See CODE_REFERENCE for exact signatures and dependencies, and DECISIONS ADR-007 through ADR-010 for rationale.

At the foundation checkpoint, the owner narrowed scope to scaffolding only. Task 02 now supersedes that restriction for local transport. Model integration, mobile and infrastructure deployment remain proposed.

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
