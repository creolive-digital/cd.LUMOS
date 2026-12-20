# Task 02 code reference — 2026-12-20

This catalog supersedes historical startup descriptions in CODE_REFERENCE. All paths are relative to the repository. All source is C# 14/net10.0. The owner's subsequent GitHub publication authorization is recorded in DEV_LOG. Public contract declarations have XML documentation; infrastructure is intentionally assembly-internal, including the hub class (its public members are remotely callable under Device authorization). Tests access internals through AssemblyInfo InternalsVisibleTo, without changing production project references.

## Reading the entries

Each entry's exact signature/path and purpose are combined with its class profile below to define inputs/outputs, dependencies, call flow, validation, exceptions, side effects/security, cancellation/timeout, example, related tests and limitations. Parameters are not operational credentials unless explicitly noted; application code never logs credential/configuration objects or raw exceptions. No helper executes arbitrary input. Synchronous in-memory helpers have no timeout/cancellation parameter because they perform no asynchronous I/O; they terminate over bounded dictionaries/strings. DTO constructors assign fields; they do not validate, perform I/O, throw application validation exceptions or establish identity. Validation occurs at both consuming boundaries.

## Contracts — `src/Lumos.Contracts/Protocol.cs`

Types depend only on .NET framework System.Text.Json attributes/LINQ. JSON uses camelCase through ASP.NET/SignalR defaults, string enum values and disallowed unmapped request/result properties. Generated record value equality supplies exact replay comparison. Record constructors/property accessors and generated equality/copy members have ordinary .NET value/object semantics; no custom effects, retry or cancellation. Example construction: `new TaskRequest(Guid.NewGuid(), Protocol.Version, "pc-one", Protocol.Ping, now, now.AddMinutes(1))` where now has UTC offset zero. All are covered through ProtocolTests and real ConnectivityTests.

| Exact public declaration / members | Inputs and output / purpose / limitations |
|---|---|
| `public static class Protocol` | Compile-time protocol/tool allowlist; no instances or I/O |
| `public const int Protocol.Version = 1` | Only accepted wire version; unknown versions rejected, not negotiated |
| `public const string Protocol.Ping = "system.ping"` | Only supported operation; no executable argument field |
| `public enum TaskStatus` | Dispatched=0, Running=1, Succeeded=2, Failed=3, Expired=4; only allowed transitions described below; numeric/unknown report states never bypass state/payload checks |
| `public enum ProtocolErrorCode` | None, InvalidRequest, UnsupportedProtocol, UnsupportedTool, Expired, DuplicateTask, AgentOffline, Forbidden, UnknownTask, InvalidState, CapacityExceeded, DispatchUnavailable (declaration order starts at zero); no exception text |
| `public sealed record TaskRequest(Guid TaskId, int ProtocolVersion, string TargetDeviceId, string Tool, DateTimeOffset CreatedAtUtc, DateTimeOffset ExpiresAtUtc)` | Immutable input envelope. TaskId nonempty/unique; ProtocolVersion=1; target syntactically valid; tool exact allowlist; timestamps UTC, creation not default or >5 s future, expiry after creation and ≤5 min lifetime; target is selected by authenticated owner, not reporter identity |
| `public sealed record TaskResult(Guid TaskId, int ProtocolVersion, TaskStatus Status, string? Output, ProtocolErrorCode ErrorCode, DateTimeOffset CompletedAtUtc)` | Correlated terminal report. Status success means pong/None; failure means null/non-None defined error. Completion offset zero, ≥created−5 s, ≤now+5 s and <expiry. Sender identity is never taken from this DTO |
| `public sealed record TaskSnapshot(TaskRequest Request, TaskStatus Status, TaskResult? Result)` | Immutable owner-visible state snapshot; null result while pending; terminal expiry can be Cloud-generated |
| `public sealed record AgentConnectionInfo(string DeviceId, int ProtocolVersion, DateTimeOffset ConnectedAtUtc)` | Server-validated registration metadata; excludes connection ID and all credentials |
| `public sealed record ProtocolError(ProtocolErrorCode Code)` | Application HTTP safe error wrapper; framework auth/binding errors may have no body |
| `public static class ProtocolRules` | Shared pure validation; malformed DTOs cannot become executable work |
| `public static bool ProtocolRules.IsDeviceId(string? deviceId)` | Checks length 1–64 and ASCII letters/digits/._- only; null false; no normalization. Called by credentials/settings/request validation. Example `IsDeviceId("pc-one")`; AgentRejectsInvalidTasks and credential/config tests |
| `public static ProtocolErrorCode ProtocolRules.Validate(TaskRequest? request, DateTimeOffset now)` | Shape/ID/device/UTC/lifetime first, then version, tool and expiry; returns safe code, does not throw for malformed DTO fields. Trusted clock now; no external reads. Used by Cloud submit and Agent reception/executor. InvalidTasksAreRejected, AgentRejectsInvalidTasks; no version negotiation/clock synchronization |

