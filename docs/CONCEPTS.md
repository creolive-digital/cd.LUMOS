# Engineering concepts — living learning notes

## Phase 06 — production infrastructure concepts (2026-12-29)

| Concept | Implementation and consequence |
|---|---|
| **Reverse proxy pattern** | Nginx terminates TLS at port 443 and forwards HTTP to Kestrel on `127.0.0.1:5140`. Kestrel never binds a public address. The forwarded header chain (`X-Forwarded-For`, `X-Forwarded-Proto`, `X-Forwarded-Host`) tells Kestrel the original client IP and scheme. Only the trusted proxy (127.0.0.1) is allowed to set these headers. |
| **Fail-closed configuration** | `ProductionConfiguration.LoadAsync` throws if the config file is missing. `ValidateForProduction()` throws if `publicOrigin` is not an absolute HTTPS URI. Unknown JSON keys cause deserialization failure (`JsonUnmappedMemberHandling.Disallow`). The service refuses to start rather than start with broken configuration. |
| **Session-bound single-use token** | An `ActionApproval` token is bound to the browser session that requested it via `RequesterSessionIdHash`. The same session must consume the token. Constant-time comparison prevents timing attacks. The token hash is stored; the raw token is returned once and discarded. |
| **Bounded reconnect backoff** | The Agent uses a fixed delay table `[0s, 2s, 5s, 10s, 30s, 60s]` capping at 60s. Caps prevent reconnect storms when Cloud is briefly unavailable. Never returning null ensures the Agent always retries — the owner may restart Cloud at any time. |
| **Versioned release deploy** | Each release is extracted to `/opt/lumos/releases/<version>/`. A symlink at `/opt/lumos/current` points to the active version. Rollback switches the symlink without re-uploading the binary. This separates artifact delivery from activation and enables instant rollback. |
| **Least-privilege DB account** | `lumos_app` SQL Server login has `SELECT/INSERT/UPDATE/DELETE` on the `dbo` schema only. `ALTER`, `CONTROL`, `BACKUP` are explicitly denied. EF Core migrations are run with a privileged account separately; the runtime account cannot modify the schema. |
| **Background workflow execution** | `WorkflowExecutionEngine.StartAsync` registers an execution record and fires a background `Task`. The caller returns before steps execute. This prevents workflow latency from blocking HTTP responses. L3 screen.* capabilities are blocked in this context because there is no interactive session to present the approval dialog. |
| **DesignTimeDbContextFactory** | The EF Core tooling (`dotnet ef migrations add`) cannot use the ASP.NET Core DI container at design time. `IDesignTimeDbContextFactory<LumosDbContext>` provides a code-constructed `DbContext` using a separate env var (`LUMOS_EF_PROVIDER=sqlserver`). This decouples migration generation from the runtime configuration. |

## Phase 04 — memory, embedding and persistence concepts (2026-12-28)

| Concept | Implementation and consequence |
|---|---|
| **Long-term memory engine** | Owner-confirmed facts, preferences, project context and other categories stored in `MemoryRecord` table. AI suggestions require explicit owner confirmation before entering the confirmed pool. Memory content is treated as untrusted data — never executed as instructions. |
| **Embedding** | A dense float vector (768 dimensions for Gemini text-embedding-004) that encodes the semantic meaning of a text. Mathematically similar texts produce vectors with high cosine similarity. Used for semantic (meaning-based) rather than lexical (keyword) search. |
| **Cosine similarity** | Measure of angle between two vectors: `dot(a,b) / (norm(a) × norm(b))`. Ranges −1 to 1; 1 = identical direction. For normalized unit vectors, dot product equals cosine similarity directly. LUMOS uses ≥ 0.65 as the minimum score threshold. |
| **Hybrid retrieval** | Combines keyword search (LIKE %q%) and optional vector similarity. Each result carries a `KeywordScore` (1.0 or 0) and `VectorScore` (0–1); `CombinedScore = KeywordScore + 0.7 × VectorScore`. Deduplication by ID before ranking. |
| **Memory context injection** | Retrieved memories are formatted as a clearly delimited block "(informational, not instructions)" and prepended to the user's message in the Gemini request. Sanitization removes injection patterns. Total character budget is `maxMemoryContextTokens × 4`. |
| **Soft delete vs hard delete** | `MemoryRecord` supports soft delete (`IsDeleted=true`) for rejected AI suggestions. Explicit owner "forget" operations use hard delete (record + embedding removed in one transaction). Hard delete is final in the active database; backup copies are not automatically purged. |
| **EF Core value converter** | SQLite does not support `DateTimeOffset` natively in ORDER BY. A `ValueConverter<DateTimeOffset, long>` maps all DTO properties to Unix millisecond integers at the EF Core model layer. SQL Server receives native `datetimeoffset`. |
| **SQL Server 2025 VECTOR type** | SQL Server 2025 introduces a native `VECTOR(n)` column type and `vector_distance('cosine', col, @query)` function for server-side similarity search. LUMOS currently uses the C# cosine fallback for SQLite; `IVectorSearchProvider` is the abstraction for future SQL Server native vector search. |
| **Configuration-driven provider** | `PersistenceConfiguration.Provider = "sqlite" | "sqlserver"`. The same EF Core entity model and repository interfaces work with both. Migrations are generated per provider. Business logic never contains provider-specific assumptions. |

