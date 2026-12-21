# Task 02.02 code reference — 2026-12-21

All signatures below are source declarations with line wrapping/namespace qualification omitted; rows plus their shared class profile define inputs/outputs, validation, dependencies/flow, effects, errors, cancellation, security, examples/tests and limitations. Paths are repository-relative. Public production APIs have XML documentation. No new NuGet packages. Configurations are nonsecret, record/init members assign values without I/O, generated equality/copy members have ordinary record semantics, and parameterless configuration/test constructors only initialize defaults.

Read [CONVERSATION_ENGINE.md](CONVERSATION_ENGINE.md) for every DTO/config property, numeric bound, endpoint/status, sequence/state diagram and known limit; [RUNBOOK.md](RUNBOOK.md) for exact operator commands; [BUG_TRACKER.md](BUG_TRACKER.md) for the resolved incident; DEV_LOG for actual command/results. No function executes commands/tools or automatically collects PC data. Store/service owner parameters are trusted identities supplied by the server; neither display names nor body fields establish identity. Prompt/output DTOs override ToString to avoid accidental content formatting. No logs contain conversation text, keys or raw provider errors.

## Visible data — src/Lumos.Brain/ConversationModels.cs

All types public/sealed where declared records; all DTO fields are constructor parameters/read-only init properties. Constructors have no validation/I/O; store/service/adapter enforce the consuming boundary. Examples: ConversationTests and real HTTP ConversationApiTests; failures are typed outcomes, not exception messages.

| Exact declaration / method | Purpose / fields / security and tests |
|---|---|
| `public enum ConversationRole` | User=0,Assistant=1; source XML describes each; wire strings, Assistant maps to model. Not client message input. MultiTurnContextAndPersonalityAreStructuredAndIsolated |
| `public enum ConversationStatus` | Succeeded,InvalidRequest,NotFound,CapacityExceeded,Busy,Cancelled,DeadlineExceeded,ProviderUnavailable,ProviderFailed, declaration order starts0; safe string wire outcomes; all conversation tests |
| `public sealed record ConversationMessage(Guid MessageId, ConversationRole Role, string Content, DateTimeOffset CreatedAtUtc)` | Unique server message, bounded untrusted visible text/UTC; no thought/signature fields; successful complete turns only |
| `public override string ToString()` on ConversationMessage | Returns ID/role only, omits Content; pure/no errors/I/O/cancellation |
| `public sealed record ConversationSession(Guid ConversationId, DateTimeOffset CreatedAtUtc, DateTimeOffset ExpiresAtUtc, IReadOnlyList<ConversationMessage> Messages)` | Immutable bounded history snapshot; owner mapping stays inside store; process-local TTL |
| `public override string ToString()` on ConversationSession | ID only, no history; pure |
| `public sealed record ConversationSummary(Guid ConversationId, DateTimeOffset CreatedAtUtc, DateTimeOffset ExpiresAtUtc, int MessageCount)` | Bounded metadata-only listing; no user text or authenticated owner identifier |
| `public sealed record ConversationMessageRequest(string Text, int MaxOutputTokens = 256, bool AuthorizeTransientFailover = false)` | Strict unknown-field rejection; text-only owner request; no role/owner/system/tool fields. InvalidInputDoesNotResolveCredentials/InvalidMessageJsonIsRejected |
| `public override string ToString()` on ConversationMessageRequest | Fixed redacted label; no text |
| `public sealed record ConversationOutcome(ConversationStatus Status, ConversationSession? Session = null, GenerationResult? Generation = null)` | Safe result. Failure session null; service always blanks generation.Text; history contains visible answer on success |
| `public override string ToString()` on ConversationOutcome | Status only; excludes history/text |

## Configuration — src/Lumos.Brain/ConversationConfiguration.cs

`public sealed record ConversationOptions`: all public init int properties: MaxSessions=64, MaxHistoryMessages=20, MaxMessageCharacters=4000, MaxAssistantCharacters=8192, MaxContextCharacters=24000, SessionLifetimeMinutes=60, RequestTimeoutMilliseconds=30000, MaxPendingPerSession=4. Every range/meaning is in CONVERSATION_ENGINE. No effects on construction; pure immutable policy. `public void Validate()` rejects invalid ranges/even-history rule with fixed InvalidOperationException; no I/O/token required. ConfigurationBoundsAreEnforced.