## Cloud credentials — `src/Lumos.Cloud/LocalAuthentication.cs`

`internal sealed class LocalCredentials` owns an immutable private copy of the token mapping and owner token. Do not serialize/print it; its ordinary class ToString does not enumerate fields. Startup factory inputs are secrets; outputs are a validated instance or a fixed generic InvalidOperationException. At most sixteen devices; token format is canonical Base64/32 bytes. All values must differ. This checks format, not entropy. No file/network I/O is performed by validation; environment reader dependency is injected for deterministic tests. Application startup calls Load(Environment.GetEnvironmentVariable) before host creation. Tests: CloudRequiresDistinctCredentials and all HTTP/hub authentication tests.

| Exact signature | Purpose / input→output / call flow / errors / example |
|---|---|
| `private LocalCredentials(string owner, Dictionary<string, string> devices)` | Stores already validated private owner/mapping; only Create calls it; no further validation/effects |
| `internal static LocalCredentials Load(Func<string, string?> read)` | Reads LUMOS_OWNER_TOKEN and JSON LUMOS_DEVICE_TOKENS, deserializes dictionary, calls Create; invalid JSON replaced with generic InvalidOperationException without inner JSON/value text. Injected read failures propagate to generic startup catch; example startup Load |
| `internal static LocalCredentials Create(string? owner, IReadOnlyDictionary<string, string>? devices)` | Validates owner/device formats, IDs, 1–16 count and token uniqueness; copies mapping. Generic InvalidOperationException on failure; tests call with synthetic values |
| `internal static bool IsToken(string? token)` | Stack buffer decodes exactly 32 bytes; verifies 44 characters and canonical re-encoding; false for invalid/null; no credential output/logging. Called by Create/Authenticate |
| `internal ClaimsPrincipal? Authenticate(string token)` | Checks token shape; compares against owner then mapped devices with Matches; returns NameIdentifier + Owner/Device principal or null. No body ID trust. Example authentication handler; role/invalid-token tests |
| `private static bool Matches(string candidate, string expected)` | Established CryptographicOperations.FixedTimeEquals over equal-length ASCII encodings; boolean only; invoked only after format validation; no custom cryptography, logs or storage |
| `private static ClaimsPrincipal Identity(string name, string role)` | Builds trusted claims under Local authentication type; inputs derived only from configured identity/constant role; output principal. Does not authorize by itself |

`internal sealed class LocalAuthenticationHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder, LocalCredentials credentials) : AuthenticationHandler<AuthenticationSchemeOptions>` is DI-constructed by the Local scheme. It depends on framework auth/options/encoding and immutable credentials, no external credential lookup or asynchronous I/O. Framework options/logger are not exposed to callers. Its ordinary base authentication logging has fixed scheme/failure text. Host Microsoft diagnostics are suppressed separately.

`protected override Task<AuthenticateResult> HandleAuthenticateAsync()` requires exactly one Authorization header, exact Bearer prefix and 51 total characters; it never reads query tokens. Missing header yields NoResult; malformed/invalid credential yields a fixed failure; validated principal yields AuthenticationTicket. Returned Task is already complete; request abort does not need a token for pure synchronous matching. No raw value/exception is returned. Example: owner HttpClient header used by ConnectivityTests; missing/invalid authentication and incorrect-role cases cover HTTP and real hub negotiation. This is local development bearer auth, not JWT/OIDC, expiry or revocation.

## Cloud registry/store — `src/Lumos.Cloud/TaskCoordinator.cs`

`internal sealed class TaskCoordinator(IHubContext<AgentHub> hub, TimeProvider clock, ILogger<TaskCoordinator> logger)` is a singleton DI service. The injected hub is real SignalR; clock provides trusted UTC; logger receives only GUIDs and validated enums. One private lock protects a per-device current connection dictionary and a Guid→TaskSnapshot dictionary. Capacity=4096 retained task IDs, never automatically evicted. Locks do not span asynchronous send. Except SubmitAsync, operations below are bounded synchronous memory access. No persistence, background expiry timer, automatic retry or durable audit exists. Related integration tests: OwnerToAgentPingPongOverRealWebSocket, DuplicateSubmissionAndDeliveryDoNotRepeatExecution, OfflineDeviceAndUnknownTaskAreExplicit, DevicesCannotForgeResultsOrInvalidTransitions, InFlightExpiryRejectsLateResults, AgentReconnectsAfterCloudRestartWithoutReexecution, AgentCancellationIsGracefulAndDeviceBecomesOffline.