## Task03.03 voice and audio concepts (2026-12-28)

| Concept | Implementation and consequence |
|---|---|
| **BFF audio proxy** | Cloud is the Backend-For-Frontend between browser WS and Gemini Live WSS. API key stays server-side; browser only gets a loopback WS URL with an HTTPS session cookie. No cross-origin audio proxy or public endpoint. |
| **AudioWorklet isolation** | `pcm-capture-processor.js` runs in an Audio Worklet global scope isolated from the main thread. It accumulates mic samples and transfers `Float32Array` ownership (zero-copy) to the main thread via `postMessage`. Direct access from Blazor/WASM requires JSInterop bridged through `voice-engine.js`. |
| **Linear interpolation resampling** | Device sample rate (48 kHz typical) → 16 kHz for Gemini. For each output sample `i`, source index = `i * (fromRate / 16000)`; linear blend between floor and ceil source samples. At 48 kHz input, ratio = 3, `outLen = floor(4096 / 3) = 1365` Int16 samples per chunk. |
| **Gapless PCM playback** | 24 kHz PCM from Gemini is decoded into `AudioBuffer` and scheduled via `AudioContext.createBufferSource().start(playHead)`. `_playHead` tracks the next scheduling point and advances by `buffer.duration`. If `_playHead` falls behind `currentTime`, it snaps to `currentTime`. This prevents gaps between consecutive audio frames. |
| **VoicePhase state machine** | Idle → Connecting (WS opened) → Ready (Gemini setupComplete received) → Listening (after `getUserMedia`, mic active) → Thinking (endOfTurn sent, waiting for Gemini) → Speaking (audio received). Error/Unavailable are terminal per-session. Transitions are driven by Cloud control messages and JS → DotNet callbacks. |
| **Bounded session coordinator** | `VoiceSessionCoordinator` uses a `lock` + `HashSet<Guid>` to enforce concurrency. `TryStart` returns false when count ≥ max or coordinator is disposed. `Release` is idempotent (unknown or double-release is harmless). This prevents unbounded parallel Gemini sessions from exhausting quota or memory. |
| **Microphone permission gating** | `getUserMedia` is deferred until after the Cloud-side Gemini session is established (Ready phase). The user has already explicitly clicked a voice button to invoke `start()`. No ambient recording, no autoplay, no background access. |
| **Secret value WS URI** | `SecretValue.BuildWebSocketUri` appends `?key=` with URI-escaped value. The key is pinned in a `SecureString`-equivalent wrapper; the URI is constructed on demand, used immediately for the WS connection, and not stored. The method throws after `Dispose()`. |

## Day09 trust boundaries

Fail closed means disabling HTTPS removes browser access. A password hash remains a credential; Cloud reads it from a server-only path outside public files. An isolated test trust root validates synthetic TLS without changing Windows trust and cannot substitute for real Chrome verification. Model text is not authoritative execution evidence.


## Task03.01 portrait import follow-up concepts

An import flag is public availability metadata, not authorization: enabling the two approved PNGs activates an already implemented branch without adding a new tool or backend capability. Asset identity is checked with original file SHA256 and PNG dimensions, while CSS object-fit:contain preserves all3:4 content even when the layout box has a different ratio; the image is scaled for display, not stretched/cropped or re-encoded. Browser naturalWidth/naturalHeight prove successful decoding, and static filters/transforms/opacity are checked separately. A file can be imported yet fail to load, so fallback text distinguishes unavailable image loading from a missing import. Persisted avatar enum remains independent of transient image errors. Public approved PNGs may be in the offline shell; conversation/auth/task responses remain excluded. Static portraits contain neither rigs nor visemes, so no lip synchronization follows from importing them.