`public sealed record LumosPersonalityOptions`: public init string Name="LUMOS", OwnerDisplayName="Anuradha", SystemInstructions=the checked-in multilingual/no-tools/no-unverified-success guidance. Display preference is explicitly owner-supplied nonsecret data, not auth. `public void Validate()` checks bounded labels/instructions/no NUL, fixed InvalidOperationException. `private static bool SafeLabel(string? label)` returns nonblank≤64/no-control validation. No I/O/cancellation. Configurable instruction content is trusted operator configuration, not a security boundary. MultiTurnContextAndPersonalityAreStructuredAndIsolated/ConfigurationBoundsAreEnforced.

`public sealed record ConversationConfiguration`: public init ConversationOptions Conversation=new(); public init LumosPersonalityOptions Personality=new(). JSON rejects unmapped properties. `public static async Task<ConversationConfiguration> LoadAsync(string path, CancellationToken cancellationToken)`: trusted local path→open≤64 KiB stream→case-insensitive deserialize→null/range/personality validation→construct context builder to check budget→validated settings. File I/O honors token; cancellation propagates. JSON/I/O/access/argument/not-supported errors become fixed InvalidOperationException without values/inner errors; invalid bounds already throw safe InvalidOperationException. No credential resolution or request. Example config/conversation.json. NonsecretConversationConfigurationLoads and MissingOrInvalidGeminiConfigurationPreservesSignalR.

## Provider context — src/Lumos.Brain/StructuredGeneration.cs and existing provider files

| Exact signature / property | Purpose / validation / effects / exceptions and tests |
|---|---|
| `public sealed record GenerationMessage(ConversationRole Role, string Text)` | One visible text part, no tools/signatures; DTO creation no I/O/validation; validated before lookup |
| `public override string ToString()` on GenerationMessage | Role only, excludes Text |
| `public sealed record GenerationContext(string SystemInstruction, IReadOnlyList<GenerationMessage> Messages)` | Separate system instruction plus alternating visible contents; constructor assignment only |
| `public override string ToString()` on GenerationContext | Fixed redacted label |
| `internal static class GenerationRequestRules` / `internal static bool TrySnapshot(GenerationRequest? request, out GenerationRequest snapshot)` | Shared pure bound checks: one-shot prompt1–8192/output1–1024; structured system1–8192, odd1–41 alternating User/Assistant, last user equals Prompt, each text≤8192, total≤32768; copies message array read-only before async work. False for invalid input, out=null on failure. Trusted IReadOnlyList implementation must obey its contract. InvalidStructuredContextFailsBeforeSecrets, all original request tests |
| Existing `public sealed record GenerationRequest(string Prompt, int MaxOutputTokens = 128, bool AuthorizeTransientFailover = false)` now has `public GenerationContext? Context { get; init; }` | Null preserves old one-shot REST payload and smoke behavior; nonnull requires structured rules. Existing redacted ToString unchanged. No new execution fields |
| Existing `public async Task<GenerationResult> ProviderManager.GenerateAsync(GenerationRequest request, CancellationToken cancellationToken)` | Now calls TrySnapshot before any credential/state/I/O, then unchanged singleton resilience/accounting policies. Signature/three request ctor parameters remain compatible; 121 baseline cases retained |
| Existing `public async Task<ProviderReply> GeminiTransport.GenerateAsync(ProviderSettings provider, SecretValue secret, GenerationRequest request, CancellationToken cancellationToken)` | Shared validation/snapshot; one-shot contents user only, otherwise mapped user/model and separate systemInstruction. Fixed HTTPS/header-only key/capped body/cancellation/error rules unchanged. FunctionCall refused; thought=true skipped, nonboolean thought invalid, signatures never retained; no extra request/retry. Real Cloud fake-HTTP flow verifies payload/thought/usage |
| Existing `private static GenerationStatus Classify(HttpStatusCode code, JsonElement? root)` | Preserve restriction precedence; authentication also checks typed invalid-key helper; no error.message parsing |
| New `private static bool HasInvalidApiKeyReason(JsonElement? root)` in GeminiTransport.cs | Bounded JSON object/error/details-array traversal; exact @type type.googleapis.com/google.rpc.ErrorInfo and reason API_KEY_INVALID. Null/malformed/unrelated details false; no raw message/metadata/key output. InvalidApiKeyReasonIsClassifiedSafely:7 cases |
| Existing public enums GenerationStatus,ProviderHealth,CircuitState | Add JSON string converters for typed owner HTTP metadata; values/semantics unchanged, no secret data. Original safe ToString/smoke output preserved |