| Exact signature | Purpose, call flow and validation | Output / effects / security / error semantics |
|---|---|---|
| `internal bool Register(string device, string connection)` | Hub supplies authenticated device and framework connection ID; atomically insert if absent | True and UTC metadata on registration; false if another current connection exists; bounded by configured device mapping |
| `internal void Disconnect(string device, string connection)` | Calls IsCurrent under lock | Removes matching current registration only; never marks in-flight tasks failed; old callbacks cannot remove another connection |
| `internal AgentConnectionInfo[] Agents()` | Snapshot registry metadata under lock, sorted by device | New array; excludes credentials/transport IDs; example owner GET /api/agents |
| `internal TaskSnapshot? Get(Guid taskId)` | Calls Refresh under lock | Immutable snapshot or null; may atomically record Expired; owner-only endpoint is outer authorization boundary |
| `internal async Task<(ProtocolErrorCode Code, TaskSnapshot? Snapshot)> SubmitAsync(TaskRequest request, CancellationToken cancellationToken)` | Check cancellation, shared validation, duplicate, online target, capacity; reserve Dispatched; send ReceiveTask outside lock using SendAsync with linked five-second token | None/snapshot on accepted send, safe errors otherwise. Logs parsed ID only. Caller cancellation propagates OperationCanceledException; send/timeout exceptions become DispatchUnavailable without exception details. State remains queryable because delivery may already have occurred. No dispatch retry; POST same ID returns DuplicateTask |
| `internal ProtocolErrorCode Acknowledge(string device, string connection, Guid taskId)` | CheckAssignment under lock; Dispatched→Running; repeated ack permits cached-result reconciliation | Safe code; terminal state not changed. No tool execution/IO. Current device identity mandatory; example Agent ReceiveAsync |
| `internal ProtocolErrorCode Report(string device, string connection, TaskResult? result)` | Reject null; CheckAssignment; exact prior report returns None; otherwise require Running and valid version, enum, output and UTC completion bounds | Atomically store Succeeded/Failed and safe log; Forbidden/UnknownTask/Expired/InvalidState/InvalidRequest on rejection; never accepts an arbitrary reporter body ID or free-form output |
| `private bool IsCurrent(string device, string connection)` | Dictionary match; caller holds lock | Boolean only; internal guard, no independently trusted input |
| `private ProtocolErrorCode CheckAssignment(string device, string connection, Guid id, out TaskSnapshot? task)` | Current connection first, Refresh, existence, assigned device, expiry | Snapshot via out parameter only on lookup; safe code; caller holds lock. No identity inference from result fields |
| `private TaskSnapshot? Refresh(Guid id)` | Existing nonterminal whose deadline passed becomes Expired with safe generated result | Mutates at most one store entry; terminal success/failure unchanged; null if absent. Caller holds lock. Lazy expiry is observed on every state-sensitive operation |

## Hub — `src/Lumos.Cloud/AgentHub.cs`

`internal interface IAgentClient` declares `Task ReceiveTask(TaskRequest request)` as the typed server callback shape. No implementation executes on Cloud; .NET Agent registers that exact callback name. No CancellationToken is serialized as a hub argument. Dispatch uses IHubContext<AgentHub>.Clients.Client(...).SendAsync(nameof(IAgentClient.ReceiveTask), request, token) to pass a real transport cancellation token rather than serialize it. This preserves a typed method-name definition while bounding I/O. Successful send is not an acknowledgment.

`internal sealed class AgentHub(TaskCoordinator coordinator) : Hub<IAgentClient>` carries Device policy at class level. DI supplies singleton coordinator; hub instances and Context are per-framework invocation/connection. Private `string Device` getter reads NameIdentifier from the authenticated claims principal, never from a method argument. Example connection: AgentRuntime WebSocket Authorization header. No public hub endpoint accepts a registration identity parameter.

| Exact public/override signature | Purpose / input→output / effects / errors / cancellation |
|---|---|
| `public override async Task OnConnectedAsync()` | Registers Device/current ConnectionId, then awaits base lifecycle; duplicate registration aborts this connection and throws fixed HubException. No credential/details text. Framework owns connection cancellation; no custom I/O arguments |
| `public override async Task OnDisconnectedAsync(Exception? exception)` | Disconnect matching registry entry, await base; exception is framework lifecycle input and never logged by application. Does not resolve task outcome |
| `public AgentConnectionInfo GetConnectionInfo()` | Returns registered identity/version/UTC metadata through coordinator snapshot; verifies Agent settings against authenticated server identity. Single lookup assumes successful connection registration; inconsistent internal state would throw and detailed hub errors are disabled |
| `public ProtocolErrorCode Acknowledge(Guid taskId)` | Delegates Device, connection and correlation to coordinator; no reporter identity input; synchronous safe code |
| `public ProtocolErrorCode ReportResult(TaskResult? result)` | Delegates trusted Device/current connection plus untrusted result; synchronous safe validation code; no exception text |

Tests exercise actual negotiation, policy enforcement, callback reception, acknowledgment, forged result rejection, expiry, transition/idempotency, disconnect and reconnect. Protocol errors return enums; incompatible method/JSON binding errors remain framework hub errors with detailed output disabled. Hub parameter deserialization is limited to 8192 bytes; no arbitrary command method exists.

## Cloud composition/routes — `src/Lumos.Cloud/CloudApplication.cs`