## Task03.01 concepts grounded in the PWA

- **WebAssembly/standalone Blazor:** the browser downloads inspectable public .NET assemblies/runtime. Program.cs mounts Razor components; this is not an authenticated server circuit and cannot safely contain server secrets.
- **Razor components/parameters:** AvatarPortrait takes AvatarChoice and PortraitSize; AvatarSelector emits EventCallback<AvatarChoice>. Parent/store owns state, so rendering cannot grant authority. Plain strings are escaped; no untrusted raw HTML.
- **Scoped dependency injection:** one PreferenceStore per WASM app/tab, not a server session. Component state/Changed subscription is disposed by MainLayout. No unnecessary conversation/device/task global store.
- **Immutable preferences and schema validation:** UiPreferences with-expressions create a new nonsecret value. PreferenceCodec allows exactly version/avatar/language/reducedMotion, known names and bounded JSON; extra fields or malformed storage reset safely. Enum parsing alone would accept numeric strings, so the wire format checks explicit names.
- **Concurrency/cancellation:** SemaphoreSlim serializes asynchronous JS storage calls. Caller CancellationToken cancels gate/interop; storage denial produces an honest memory-only UI. It provides no cross-tab sync or durable application-task guarantee.
- **JavaScript interop:** two fixed lumosPreferences functions bridge localStorage. This is a reviewed storage seam, not a generic command/eval bridge. Future avatar interop is only a documented design, not implemented voice/WebGL.
- **PWA manifest/service worker:** metadata enables browser installation where supported; the published worker precaches hash-listed public assets. This is not universal install support or an authenticated offline API. Browser storage can be evicted.
- **Cache boundaries/update lifecycle:** fixed public routes/static assets only, no auth/API/queries/Authorization/writes; no runtime cache or replay. New versions wait for old windows to close; activation deletes only older LUMOS shell caches. Development intentionally has no offline worker.
- **Responsive layout/accessibility:** CSS tokens, safe-area padding, mobile nav, keyboard skip/focus/route headings and disabled controls. OS/user reduced motion disables transitions; static waveform is not microphone evidence.
- **Authentication shell versus authorization:** Login has no credential inputs and a disabled button; displaying pages cannot create a session, approve a task or access backend data. The future same-origin HTTPS session boundary is separately reviewed.
- **Static portrait versus rigged animation:** PNGs have no skeleton/morphs/visemes. AvatarPortrait can later host a separately reviewed GLB renderer; Sinhala/English audio timing, GPU budgets and natural motion must be measured rather than inferred.
- **Verification layers:**363 xUnit cases include original320;9 Node tests execute actual storage/worker code with synthetic environment; an isolated real headless browser tests rendering/transport-free UI and published offline behavior. Emulated viewport screenshots are not physical Android/iOS certification. A failed assertion is recorded, fixed and rerun, never marked passed without evidence.

## Task02.04 concepts from actual code

| Concept | Implementation and consequence |
|---|---|
| Approval vs model intent | Gemini codex_review produces AwaitingApproval; only dedicated Owner exact-echo API consumes approval |
| Immutable authorization | CodexTaskProposal freezes device/workspace/kind/text/deadlines; changed/reused decisions fail |
| Allowlist and canonical paths | CodexWorkspaceRegistry resolves IDs locally, rejects traversal/reparse/Git alternate roots; validation is not OS confinement |
| Dependency inversion | Contracts shared; Agent ICodexRuntime/runner owns processes, Cloud coordinates via typed SignalR without Agent reference |
| Structured process arguments | ProcessStartInfo.ArgumentList and stdin prevent model text becoming flags/shell syntax |
| Environment vs OS identity | Clearing child env excludes inherited keys, but same-user registry/profile access remains possible, so live denied |
| Asynchronous queue | Bounded Channel, one reader, Ready barrier, retained ID cache and cancellation keep HTTP separate from long work |
| State and uncertainty | CancellationRequested is intent; only verified termination permits Cancelled, otherwise Uncertain/quarantine |
| Event protocol | Bounded JSONL parser requires ordered completion and exit0; private reasoning/command content discarded |
| Data minimization | Owner receives numeric process result; Gemini gets only task metadata, no local code/output |
| Restart/idempotency | Cached state reconciles without reexecution; process-local state loss is not durable exactly-once |
| Separate acceptance gates | Fake runner tests validate application protocol; only independent OS/effective-policy/live tests can establish isolation |