## Context builder — src/Lumos.Brain/PromptContextBuilder.cs

`public sealed class PromptContextBuilder` captures immutable options and a private system string; no external dependencies/I/O. It never loads files/PC information/history from another owner. Model language/identity behavior is instruction guidance, not proof of accuracy.

- `public PromptContextBuilder(ConversationOptions options, LumosPersonalityOptions personality)`: null guards→Validate both→prefix configured name/display preference to instructions→ensure maximum user turn fits context budget. ArgumentNullException or fixed InvalidOperationException; no key lookup. Examples ConversationRig/BrainRuntime.
- `public GenerationContext Build(IReadOnlyList<ConversationMessage> history, string text)`: trusted store-validated complete turns plus pending user→take newest MaxHistoryMessages→drop oldest pairs while character budget exceeded→append User→read-only structured context. Null history ArgumentNullException; bad/oversized/NUL user text fixed ArgumentException; history is trusted validated input, not an arbitrary remote collection. Synchronous bounded work, no cancellation/I/O. Does not mutate stored snapshots. SmallHistoryStillProvidesPreviousTurn, ContextCharacterBudgetTrimsCompletePairs, MultiTurnContextAndPersonalityAreStructuredAndIsolated.

## Store — src/Lumos.Brain/InMemoryConversationStore.cs