`internal static class CloudApplication` is the only host composition root; tests call the same builder used by production. Methods:

- `internal static WebApplication Build(LocalCredentials credentials, int port = 5140, TimeProvider? clock = null, ILoggerProvider? logProvider = null)`: reject null credentials (ArgumentNullException) and out-of-range port (generic InvalidOperationException); tests may use 0, Program requires 1–65535. Create Production host with no args, clear configuration, install empty in-memory provider, blank cached URL/port settings, code Listen(IPAddress.Loopback,port), 8192-byte HTTP limit. Configure safe console logs (Microsoft None; optional test capture provider), singleton auth/clock/coordinator, header scheme, role policies, SignalR detailed errors false/max8192/handshake5 s. Build/map routes; returns unstarted WebApplication. No listener until Start/Run. SDK/framework construction errors propagate to generic Program catch; no automatic config retries. Whole test suite and separate-process listener inspection cover composition. Optional test provider/clock are internal injection seams, not remotely configurable APIs.
- `private static async Task<IResult> SubmitAsync(TaskRequest request, TaskCoordinator tasks, CancellationToken cancellationToken)`: minimal-API binding supplies JSON/services/request-abort token; await coordinator submit; return Results.Accepted with Location and snapshot, otherwise Error. No retries; cancellation propagates and cannot retract a possible send. Example POST in RUNBOOK; submission/validation/duplicate/offline tests.
- `private static IResult Error(ProtocolErrorCode code)`: safe JSON ProtocolError plus 404 unknown, 403 forbidden, 409 duplicate/state, 410 expiry, 503 offline/capacity/dispatch, otherwise 400. No input echo/exception details, I/O or cancellation. Tests inspect HTTP status/codes; authentication/binding failures are framework responses outside this helper.

Route delegates: `GET /api/agents` takes injected TaskCoordinator, calls Agents and returns 200 array; `GET /api/tasks/{taskId:guid}` takes bound Guid + coordinator, calls Get, returns 200 snapshot or Error(UnknownTask); `POST /api/tasks` binds SubmitAsync above. All require Owner. `MapHub<AgentHub>("/agentHub")` requires Device through the hub attribute. Invalid JSON/unknown DTO members produce framework 400; malformed route GUID has no route match (404). No query/body/output credential fields. Middleware uses connection RemoteIpAddress (no forwarded headers) to refuse nonloopback 403 and rejects access_token query 400 before calling next. Only SignalR's non-credential negotiation/connection query data is needed. Async middleware next uses framework request lifetime; no application-controlled remote I/O is started there.

Cloud `src/Lumos.Cloud/Program.cs` is an async compiler-generated top-level entry block, not a hand-written public API. Reject nonempty application args; load credentials before host; parse LUMOS_PORT/default5140; Build then RunAsync under async disposal. Framework host lifetime handles Ctrl+C. Exit 0 normally, 2 on startup/host failure with fixed message and no exception content. Credential/config/socket errors never print credential values. Verified real executable startup through the PowerShell script; configuration failure through unit loader tests and inspected startup ordering. No production identity or deployment exists.

## Agent settings — `src/Lumos.Agent/AgentSettings.cs`

`internal sealed class AgentSettings` holds read-only `Uri CloudAddress`, `string DeviceId`, `string Token`. Token property is internal for header construction and is never serialized/logged; ordinary class ToString does not enumerate it. `internal AgentSettings(Uri address, string deviceId, string token)` validates HTTP/literal loopback/port≥1, root path, no userinfo/query/fragment, device syntax and canonical Base64/32-byte token; otherwise fixed InvalidOperationException. It assigns trusted settings only, with no I/O. `internal static AgentSettings Load(Func<string, string?> read)` reads LUMOS_CLOUD_URL/default http://127.0.0.1:5140, LUMOS_DEVICE_ID, LUMOS_DEVICE_TOKEN; invalid URI/settings fail generically. Environment read failures reach generic Program catch. Example startup in RUNBOOK. AgentConfigurationRejectsUnsafeAddresses checks absent config, public/DNS/credential-bearing/query URLs. Credentials from another device cannot silently establish the configured identity: registration verifies returned ID.

## Agent tools/cache — `src/Lumos.Agent/PingExecutor.cs`

`internal static class PingTool` exposes `internal static string Execute()` → fixed `"pong"`; no arguments/dependencies/I/O/permissions/errors/cancellation. No command interpreter exists. `internal sealed class PingExecutor(string deviceId, int capacity = 1024)` captures validated local identity and internal capacity, owns locked cache; `internal int ExecutionCount { get; private set; }` is a count of actual tool calls used by diagnostic assertions (read after synchronized completion).