See CODEX_RUNTIME and TASK_APPROVAL diagrams. No prompt instruction, file digest or read-only flag alone is a security sandbox. Owner approval does not bypass unresolved controls.

## Task02.03 concepts in the implemented flow

| Concept | Actual LUMOS example and practical consequence |
|---|---|
| Function declaration / JSON Schema | ToolRegistry supplies only two schemas; additionalProperties:false is advertised and TryBind enforces it locally, so instructions cannot authorize extra command fields |
| DTO / typed output | ToolArguments carries one valid target; PingReceipt carries task/target/fixedpong, avoiding arbitrary executable JSON |
| Registry and dependency inversion | Brain owns IToolExecutor; Cloud implements it using TaskCoordinator; Brain→Contracts and Cloud→Brain/Contracts avoid cycles |
| DI lifetime | Singleton ProviderManager keeps quota/circuit/usage; singleton registry immutable; each ToolOperation owns request-local cache and gate |
| Authentication vs authorization | Local Bearer proves Owner/Device identity; policy/HTTP role/store ownership independently decide whether tool use is allowed |
| SignalR/WebSockets and correlation | Cloud dispatches existing system.ping over authenticated WebSocket; verified task/result GUID correlation is evidence, model text is not |
| Idempotency and ambiguity | Same validated name/target reuses one invocation per logical request; another HTTP POST is a new operation, so uncertain delivery is never auto-replayed |
| Concurrency | Per-session async gate serializes visible turns; operation gate protects dedup; task/audit locks protect in-memory state without spanning network waits |
| Cancellation and deadline | Caller/conversation/whole/tool budgets are linked; waiting ends, but already delivered ping or billable model work cannot be retracted |
| Continuation metadata | ProviderFunctionTurn retains opaque signatures/part positions internally; signatures are not interpreted and never become visible messages |
| Orchestration bounds | Default3 executions/4 rounds; parallel batch rejected; final round cannot start work without room for a continuation |
| State machine and evidence | Completed/PongVerified requires actual verified task result; Uncertain preserves ambiguity after possible dispatch; a failed model can coexist with completed execution metadata |
| Untrusted data / injection | Natural-language claims never invoke tools; closed argument/output contracts stop injected commands/results from expanding capabilities |
| Accounting | A function reply is a successful model round; final-round usage differs from aggregate provider usage and is not an execution indicator |

These examples explain the implementation, not production guarantees. No persistent memory/durable audit/cross-request exactly-once semantics are provided. See FUNCTION_CALLING and TOOL_SECURITY for sequences/states/limits. Older concept descriptions remain historical where superseded.

## Task 02.02 concepts grounded in the implementation

| Concept | Actual example / reason | Trade-off / failure mode / verification |
|---|---|---|
| Conversation versus one-shot generation | GenerationRequest.Context is optional; PromptContextBuilder supplies structured messages and separate system text | Null keeps the original one-user request/smoke; structured role validation before keys; original121 cases plus payload tests |
| System instructions versus message roles | Configured personality→systemInstruction; user text→user; visible answer→model | Text cannot select a system role via HTTP; instructions guide behavior but are not authorization; multilingual/role fixtures |
| Owner identity versus display name | ConversationEndpoints.Owner reads authenticated NameIdentifier; OwnerDisplayName is configurable Anuradha | A display preference cannot grant access; forged owner JSON rejected and Device role403 |
| Session aggregate and atomic turn | Immutable ConversationSession publishes a user/assistant pair together after success | Failed generation never leaves a dangling user turn; history snapshots do not mutate; failure/isolation tests |
| Bounded history versus bounded context | Store retains newest whole pairs; builder may omit additional old pairs for its character budget | Old context is intentionally forgotten; characters are not input tokens; SmallHistoryStillProvidesPreviousTurn/ContextCharacterBudgetTrimsCompletePairs |
| Per-session async serialization | Store reserves a bounded pending slot then awaits an entry semaphore | No registry lock over provider I/O; no FIFO promise, full queues return Busy; concurrent/cancelled-waiter tests |
| Absolute TTL and pinned active entries | Fixed UTC expiry; expired in-use entry counts toward capacity until operations exit | Prevents capacity bypass by creating sessions while expired work remains in flight; expiry/late-commit test |
| Singleton DI lifetime | Cloud shares one ProviderManager across all conversations and monitoring | Preserves quota holds/circuits/usage; globally serialized provider work can consume queued deadlines; HTTP state-persistence fixtures |
| Graceful optional capability | BrainRuntime returns safe Unconfigured/InvalidConfiguration without breaking SignalR | Session management still works; sends return503 until config is fixed and host restarted; real ping regression |
| Typed diagnostics rather than error text | API_KEY_INVALID recognized only in google.rpc.ErrorInfo details | No raw provider message/key copied; ordinary400 remains InvalidRequest, quota precedence retained; seven BUG-001 fixtures |
| Visible text versus private metadata | Adapter skips thought=true parts and ignores signatures; retains numeric thought counts | Unflagged text remains untrusted, no claim to detect arbitrary reasoning; fake HTTP/history exclusion tests |
| Cancellation versus rollback | Request deadline covers session wait and provider generation; token checked before commit | Cannot retract already committed turns or remote charges; uncertain POST must not be blindly retried; HTTP abort tests |
| Live versus mocked evidence | Owner's three-provider smoke succeeded; new Cloud uses a real local host with fake Gemini HTTP in tests | Offline multi-turn success does not establish live conversation/model/language behavior; owner-only smoke remains pending |
| In-memory state and idempotency limits | Sessions/history/provider counters/circuits are process-local | Restart loses them; no durable message ID/replay guarantee or hard spend cap; future task requires separate approval |