`public interface IConversationStore` defines the five signatures below (without the implementation's public/async modifiers). `public sealed class InMemoryConversationStore : IConversationStore` implements them. Pure create/list return safe status/empty list for invalid owners; async operations may propagate OperationCanceledException. Auth is supplied externally; owner format1–128 ASCII letters/digits/._-. Registry bounded by options. No persistence/credentials/logging.

`public InMemoryConversationStore(ConversationOptions options, TimeProvider? clock = null)`: null/Validate guards, capture policy and UTC clock (default System), initialize bounded dictionaries lazily. ArgumentNullException/InvalidOperationException; no I/O.

| Exact implementation signature | Inputs/outputs, call flow/effects, errors/cancellation/tests |
|---|---|
| `public ConversationOutcome Create(string ownerId)` | Validate owner→lock→purge idle expired→capacity→UUID/UTC/fixed TTL/read-only empty history→insert. InvalidRequest/CapacityExceeded/Succeeded; bounded sync. LifecycleAndOwnerIsolationAreEnforced/HistoryContextAndCapacityAreBounded |
| `public IReadOnlyList<ConversationSummary> List(string ownerId)` | Lock/purge→owner+active filter→sorted metadata array; invalid owner empty. No I/O/cancellation; does not wait on generation |
| `public Task<ConversationOutcome> ReadAsync(string ownerId, Guid conversationId, CancellationToken cancellationToken)` | ProcessAsync read mode, authorized synchronized immutable snapshot; expiry/foreign/missing NotFound |
| `public Task<ConversationOutcome> DeleteAsync(string ownerId, Guid conversationId, CancellationToken cancellationToken)` | ProcessAsync deletion mode→remove authorized entry under lock after gate; returns Succeeded without history; no remote delete. QueuedCancellationReleasesCapacityAndDeleteSerializes |
| `public Task<ConversationOutcome> UpdateAsync(string ownerId, Guid conversationId, Func<ConversationSession, CancellationToken, Task<ConversationOutcome>> update, CancellationToken cancellationToken)` | Null callback ArgumentNullException; ProcessAsync serializes trusted callback without registry lock, validates successful complete-turn result and rechecks expiry/member/token before copying commit. Failed result cannot publish session. Callback exceptions propagate to service safe wrapper; callbacks must honor cancellation/not reenter same session. No automatic retries |

Private `sealed class Entry(string owner, ConversationSession session)` captures Owner, Session, Gate=new SemaphoreSlim(1,1), Users=0. Count includes active and waiting operations; no key/exception state. Gate is never disposed while referenced; removed entries become collectible.

| Exact private signature | Purpose / effects / error/security details |
|---|---|
| `private async Task<ConversationOutcome> ProcessAsync(string owner, Guid id, Func<ConversationSession, CancellationToken, Task<ConversationOutcome>>? update, bool delete, CancellationToken token)` | Validate/lookup/reserve bounded slot under lock; await per-entry gate; membership/expiry check; read/delete or invoke callback with cancellable WaitAsync; successful proposed session validated/copied atomically; finally release gate/decrement/purge. No registry lock over I/O. Cancellation propagates; never commits after observed cancellation/expiry; arbitrary callback is trusted code |
| `private bool IsCurrent(Guid id, Entry entry)` | Under registry lock require same reference/current membership/unexpired UTC; prevents stale entry resurrection |
| `private void PurgeExpired()` | Under registry lock remove expired entries only when Users=0; bounded scan, no timer or active-work eviction |
| `private bool ValidUpdate(ConversationSession old, ConversationSession? updated)` | Same IDs/timestamps, bounded even messages, unique nonempty message UUIDs, alternating roles, nonblank bounded text and UTC creation within session/current time. Boolean only; trusted immutable/callback collection; no I/O |
| `private static bool SafeOwner(string? owner)` | Pure bound/ASCII validation; identity source is still the authenticated server |

Tests: all ConversationTests, especially atomic ordering/queue, absolute expiry with pinned capacity, cancelled waiter cleanup, unchanged history on failure and deletion serialization. Returned arrays are read-only copies for messages; metadata list is a detached snapshot.

## Service — src/Lumos.Brain/ConversationService.cs

`public interface IConversationService` declares Create/List/GetAsync/SendAsync/DeleteAsync below. `public sealed class ConversationService : IConversationService` captures store, optional shared provider manager, immutable options/context and clock; no OS/hub dependency.

`public ConversationService(IConversationStore store, ProviderManager? providers, ConversationOptions options, PromptContextBuilder context, TimeProvider? clock = null)`: null guards/Validate; provider null means unavailable generation only; ArgumentNullException/InvalidOperationException; no I/O/lookup. Trusted store/context must implement contracts.

| Exact implementation signature | Flow / outputs / errors / side effects / cancellation / tests |
|---|---|
| `public ConversationOutcome Create(string ownerId)` | Delegate pure store creation; no model call. LifecycleAndOwnerIsolationAreEnforced |
| `public IReadOnlyList<ConversationSummary> List(string ownerId)` | Delegate bounded metadata list; no model call |
| `public Task<ConversationOutcome> GetAsync(string ownerId, Guid conversationId, CancellationToken cancellationToken)` | BoundedAsync→store.ReadAsync; snapshot/safe error, linked whole-operation deadline |
| `public Task<ConversationOutcome> DeleteAsync(string ownerId, Guid conversationId, CancellationToken cancellationToken)` | BoundedAsync→store.DeleteAsync; synchronized delete/no remote side effects |
| `public Task<ConversationOutcome> SendAsync(string ownerId, Guid conversationId, ConversationMessageRequest request, CancellationToken cancellationToken)` | Reject null/blank/oversized/NUL text or output outside1–1024 before lookup; BoundedAsync→store.UpdateAsync→GenerateTurnAsync. Safe outcome; no partial user turn. MissingCredentialsFailBeforeTransport/InvalidInputDoesNotResolveCredentials/all multi-turn/failure tests |
| `private async Task<ConversationOutcome> GenerateTurnAsync(ConversationSession session, ConversationMessageRequest request, CancellationToken token)` | Null providers unavailable; capture user UTC; context.Build→shared GenerateAsync→token check→blank metadata.Text→failure mapping or visible output bounds→append unique user/assistant pair→trim physical history→proposed outcome. No direct store commit/OS tool; caller owns gate; OversizedAssistantAnswerDoesNotCommit/FailedGenerationLeavesHistoryUnchanged |
| `private async Task<ConversationOutcome> BoundedAsync(Func<CancellationToken, Task<ConversationOutcome>> action, CancellationToken caller)` | Linked deadline; execute callback; caller cancellation→Cancelled, own timer→DeadlineExceeded, unexpected error→ProviderFailed without exception/log content. Remote processing/charges or already completed commits cannot be retracted; CancellationAndDeadlineDoNotCommit/HttpCancellationDoesNotStorePartialTurn |

Examples: owner creates session, SendAsync("owner",id,new ConversationMessageRequest("ආයුබෝවන් hello"),token), then GetAsync. Do not supply client owner IDs directly to the service. Capacity/history/expiry/deadline loss on restart as in CONVERSATION_ENGINE.

## Cloud composition — src/Lumos.Cloud/BrainRuntime.cs

Assembly-internal infrastructure; public Dispose fulfills IDisposable with XML docs. `internal enum BrainConfigurationStatus`: Unconfigured=0,Configured=1,InvalidConfiguration=2 with string JSON converter. Safe startup metadata only.

`internal sealed class BrainRuntime : IDisposable` has internal getters ProviderManager? Providers, BrainConfigurationStatus ConfigurationStatus, IConversationStore Store, IConversationService Conversations; private optional owned transport. No credentials stored here.

- `internal BrainRuntime(ProviderManager? providers = null, ConversationConfiguration? configuration = null, TimeProvider? clock = null, BrainConfigurationStatus status = BrainConfigurationStatus.Unconfigured, IDisposable? ownedTransport = null)`: defaults safe config, construct store/context/service; supplied provider implies Configured. No lookup/generation; trusted config errors propagate to loader/test caller.
- `internal static async Task<BrainRuntime> LoadAsync(string providerPath, string conversationPath, CancellationToken cancellationToken)`: load nonsecret conversation config; missing provider file→unconfigured; otherwise strict provider load→capture lazy Process/Windows User reader→create safe adapter→one manager→runtime owning adapter. Cancellation propagates; other errors→InvalidConfiguration/default bounded service, no raw diagnostics. Partially constructed transport disposed on error. MissingOrInvalidGeminiConfigurationPreservesSignalR. File loading is not a provider probe; tests of this loader deliberately use missing files so no real factory/key is used.
- `public void Dispose()`: Interlocked.Exchange owned transport reference→dispose once; no secret persistence, no ownership of injected test dependencies.

Changed `internal static WebApplication CloudApplication.Build(LocalCredentials credentials, int port = 5140, TimeProvider? clock = null, ILoggerProvider? logProvider = null, BrainRuntime? brain = null)` in CloudApplication.cs: preserve existing optional arguments, code loopback/empty bootstrap/auth/SignalR; default unconfigured BrainRuntime means tests do not consult ambient keys. Register singleton runtime via factory (container owns disposal), IConversationStore/IConversationService and optional ProviderManager; map ConversationEndpoints. Middleware lifts body cap only /api/conversations prefix to65536 bytes before binding; tasks/hub stay8192. All auth/loopback checks remain; internal injection is trusted, never remote configuration. Whole baseline plus real endpoint/local-process tests.

Cloud Program.cs remains async top-level entry, no hand-written public method: reject application args, load existing auth/port, attach Ctrl+C linked cancellation, read only LUMOS_GEMINI_CONFIG/LUMOS_CONVERSATION_CONFIG names, load optional BrainRuntime, Build/RunAsync, dispose/restore handler. Paths default under AppContext.BaseDirectory/config. Startup cancellation normal; auth/bind failures retain fixed error/exit2. Optional Gemini failure is safe degraded state; no key resolution until owner message. Program and container may both Dispose runtime, whose disposal is idempotent.

Cloud csproj adds `..\Lumos.Brain\Lumos.Brain.csproj`; two explicit Content entries link config/gemini.providers.json and config/conversation.json into output/config, CopyToOutputDirectory/CopyToPublishDirectory=PreserveNewest. Only nonsecret files copied; no wildcard secrets. No new package. ProjectStructureTests strict Cloud edge updated to Contracts+Brain; other edges unchanged. SDK10.0.404/C#14/net10.0/nullable/XML unchanged.

## Owner endpoints — src/Lumos.Cloud/ConversationEndpoints.cs

All DTOs below assembly-internal sealed records, immutable data only, no I/O/custom validation at construction. Boundary methods bind/validate and require Owner. Exact declarations:

- `internal sealed record CreateConversationRequest;` — empty strict JSON body, rejects unmapped fields.
- `internal sealed record ConversationListResponse(IReadOnlyList<ConversationSummary> Conversations);`
- `internal sealed record ProviderHealthView(string ProviderId, ProviderHealth Health, CircuitState Circuit, DateTimeOffset? CooldownUntilUtc, int ConsecutiveTransientFailures);`
- `internal sealed record ProviderUsageView(string ProviderId, ProviderUsage Usage);`
- `internal sealed record ProviderHealthResponse(BrainConfigurationStatus ConfigurationStatus, IReadOnlyList<ProviderHealthView> Providers);`
- `internal sealed record ProviderUsageResponse(BrainConfigurationStatus ConfigurationStatus, IReadOnlyList<ProviderUsageView> Providers);`

`internal static class ConversationEndpoints`: dependencies are minimal-API binding, authenticated ClaimsPrincipal, injected IConversationService/BrainRuntime, and request-abort token. Every route/success/error/body field/example is in CONVERSATION_ENGINE/RUNBOOK. No endpoint trusts owner/device IDs in JSON, reveals credentials/raw exceptions or invokes an Agent/tool.

| Exact signature | Endpoint / purpose / flow / effects, error and cancellation contract |
|---|---|
| `internal static void Map(WebApplication app)` | Register /api/conversations group and two /api/providers routes, all RequireAuthorization("Owner"); no listener/I/O yet |
| `private static IResult Create(CreateConversationRequest request, ClaimsPrincipal user, IConversationService service)` | POST /api/conversations; null400, service.Create(Owner)→201+Location/snapshot or safe rejection; no provider call |
| `private static IResult List(ClaimsPrincipal user, IConversationService service)` | GET /api/conversations;200 metadata list, bounded synchronous read |
| `private static async Task<IResult> GetAsync(Guid conversationId, ClaimsPrincipal user, IConversationService service, CancellationToken cancellationToken)` | GET /api/conversations/{conversationId:guid}; authenticated owner→GetAsync→Reply, request abort/deadline honored |
| `private static async Task<IResult> SendAsync(Guid conversationId, ConversationMessageRequest request, ClaimsPrincipal user, IConversationService service, CancellationToken cancellationToken)` | POST .../messages; strict typed JSON→SendAsync→Reply; only explicit authorized generation side effect, bounded/time-limited/cancellable; body64 KiB |
| `private static async Task<IResult> DeleteAsync(Guid conversationId, ClaimsPrincipal user, IConversationService service, CancellationToken cancellationToken)` | DELETE /api/conversations/{conversationId:guid}; owner→DeleteAsync→Reply; only volatile local session removed |
| `private static Task<IResult> HealthAsync(BrainRuntime brain, CancellationToken cancellationToken)` | GET /api/providers/health→MonitorAsync usagefalse; no provider probe |
| `private static Task<IResult> UsageAsync(BrainRuntime brain, CancellationToken cancellationToken)` | GET /api/providers/usage→MonitorAsync usagetrue; no probe/reset |
| `private static async Task<IResult> MonitorAsync(BrainRuntime brain, bool usage, CancellationToken caller)` | Five-second linked snapshot wait; missing manager→empty providers with safe config status; map only safe health/numeric usage; timeout503 Busy, caller abort499. No key/ref/prompt/response/exception data |
| `private static string Owner(ClaimsPrincipal user)` | ClaimTypes.NameIdentifier only; authenticated configured Owner policy/handler guarantees claim; no body fallback |
| `private static IResult Reply(ConversationOutcome outcome)` | Map safe typed status:200 success,400 invalid,404 absent/foreign/expired,429 queue,503 capacity/config/credential/policy/rate/cooldown,499 cancellation,504 deadline, otherwise502; no raw diagnostics |

Framework binding/auth errors may have empty bodies. Missing/invalid auth401 and Device403 verified across every route. Generation metadata contains empty Text; successful history intentionally returns owner-submitted/visible answer data as untrusted text. Never log/dump API payloads containing private conversation data.

## Verification scripts and saved requests

`scripts/Verify-Conversation.ps1` top-level signature `[CmdletBinding()] param([switch] $AllowApiCharges, [string] $BaseUrl = 'http://127.0.0.1:5140')`. Guard before lookup/network. Validate literal loopback HTTP root, no userinfo/query/fragment/custom path; resolve only local owner token Process then Windows User, validate canonical Base64/32 bytes without printing it; disable redirects/cookies; use HttpClient125-second timeout and270-second whole token. Create unique session, submit two fixed harmless128-token turns with failoverfalse, verify code-word correlation and4 visible messages, GET history; print safe GUID/turn/status/time/available usage only, never generated content. Existing configured availability retries bound six possible physical generations. Finally DELETE only its validated temporary UUID with separate5-second token; cleanup failure fixed warning/TTL remains. Dispose client/CTS and release variable references. Raw exceptions replaced with fixed generic message; no environment mutation/credential regeneration. Only owner execution, never CI/normal tests. Parsed successfully, **not executed**; live conversation verification pending.

Named function exact PowerShell parameter signature: `function Invoke-LumosConversationJson { param([string] $Method, [string] $Path, [object] $Payload, [System.Threading.CancellationToken] $CancellationToken) ... }`. Uses script-owned HttpClient; fixed internal methods/paths and validated returned UUID only; optional JSON payload→disposable HttpRequestMessage→SendAsync/read with supplied token→parse successful JSON. Non-success throws fixed guidance, top-level catch suppresses raw diagnostics. Returns parsed local API object for internal checks, not stdout. Request/response disposed in finally; no independent retry/failover. Operator example is RUNBOOK; syntax only verified automatically, actual live behavior unverified.

Seven new files in postman/collections/local-security: create-conversation.request.yaml, list-conversations.request.yaml, get-conversation.request.yaml, send-conversation-message.request.yaml, delete-conversation.request.yaml, provider-health.request.yaml, provider-usage.request.yaml. Fixed noauth methods/URLs match the seven routes; sample UUID is inert; POST create{} and message harmless bounded JSON. No token variables/values. Each afterResponse JavaScript assertion `pm.test(..., () => pm.response.to.have.status(401))` checks authentication before work. Existing metadata/three task requests unchanged. Lint10 files0 errors/warnings; existing Verify-LocalConnectivity.ps1 -RunPostman ran all10 assertions successfully against its own real local Cloud. No Gemini generation; no workspace/login/upload. Supplementary auth checks do not substitute for authorized multi-turn xUnit integration.

## Automated test and helper catalog

Tests have implicit effect-free public parameterless constructors. All public methods below carry XML summaries and return Task except the one stated void method. Parameters are fixed xUnit fixtures, not remote inputs. Failures are xUnit exceptions; all network/deadline waits are bounded, synthetic secrets never become operational credentials. Existing tests remain; architecture Cloud edge deliberately extends to Brain. No new test package.

`tests/Lumos.Tests/ConversationTests.cs`, `public sealed class ConversationTests`:

| Exact public signature | Meaning / related implementation / expected output |
|---|---|
| `public async Task LifecycleAndOwnerIsolationAreEnforced()` | UUID create/read/list/delete, cross-owner read/send/delete404, no key/provider call |
| `public async Task MultiTurnContextAndPersonalityAreStructuredAndIsolated()` | Configured identity/Sinhala-English/roles/prior visible answer, other-session isolation, immutable snapshots/unique UTC message IDs |
| `public async Task HistoryContextAndCapacityAreBounded()` | Physical complete-pair trim, capacity reject/delete reclaim, context cap |
| `public async Task SmallHistoryStillProvidesPreviousTurn()` | Retained one-pair history is supplied as two prior roles before pending user |
| `public async Task ConcurrentTurnsAreOrderedAndQueueIsBounded()` | TCS controlled provider; second accepted turn sees first commit; extra queue429/Busy; no guessed sleeps |
| `public async Task AbsoluteExpirationPreventsLateCommitAndReclaimsCapacity()` | ManualClock TTL while active pins capacity; no late commit; purge permits new session |
| `public async Task FailedGenerationLeavesHistoryUnchanged(GenerationStatus status)` | Five auth/restriction/content/transport/output fixtures; no partial user or raw error text |
| `public async Task MissingCredentialsFailBeforeTransport()` | Synthetic missing store, zero provider attempts/unchanged history |
| `public async Task CancellationAndDeadlineDoNotCommit(bool callerCancels)` | Two TCS+cooperative infinite fake waits; caller/deadline safe status/gate release |
| `public async Task InvalidInputDoesNotResolveCredentials(string text, int tokens)` | Five blank/NUL/output fixtures, empty UUID and unsafe owner, no lookup |
| `public void ConfigurationBoundsAreEnforced(string kind)` | Seven capacity/history/context/lifetime/queue/deadline/label configurations rejected |
| `public async Task ContextCharacterBudgetTrimsCompletePairs()` | Force char-based context trim independently from physical10-message history |
| `public async Task QueuedCancellationReleasesCapacityAndDeleteSerializes()` | Cancel queued request, reuse slot for deletion, wait active commit, then no history/session |
| `public async Task OversizedAssistantAnswerDoesNotCommit()` | Reject visible output beyond configured length without silent truncation |
| `public async Task NonsecretConversationConfigurationLoads()` | Checked-in personality/policies only, no keys |

Same file internal helpers:
- `internal sealed class ConversationRig`: Transport (synthetic ConversationTransport), Secrets (SyntheticSecretStore), Service and Providers getters. `internal ConversationRig(ConversationOptions? options = null, LumosPersonalityOptions? personality = null, TimeProvider? clock = null, SyntheticSecretStore? secrets = null)`: compose only fake transport/store with one synthetic provider/5-second provider budget, optional fake UTC, no real environment/network factory.
- `internal sealed class ConversationTransport : IProviderTransport`: Requests (synthetic GenerationRequest trace), mutable Reply default visible answer/known6+2=8 usage, optional cancellable Behavior. `public Task<ProviderReply> GenerateAsync(ProviderSettings provider, SecretValue secret, GenerationRequest request, CancellationToken cancellationToken)`: record fixture request and invoke fake behavior/return canned reply. Provider manager serializes calls; tests synchronize trace inspection with TCS/await; no actual network/key read. Inherited XML contract; no production use.

`tests/Lumos.Tests/ConversationApiTests.cs`, `public sealed class ConversationApiTests`:

| Exact public signature | Meaning / actual boundary and assertions |
|---|---|
| `public async Task EveryConversationAndMonitoringRouteRequiresOwner(string kind, int expected)` | Missing/invalid/device fixtures; seven real Kestrel HTTP routes each401/401/403 |
| `public async Task MultiTurnCloudUsesStructuredHttpAndExcludesThoughtText()` | Real Cloud + fake Gemini HTTP: systemInstruction/user-model-user, visible-only history/no private thought/signature/log secret, DI same singleton, usage/health persisted, delete |
| `public async Task ProviderStatePersistsAcrossRequests(int status, GenerationStatus subsequent)` | HTTP429→PolicyHold and503→open/cooldown; second conversation no additional provider call, usage remains1 |
| `public async Task MissingOrInvalidGeminiConfigurationPreservesSignalR(bool invalidConversationConfig)` | Optional loader failure, real AgentRuntime ping, safe config status and unavailable conversation503 |
| `public async Task MissingCredentialsReturnSafe503WithoutNetwork()` | Missing synthetic reference→safe metadata/no HTTP attempt |
| `public async Task InvalidMessageJsonIsRejected(string json)` | Eight malformed/null/forged-owner-role-system-tool/blank/output fixtures400, no input echo |
| `public async Task SessionIdsCreationCapacityAndBodyLimitsAreValidated()` | Strict create owner rejection, capacity503, malformed/unknown404, empty UUID400, character400/body413 limits |
| `public async Task HttpCancellationDoesNotStorePartialTurn()` | Real client abort→synthetic provider token cancellation, empty stored history |

Private helpers in ConversationApiTests:
- `private static BrainRuntime Runtime(GeminiHttpStub handler, ProviderConfiguration? configuration = null, SyntheticSecretStore? secrets = null)`: owned adapter with no-network handler + synthetic resolver/shared manager; no production factories.
- `private static async Task<Guid> CreateAsync(LocalTestHost host)`: authenticated fixed create request with fixture token; assert201/Location/status, return validated ID.
- `private static async Task<ConversationOutcome> SendAsync(LocalTestHost host, Guid id, string text)`: fixture owner message POST under30-second deadline, assert200, deserialize typed result; only synthetic text.

Changed `tests/Lumos.Tests/GeminiTransportTests.cs` adds:
- `public async Task InvalidApiKeyReasonIsClassifiedSafely(string body, int httpStatus, GenerationStatus expected)`: seven typed/malformed/unrelated/restriction fixtures; empty error text and one attempt.
- `public async Task ThoughtPartsNeverBecomeVisibleText(string parts, GenerationStatus status, string visible)`: three thought/malformed/visible fixtures, private markers excluded.
- `public async Task InvalidStructuredContextFailsBeforeSecrets(string kind)`: four wrong-role/even/shadow-prompt/empty-system contexts; no lookup/network.
All original test methods unchanged.

Changed `internal static async Task<LocalTestHost> StartAsync(int port = 0, TimeProvider? clock = null, BrainRuntime? brain = null)` in LocalTestHost.cs passes optional trusted fake runtime to Cloud Build. Default remains unconfigured/no Gemini factory. Real host/disposal/deadlines/synthetic owner/device tokens unchanged. Existing ConnectivityTests.AgentReconnectsAfterCloudRestartWithoutReexecution retains all assertions; adds new-server registry barrier and failure output of parsed safe ProtocolError.Code only. First full-run503 cause is not claimed proven; stronger deterministic synchronization verified by later full runs. See DEV_LOG.

## Dependencies and current acceptance

Cloud→Contracts+Brain; Agent→Contracts; Brain/Contracts→none; GeminiVerify→Brain; Tests→Cloud/Agent/Contracts/Brain. Six strict architecture cases pass. No new packages/compiler pin changes. All public source XML generation is retained. Final184 tests passed/build0 warnings/errors, local process pong and10 Postman auth assertions passed. Owner live provider evidence is recorded, but **live conversation verification and final owner review remain pending**. Sessions/accounting/state are volatile; no hard spend cap, message idempotency, production secret vault/identity/TLS or Task02.03.