| Exact signature | Purpose / I/O / flow / error / security / verification |
|---|---|
| `internal TaskResult Execute(TaskRequest? request, DateTimeOffset now)` | Under lock shared validation→target check→purge expired cache→exact cached replay or conflict/capacity failure→PingTool→cache success/count++. Returns safe Failed DTO on malformed/expired/unsupported/unrelated/capacity/conflicting input; no exception for invalid DTO. No external I/O/cancellation/retry. Duplicate request never re-executes while live. AgentRejectsInvalidTasks, atomic bounded dedup and real duplicate/reconnect tests |
| `internal TaskResult[] Results(DateTimeOffset now)` | Purge expired entries under lock then snapshot cached results for reconnection. No tools run; no asynchronous work. RegisterAsync consumes this; actual reconnect test |
| `private void Purge(DateTimeOffset now)` | Removes only expired IDs from bounded dictionary; caller holds lock. Does not evict a live ID to free capacity. Invalid/expired input was rejected before any execution; dedup expiry/capacity tests |
| `private static TaskResult Failure(Guid id, ProtocolErrorCode code, DateTimeOffset now)` | Constructs versioned Failed/null-output result with caller's safe code/correlation/time; no I/O or arbitrary error string. Invalid-task tests |

Failures are not successful-execution cache entries. Repeated rejected work cannot repeat a prior successful operation while its validated request remains live. Restart loses cache; durable deduplication is excluded. Clock now is trusted internal UTC from TimeProvider.

## Agent transport — `src/Lumos.Agent/AgentRuntime.cs`

`internal sealed class AgentRuntime` owns one connection per instance and one persistent PingExecutor across reconnects. `internal PingExecutor Executor { get; }` exposes the bounded executor to internal diagnostics/tests only. `internal event Action<AgentConnectionInfo>? Registered` signals validated registration (also used for deterministic test synchronization); subscriber exceptions are treated as registration failures, so no remote subscriber exists in production.

| Exact signature | Purpose / input-output / dependencies and call flow | Validation, side effects, exceptions, cancellation and limitations |
|---|---|---|
| `internal AgentRuntime(AgentSettings settings, ILogger<AgentRuntime> logger, TimeProvider? clock = null)` | Validated settings/logger/clock→construct HubConnection with header Authorization, WebSockets transport, no negotiation redirects, reconnect0/1/2/5; register ReceiveTask handler and Reconnected/Closed callbacks | Does not open socket yet; secret only in internal header. Reconnected calls RegisterAsync; failure emits fixed warning and signals bounded restart channel; Closed signals restart without logging exception. Construction errors reach Program generic catch. Real transport tests |
| `internal async Task RunAsync(CancellationToken cancellationToken)` | Once-only guard, repeatedly StartAsync+RegisterAsync, await bounded restart channel; stop/retry with 250 ms exponential delay capped5 s | Second call throws InvalidOperationException. Clears stale channel signals before start. Start timeout5 s; retry warnings fixed; cancellation returns normally. Stop finally5 s and disposal wait5 s; unexpected shutdown timeout/error can propagate to generic Program catch. No task replay; current connection may automatically reconnect while outer loop awaits close. Initial retry/connected cancellation/restart tests |
| `private async Task RegisterAsync(CancellationToken cancellationToken)` | Linked5 s Invoke GetConnectionInfo, verify returned identity/version, log fixed registration, raise event, snapshot executor results and ReportAsync each without execution | Mismatched identity/version throws generic InvalidOperationException; caller retry/reconnect handles errors without logging exception. Shared deadline bounds reconciliation; failed/expired/unknown reports logged by enum. Real registration/reconnect/replay tests |
| `private async Task ReceiveAsync(TaskRequest request)` | Validate shape/expiry/target first; invalid task returns fixed warning; linked5 s Acknowledge invocation; require None; execute/dedup; ReportAsync | Task ID is parsed Guid; logs only ID/code. Token links worker shutdown. Callback catches exceptions into fixed warning; cached success remains available for reconnect if reporting fails. No custom remote command execution. Happy/duplicate/cancellation tests plus shared rejection unit tests |
| `private async Task ReportAsync(TaskResult result, CancellationToken cancellationToken)` | Invoke ReportResult using caller token; log parsed ID and enum response | No automatic execution or network retry here. Transport exceptions propagate to callback/lifecycle safe handlers; exact terminal result replay accepted by Cloud. UnknownTask after Cloud restart is expected; reconnect test |

Agent `src/Lumos.Agent/Program.cs` is an async top-level entry block: refuse application args, load validated settings, create cancellation source/logger, subscribe Console.CancelKeyPress (Cancel=true; cancel source), run once, detach handler in finally/dispose. Exit 0 normally or fixed error/2 on failure. No secret/exception/URL logging. No tokens in process arguments. Ctrl+C works in the actual console; automated tests exercise the same cancellation-token lifecycle, while the standalone script terminates only its own temporary children after verifying transport.

## Test classes/functions