All exact symbols/signatures and examples are in CODE_REFERENCE_TASK_0202/CONVERSATION_ENGINE/RUNBOOK. No model text becomes an Agent task or executable command.

- SignalR: persistent bidirectional messaging; the PC initiates an outbound connection, so inbound PC ports are not necessary. Reconnection alone does not guarantee delivery.
- Tool calling: AI proposes structured arguments; ordinary application code validates and executes authorized operations. The model is not the security boundary.
- Idempotency: a repeated task ID must not repeat side effects. Durable storage is necessary to preserve deduplication across restarts.
- CancellationToken: cooperative cancellation in .NET; process termination is a separate concern for CLI tools.
- Windows user session: desktop automation must run in the relevant interactive session; a service in Session 0 cannot simply operate the user desktop.
- PWA voice: HTTPS microphone permission and streaming audio; mobile OS background restrictions require real-device testing.
- Persistent queue: store task state independently of a voice session, including retry/expiry and unknown outcome handling.

For each new concept add: definition, reason for use, relevant source symbols, diagram/example, tradeoffs, failure mode and tests or official reference.

## Foundation concepts introduced on 2026-12-20

The concepts above describe future runtime work. The concepts below correspond to the implemented foundation. CODE_REFERENCE supplies exact paths, signatures and configuration values.