Files below depend on the same three referenced production assemblies plus unchanged xUnit packages and transitive SignalR client. No mocked transport/TestServer/new test packages. Test fixture credentials are intentionally synthetic Base64 encodings of repeated bytes 1/2/3 (never operational). Tests write only safe IDs/codes; real Kestrel ports are ephemeral loopback. All async network operations receive fixture cancellation tokens (30 s overall) or five-second HttpClient timeouts; registration waits ≤10 s; fixture stop5 s. Invalid assertions throw xUnit failures; malformed/unavailable infrastructure propagates a test failure rather than marking success. Pure unit methods have no I/O except task scheduling; no cancellation necessary. All parameterless test fixture constructors are implicit and effect-free unless explicitly listed.

`tests/Lumos.Tests/ProtocolTests.cs`, `public sealed class ProtocolTests`:

| Exact public signature | Inputs/purpose/example and assertions |
|---|---|
| `public void AgentRejectsInvalidTasks(string kind, ProtocolErrorCode expected)` | Ten InlineData cases mutate one fixed request: null/ID/device/version/tool/expiry/offset/future/lifetime/unrelated device. Execute directly; assert Failed/code/null output/count0. Verifies no invalid work executes |
| `public async Task DeduplicationIsAtomicBoundedAndExpiryAware()` | Twenty concurrent identical calls at capacity1; exact same result/count1; conflicting request DuplicateTask, new ID CapacityExceeded, old expired rejected, new post-expiry ID allowed. No network |
| `public void CloudRequiresDistinctCredentials(string kind)` | Five synthetic dictionary/environment-reader cases: missing/owner format/empty devices/reused token/invalid JSON. Load throws fixed InvalidOperationException; exception text excludes synthetic tokens |
| `public void AgentConfigurationRejectsUnsafeAddresses(string address)` | Four InlineData URI cases plus missing settings; constructor/Load must throw InvalidOperationException; no actual external connection is attempted |

`tests/Lumos.Tests/ConnectivityTests.cs`, `public sealed class ConnectivityTests(ITestOutputHelper output)` receives safe xUnit output sink, no I/O in constructor. Public test signatures all return Task and take no parameters unless listed:

| Exact method signature | Purpose / flow / related implementation and output evidence |
|---|---|
| `public async Task OwnerToAgentPingPongOverRealWebSocket()` | Real host+AgentRuntime; event registration→owner POST202/Location→GET terminal→pong/correlation; list agent identity; assert all synthetic tokens absent from captured logs; outputs safe IDs |
| `public async Task HttpAuthenticationAndRolesAreEnforced(string kind, int expected)` | Three fixtures (missing, invalid, device); GET agents/status and POST task each match401/401/403 |
| `public async Task HubAuthenticationAndRolesAreEnforced(string kind, int expected)` | Missing/invalid/owner hub StartAsync produces HttpRequestException401/401/403; access_token query rejected400; no auth disabling |
| `public async Task InvalidTasksAreRejected(string kind, int status, ProtocolErrorCode code)` | Unsupported tool/version, empty ID, expired request→400/410 plus safe error enum, before transport dispatch |
| `public async Task MalformedJsonIsRejected(string json)` | Invalid JSON, null, executable extra property→400; raw body not echoed; no tool |
| `public async Task OfflineDeviceAndUnknownTaskAreExplicit()` | No connected device→503 AgentOffline; GET original ID404 proves no reservation |
| `public async Task DuplicateSubmissionAndDeliveryDoNotRepeatExecution()` | Eight simultaneous POSTs→one202/seven409; send same request through real hub a second time; wait safe report logs as synchronization; count remains1 and identical terminal snapshot |
| `public async Task DevicesCannotForgeResultsOrInvalidTransitions()` | Two distinct authenticated sockets; TCS await assigned reception; other device Forbidden, unknown ID UnknownTask, premature report InvalidState, bad output InvalidRequest, proper ack/result None, exact report replay None, altered terminal InvalidState |
| `public async Task InFlightExpiryRejectsLateResults()` | ManualClock+real sockets; submit then advance11 s past10 s expiry; GET Expired, late ack/result Expired |
| `public async Task AgentReconnectsAfterCloudRestartWithoutReexecution()` | Successful ping; dispose actual Cloud listener, restart same port, await real automatic re-registration; old state404, manual same-ID resubmission returns cached pong/count1, fresh ping succeeds/count2. Demonstrates volatile Cloud loss and retained live Agent dedup; emits safe reconnect evidence |
| `public async Task AgentCancellationIsGracefulAndDeviceBecomesOffline()` | Registered worker cancelled/disposed; Completion succeeded; bounded wait registry empty; new task503 |
| `public async Task InitialConnectionRetryStopsOnCancellation()` | Reserve/release ephemeral loopback port, real worker cannot connect; bounded wait for safe retry log, cancel and await success. Port reuse race is a local test-environment limitation |
| `private static async Task WaitUntilAsync(Func<bool> condition, CancellationToken cancellationToken)` | Check synchronized observable condition every10 ms until true; cancellation propagates, no unbounded sleeps. Used for registry/log eventual consistency; predicate does not execute external input |

`tests/Lumos.Tests/LocalTestHost.cs` helper types and exact signatures:

| Type / signature | Purpose / inputs→outputs / effects, errors, security, cancellation and examples |
|---|---|
| `internal sealed class LocalTestHost : IAsyncDisposable` | Owns real WebApplication, HTTP owner client, address,30 s deadline and TestLogs. OwnerToken/DeviceToken/OtherToken getters derive fixed synthetic bytes, no secret lookup |
| `internal static async Task<LocalTestHost> StartAsync(int port = 0, TimeProvider? clock = null)` | Construct synthetic credential mapping, same CloudApplication.Build, await StartAsync(deadline), resolve actual server address and owner client; fixture returned. Host errors fail test; port0 ephemeral, nonzero only restart test |
| `internal HttpClient Client(string? token = null)` | New nonredirecting client at fixture address/5 s timeout; optional bearer header; no shell/secret persistence. Caller disposes |
| `internal HubConnection Connection(string? token)` | Build unstarted real WebSocket connection with optional header; no mocked handler. Caller starts/disposes; authentication-negative tests |
| `internal async Task<HubConnection> ConnectAsync(string? token = null)` | Default assigned-device synthetic token; start+GetConnectionInfo using deadline; returns registered connection, exceptions fail test |
| `internal TaskRequest Request()` | Fresh GUID/version1/pc-one/ping/current UTC/one-minute expiry; no I/O, no fixed ID reuse |
| `internal async Task<TaskSnapshot> WaitForResultAsync(Guid taskId)` | Real authenticated HTTP poll every10 ms to terminal using deadline; null assertion and timeout fail test; no hidden state read |
| `public async ValueTask DisposeAsync()` (LocalTestHost) | Dispose owner client, stop Cloud within5 s, dispose host/deadline; called by await using/finally. Stops only fixture, no unrelated process |
| `internal sealed class RunningAgent : IAsyncDisposable` | Owns cancellation, registration channel, logger and actual AgentRuntime/Completion task |
| `internal RunningAgent(Uri address, TestLogs logs)` | Synthetic assigned identity, configure capture logger, subscribe Registered to channel, start RunAsync; tests await channel before HTTP dispatch |
| `internal async Task<AgentConnectionInfo> RegisteredAsync()` | Read next registration event with10 s bound; timeout fails test; used for first connection and reconnect |
| `public async ValueTask DisposeAsync()` (RunningAgent) | Cancel token, await worker ≤10 s, dispose token/logger; exceptions fail test, no forced process termination |
| `internal sealed class TestLogs : ILoggerProvider, ILogger` | ConcurrentQueue safe capture; used by Cloud/Agent for no-token assertions |
| `public ILogger CreateLogger(string categoryName)` | Return same capture instance; category ignored intentionally; no side effects besides later logging |
| `public IDisposable? BeginScope<TState>(TState state) where TState : notnull` | Returns null; no scope accumulation or sensitive state retention |
| `public bool IsEnabled(LogLevel logLevel)` | True for capture; host logging filters still apply; no I/O |
| `public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)` | Format supplied log state into concurrent queue; tests only, no persistence; formatter exceptions propagate as test errors |
| `public void Dispose()` (TestLogs) | No-op capture disposal; shared capture remains available for test assertions |
| `internal sealed class ManualClock(DateTimeOffset now) : TimeProvider` | Holds test-controlled `Now { get; set; }`; never changes machine time; sequential expiry-test advancement only |
| `public override DateTimeOffset GetUtcNow()` | Return ManualClock.Now; no I/O; expiry test injects it into Cloud |

Original public ProjectStructureTests/ProjectReferencesRespectLayerBoundaries and private FindRepositoryRoot are unchanged and remain documented in CODE_REFERENCE. Architecture tests still verify the same reference edges; no test rewrites those requirements. Run all examples through `dotnet test Lumos.slnx --no-build --no-restore` after building. Tests require the checkout; they are not standalone copied binaries or production security certification.

## Configuration, dependencies and development tools