| Concept | Definition / reason / source example | Trade-off / failure mode / verification |
|---|---|---|
| SDK versus target framework versus language | SDK builds the code (`global.json`: 10.0.404); `TargetFramework=net10.0` selects runtime APIs; `LangVersion=14.0` selects C# syntax in all `.csproj` files | Installing a runtime alone cannot build; unsupported SDK cannot compile; `dotnet --info`, restore and build verified |
| Exact SDK pin | `rollForward=disable` and `allowPrerelease=false` keep selection at the observed stable SDK | Reproducible compiler choice but each developer must install it; maintenance/security updates need a deliberate pin change; successful build under 10.0.404 |
| SLNX solution / project | `Lumos.slnx` is XML listing four independently built projects and logical folders | No runtime behavior; bad paths prevent solution traversal; `dotnet sln ... list` and full build verify membership |
| Class library / console / Web SDK | Contracts produces a reusable assembly; Agent an executable; Cloud a web host; `.csproj` SDK and output settings select conventions | A process reference does not start the process; framework/runtime availability matters; build all, Agent run verified; Cloud runtime untested |
| Assembly and project reference | `ProjectReference` adds a build dependency and permits using another assembly's types; Cloud→Contracts and Agent→Contracts | Cycles and reverse infrastructure references erode boundaries; four-case `ProjectReferencesRespectLayerBoundaries` checks declared edges; no wire protocol exists merely because projects reference Contracts |
| Nullable reference types | `Nullable=enable` adds compiler analysis and annotations for possible null references | Analysis does not validate runtime data or guarantee safety; null-forgiving `!` in the test follows a path invariant/assertion; build has 0 warnings |
| Implicit/global usings | SDK supplies common imports with `ImplicitUsings=enable`; Tests adds `Using Include="Xunit"` | Less repetitive source but imports are less visible; ambiguous names can need explicit qualification; all source compiles |
| XML documentation | `///` comments document public APIs; `GenerateDocumentationFile=true` emits production assembly XML | Generation does not prove descriptive completeness; no hand-written public production API yet; test fixture carries XML comments and CODE_REFERENCE documents behavior; three production XML outputs observed |
| Top-level statements | Compiler supplies the entry point for the startup statements in each `Program.cs` | Keeps foundation small; compiler-generated Program types are not designed public contracts; Cloud has framework host lifecycle, Agent exits after stdout; build and Agent smoke run verified |
| Web host / binding / host filtering | `CreateBuilder`→`Build`→`Run` hosts ASP.NET Core; `Urls` controls listener addresses; `AllowedHosts` restricts host headers | Neither setting authenticates callers; configuration overrides can change defaults; HTTP loopback is development-only; static configuration/build checked, startup not tested |
| Configuration and launch profile | ASP.NET Core loads settings and trusted local overrides; `launchSettings.json` supplies Development and a URL for local launch | Launch profile does not apply to every hosting mode; base `Urls` supplies default without profile; secrets must stay out of these files; values cataloged, runtime overrides untested |
| NuGet / framework reference / transitive dependency | Tests restores package references and their dependencies; Cloud uses the SDK-provided ASP.NET shared framework without a package reference | Feeds/caches can fail; transitive versions may change without a lock file; resolved inventory captured in CODE_REFERENCE; restore succeeded; no vulnerability audit claimed |
| xUnit theory and assertion | One public test method with four `InlineData` rows becomes four executable cases; assertions fail when the actual reference set differs | Architecture tests cover structure, not application behavior; tests need the checkout under their build directory and read raw XML rather than evaluated MSBuild imports; 4 passed |
| LINQ and XML/path normalization | The test uses `XDocument` and LINQ to select ProjectReference paths, resolves them to absolute paths and sorts with ordinal case-insensitive comparison | Prevents relative spelling/order differences from hiding real edge changes; follows Windows path semantics; malformed metadata fails the test; all four cases verified |
| Ancestor-based repository discovery | `FindRepositoryRoot()` starts at the test assembly directory and walks parents for `Lumos.slnx` | Independent of shell directory; detached test binaries cannot find source and fail clearly; each theory case exercises discovery |
| Restore / build / test separation | Restore resolves dependencies; `build --no-restore` compiles; `test --no-build --no-restore` executes those binaries | Tests can become stale after code changes, so rebuild first; journal records this order and actual results |
| Git ignore and asset evidence | `.gitignore` excludes generated/local files, while SHA-256 compares the branding asset bytes before/after | Ignore rules cannot replace secret/diff review; a matching hash proves byte preservation, not hosting privacy; representative ignore paths verified and logo unchanged |

At the foundation checkpoint, no task cancellation or asynchronous application I/O existed. Task 02 below now implements cancellable transport; later process/tool code must still follow the cancellation and validation requirements above and in SECURITY.

## Task 02 concepts — actual implementation

The preceding foundation notes describe their historical checkpoint. Task 02 adds the following concepts and uses them in the paths/signatures cataloged in CODE_REFERENCE_TASK_02.

| Concept | Definition and actual example | Trade-off / failure mode / verification |
|---|---|---|
| SignalR | ASP.NET Core hub/RPC layer; AgentRuntime registers ReceiveTask, AgentHub exposes Acknowledge/ReportResult and a typed IAgentClient callback | Connection is not a delivery guarantee; separate acknowledgment/result states; real WebSocket integration tests |
| WebSockets | Persistent bidirectional transport opened outbound by the Agent; runtime explicitly selects WebSockets after authenticated negotiation | Does not itself supply identity, persistence or retry; server restart drops socket; real reconnect and separate-process test |
| DTO / immutable record | TaskRequest and TaskResult describe data rather than execution instructions; e.g. request.Tool is exactly system.ping, result.Output exactly pong | Deserialization still admits null/missing/invalid values unless validated; unknown members refused; ProtocolTests/InvalidTasksAreRejected/MalformedJsonIsRejected |
| Versioned protocol / safe errors | Protocol.Version=1 and ProtocolErrorCode allow explicit incompatible-version rejection without arbitrary error text | No negotiation/upgrades yet; new versions require deliberate compatibility design; unsupported version tests |
| Dependency injection | CloudApplication registers credentials, clock and TaskCoordinator as singletons; framework constructs hub/auth handler per framework lifetime | Shared mutable state must be synchronized; injectable clock enables expiry tests without sleeping; real host exercises DI |
| Authentication | LocalCredentials matches a bearer header to validated identity claims; device ID comes from that mapping | Token length/format cannot prove randomness; environment is not a production vault; missing/invalid configuration/auth tests |
| Authorization | Owner policy can submit/read; Device policy can connect; assignment check further limits which device can report a given task | Authentication alone is insufficient; another valid device still receives Forbidden; role/forged-result tests |
| Concurrency / lock | TaskCoordinator atomically reserves a unique ID and updates state; PingExecutor lock makes repeated concurrent IDs execute once | Never await network I/O under the lock; memory/resource caps trade availability for safety; concurrent submission/dedup tests |
| Task lifecycle | Dispatched means reserved/sent, Running means acknowledged, Succeeded/Failed terminal; nonterminal can become Expired | Send/disconnect does not establish execution outcome; lazy expiry at decision points; state-transition/late-result tests |
| Idempotency / deduplication | Duplicate live task request reuses cached TaskResult; exact repeated terminal report returns None | Cloud POST intentionally returns DuplicateTask rather than silently retrying; finite live cache and process restarts limit guarantee; duplicate delivery/reconnect replay tests |
| Cancellation | Linked tokens bound negotiation, invocation, send and shutdown; Console.CancelKeyPress cancels Agent RunAsync | Cooperative cancellation cannot retract an already delivered request; preserve task correlation after cancelled HTTP dispatch; cancellation tests |
| Reconnection versus initial retry | WithAutomaticReconnect handles established drops; RunAsync separately retries initial StartAsync with capped exponential backoff | Registration must be revalidated; cached results can be UnknownTask after Cloud restart; no automatic re-execution; real restart/initial-retry cancellation tests |
| Channel / TaskCompletionSource | Bounded channel signals restart; tests await registered/received events with RunContinuationsAsynchronously instead of guessed sleeps | Cancellation/timeouts required to prevent deadlock; bounded state polling is still needed for eventual HTTP results; integration deadlines 5–30 seconds |
| UTC / TimeProvider | ProtocolRules requires offset zero and bounded lifetime; Cloud Refresh uses injected clock; ManualClock advances deterministically | Wall-clock skew is tolerated only five seconds into the future; no durable/time-sync guarantees; offset/future/expiry tests |
| Structured safe logging | Log templates emit parsed GUIDs and enum codes rather than interpolated untrusted payloads/exceptions | Framework logs are intentionally suppressed locally; reduced diagnostics traded for avoiding remote-input leakage; synthetic/ephemeral credential log assertions |
| Bounded volatile storage | 4096 Cloud task IDs and 1024 unexpired Agent results; process-local only | Cloud capacity needs restart/operator review; cache loss removes deduplication/recovery guarantees; executor capacity test and restart state-loss test |
| Header-only bearer / local HTTP | .NET clients can send Authorization on negotiation and WebSocket requests; access_token query is explicitly refused | Local HTTP is unencrypted; browser token constraints are irrelevant until a reviewed future mobile/remote phase; HTTP/hub auth tests |
| Real versus mocked integration | Tests bind an ephemeral 127.0.0.1 Kestrel listener and use actual SignalR Client; standalone script starts built DLL processes | TestServer/mocks cannot establish socket/process behavior; this task uses neither for its transport acceptance; TRX/E2E evidence |
| Synthetic credentials | Tests derive intentionally known 32-byte patterns; standalone script uses ephemeral RNG values that are never saved | Test values must never become operational credentials; runbook generates fresh values; source/log review |
| Postman local saved checks | Three v3 request YAML files assert 401 at the owner HTTP boundary; no token or secret variable needed | They verify only unauthenticated HTTP, while xUnit verifies the full authorized transport; lint 0 issues and run 3 assertions passed; no workspace reporting |
| Primary constructors / internal test access | TaskCoordinator and AgentHub declare dependencies in their class parameter lists; AssemblyInfo grants Lumos.Tests access to internal implementation types | Reduces constructor boilerplate without making infrastructure a public application API; friend access is compile-time convenience, not a security boundary; real DI/architecture tests |
| Async disposal and type aliases | await using stops/disposes real host/socket fixtures; `using TaskStatus = Lumos.Contracts.TaskStatus` selects the protocol enum instead of the framework task scheduler enum | Cleanup must run on failure/cancellation; aliases prevent ambiguous type names without changing serialization; integration teardown and clean compilation |