| Setting / dependency / path | Purpose, exact input/output and effects | Validation / security / test references / limitations |
|---|---|---|
| Environment LUMOS_OWNER_TOKEN | Cloud owner header credential, canonical Base64 of32 bytes | Required, unique across all configured tokens; no default; CloudRequiresDistinctCredentials |
| Environment LUMOS_DEVICE_TOKENS | Cloud JSON object deviceId→token,1–16 entries | Required valid IDs/canonical distinct tokens; snapshots at startup; no dynamic reload |
| Environment LUMOS_PORT | Cloud port, default5140 | Program integer1–65535 only; Build test seam permits0; explicit loopback listener inspected by script |
| Environment LUMOS_DEVICE_ID, LUMOS_DEVICE_TOKEN | Agent identity and its own canonical token | Required; registration ID must match credential-derived server response; missing/unsafe config tests |
| Environment LUMOS_CLOUD_URL | Agent root URL, default http://127.0.0.1:5140 | HTTP literal loopback only, no userinfo/query/fragment/path; no credential arguments; unsafe address tests |
| Cloud builder role policies / scheme | Local auth; Owner for3 HTTP routes, Device forhub | Explicit authenticated role + assignment checks;401/403 integration cases |
| Cloud limits | HTTP/hub8192 bytes; handshake5 s; registry/config≤16devices; tasks≤4096; detailed hub errors false | Memory bounded for this slice; no rate limiter, durable state or complete DoS defense |
| Agent limits | Success cache1024; task life≤5min; future skew≤5s; call/start/registration5s; retry250ms→5s; reconnect0/1/2/5s; stop5s+dispose5s | No whole-process lifetime limit; retries continue until cancellation; cancellation/dedup/reconnect tests |
| Cloud appsettings.json and Properties/launchSettings.json | Historical foundation logging/URL/profile files retained | Cloud composition deliberately ignores their runtime overrides and forces Production semantics; cached URLs/ports blanked; coded loopback authoritative; RUNBOOK uses --no-launch-profile |
| Both AssemblyInfo.cs | `[assembly: InternalsVisibleTo("Lumos.Tests")]` | Compile-time test access, no remote API or runtime credentials; no strong-name trust boundary claimed |
| Agent PackageReference Microsoft.AspNetCore.SignalR.Client10.0.15 | Actual SignalR .NET transport; new direct NuGet dependency | Restore/build and real WebSocket tests; no server-side SignalR NuGet needed (shared framework) |
| Agent PackageReference Microsoft.Extensions.Logging.Console10.0.15 | Safe Agent console logging; new direct dependency | Missing dependency was found/fixed in intermediate build; final build clean |
| New transitive packages, all10.0.15 | Microsoft.AspNetCore.Connections.Abstractions; Http.Connections.Client/Common; SignalR.Client.Core/Common/Protocols.Json; Microsoft.Extensions.Configuration/Abstractions/Binder; DependencyInjection/Abstractions; Features; Logging/Abstractions/Configuration; Options/ConfigurationExtensions; Primitives | Agent resolves18 transitives; Tests additionally inherits both direct Agent packages. .NET networking/DI/config/logging infrastructure only; no Gemini/automation/database packages. Exact inventory command recorded in DEV_LOG; original test packages/versions unchanged |
| postman/collections/local-security/.resources/definition.yaml | v3 collection metadata and nonsecret base_url default | Local only, no workspace initialization/upload; no token variables |
| Three *.request.yaml files | GET agents, POST tasks {}, GET sample task ID; noauth, each afterResponse script asserts401 | collection lint0 errors/warnings, live run3 requests/3 assertions pass; never substitutes for authorized SignalR tests; no credential/process arguments |
| `scripts/Verify-LocalConnectivity.ps1` / `[CmdletBinding()] param([switch] $RunPostman)` | Windows development script, no named functions: verify Debug DLLs; RNG ephemeral credentials; reserve/release loopback port; ProcessStartInfo fixed dotnet DLL arguments and role-limited child env; start Cloud/Agent; bounded HTTP registration/submit/result polling; verify Windows listener; optional noauth Postman process; cleanup own children/captures |60 s deadline for main flow; each HTTP request3s; postman WaitForExit uses deadline; child cleanup wait5s. Missing DLL/child exit/network/status/correlation/nonloopback/postman/log-secret failure throws fixed safe errors. Child kill is limited to script-owned temporary verification processes, not a production stop mechanism. No secrets persisted or printed; no global/User environment changes. Runbook `./scripts/Verify-LocalConnectivity.ps1 -RunPostman`; actual separate-process evidence in DEV_LOG. Local ephemeral port can race another process; failure is explicit, never kill unrelated listener |

Exact new Agent transitive inventory (each resolved at **10.0.15**; purposes are networking/protocol, configuration, DI, logging/options infrastructure as named):

```text
Microsoft.AspNetCore.Connections.Abstractions
Microsoft.AspNetCore.Http.Connections.Client
Microsoft.AspNetCore.Http.Connections.Common
Microsoft.AspNetCore.SignalR.Client.Core
Microsoft.AspNetCore.SignalR.Common
Microsoft.AspNetCore.SignalR.Protocols.Json
Microsoft.Extensions.Configuration
Microsoft.Extensions.Configuration.Abstractions
Microsoft.Extensions.Configuration.Binder
Microsoft.Extensions.DependencyInjection
Microsoft.Extensions.DependencyInjection.Abstractions
Microsoft.Extensions.Features
Microsoft.Extensions.Logging
Microsoft.Extensions.Logging.Abstractions
Microsoft.Extensions.Logging.Configuration
Microsoft.Extensions.Options
Microsoft.Extensions.Options.ConfigurationExtensions
Microsoft.Extensions.Primitives
```

All project references, SDK pin, nullable/language/XML settings and original xUnit versions remain unchanged from foundation. Restore writes only standard build/package caches; runtime state is memory-only. No Task 02 commit, push, deployment or next-phase action is performed automatically.