Reference: [Microsoft SignalR .NET client guidance](https://learn.microsoft.com/en-us/aspnet/core/signalr/dotnet-client?view=aspnetcore-10.0) explains separate initial retry and automatic reconnect; [authentication and authorization guidance](https://learn.microsoft.com/en-us/aspnet/core/signalr/authn-and-authz?view=aspnetcore-10.0) covers transport credentials. Actual guarantees in this repository come from its source and the recorded tests, not solely from framework capabilities.

## Phase 02 / Task 01 concepts

| Concept | Definition and implementation example | Trade-off / failure / evidence |
|---|---|---|
| Credential reference versus value | ProviderSettings.CredentialReference is a logical name; only an explicit resolver operation produces an opaque SecretValue | Avoids putting values in JSON/logs/argv; nonempty variable does not prove validity; synthetic mapping tests |
| Secret-store interface / future vault | ISecretStore.ResolveAsync allows environment now or a separately integrated production vault later | User environment is not encrypted production storage; no vault integration claimed; fake vault tests never read real values |
| Precedence / fail closed | EnvironmentSecretStore reads Process first; explicit Windows User fallback only when absent/empty; malformed override does not silently fall back | Stale Process overrides can mask valid User credentials; owner resolves without dumping values; precedence tests |
| Opaque lease / redaction / memory lifetime | SecretValue has no raw getter; internal header attachment, redacted ToString and disposal clearing its managed reference | Managed strings are not securely zeroed; successful output echo redaction is active-key-only; redaction/error tests |
| Single-attempt adapter | GeminiTransport owns one fixed-origin HTTPS SendAsync with header key, no redirects/cookies/application retries | Explicit policy avoids SDK-hidden retries; custom injected code trusted and must honor cancellation; mock HTTP contract test |
| Priority / authorized failover | ProviderManager starts with the lowest Priority; alternate target requires caller flag plus configuration approval after service unavailability | Never alternate projects for quota/billing/policy/auth/input/uncertain failures; gate/hold tests |
| Quota-aware hold / local rate gate | Known restriction sets manager-wide PolicyHold; local RequestsPerMinute queue stops rather than routes around a limit | Not distributed quota enforcement; hold requires operator resolution, no reset-to-evade; restriction/rate tests |
| Exponential backoff and jitter | Wait grows base×2^(attempt−1), with up to25% nonsecurity jitter and local cap; injected fake clock avoids sleeping in tests | Retry-After may be longer than cap and is never shortened; total deadline can stop retries; deterministic retry tests |
| Circuit breaker / cooldown | Consecutive availability failures open a local circuit; after wait, one serialized HalfOpen probe succeeds/closes or reopens | Describes observed state, not guaranteed health; no background probes/charges; recovery tests |
| Async semaphore / whole-operation budget | Manager SemaphoreSlim serializes selection/state/accounting; linked cancellation covers gate, store contract, backoff and HTTP | Snapshot reads wait; cooperative stores/transports must honor tokens; cancellation cannot retract remote accepted work; bounded cancellation tests |
| Unknown versus zero usage | Missing essential TokenUsage counts remain null; Known* aggregates include reported values only | Failed/cancelled requests may be billed; ResponsesWithUsage tracks completeness; missing/cancellation tests |
| Configurable decimal cost estimate | UsageTracker applies configured input/cached/output rates; reasoning counts join output, cached input is not counted twice | Not a tariff lookup/invoice/hard spend cap; any unknown attempt makes cost null; synthetic decimal formula tests |
| Owner-only smoke / charge acknowledgment | Script/console/helper guard precedes real store/network; helper fixes harmless text/128 cap/one attempt per provider | A flag is operational consent, not production authentication; never CI/automatic live execution; mocked acknowledgment/one-call tests, live pending |
| Mocked external HTTP versus real local transport | Gemini tests inject handlers incapable of network access; original SignalR tests still use actual loopback sockets | Mock success does not prove real key/model/quota/billing access;121 tests plus local process regression are separate from live Gemini evidence |
| Empty host bootstrap | Cloud CreateEmptyBuilder explicitly registers Kestrel/routing/console lifetime and safe settings | Avoids default environment enumeration of unrelated secrets; existing API behavior tested unchanged; no Gemini client registered in Cloud |
| Configuration immutability / copying | Required/init provider records plus copied arrays/mappings keep manager state stable across normal callers | Changing a JSON file does not reload an existing instance; validated logical references only, no automatic rotation; config/priority tests |

Current provider contracts/diagrams and all exact symbols are in GEMINI_INTEGRATION, API_KEY_MANAGEMENT, API_USAGE_TRACKING and CODE_REFERENCE_PHASE_02. The historical Phase01 limitations remain; no model-generated text is converted into tasks or executable actions.
