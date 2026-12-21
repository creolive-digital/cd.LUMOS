# Task 02.03 — exact code and API reference

This catalog supersedes Task02.02's text-only boundary. Existing catalogs remain historical. Signatures below omit access modifiers only where a row explicitly identifies internal/private scope; generic/nullability/parameter/default types match source. Compiler-generated record equality/deconstruction/init accessors are standard C# record behavior, not separately authored functions. All new public APIs also emit XML docs.

## Shared behavior profiles

Each row uses a profile plus its specific inputs/results/dependencies/tests. These profiles specify error/security/cancellation behavior for every referenced method.

- **D — immutable data contract:** synchronous constructor/property access only, no I/O or credentials, no timeout/cancellation. Records do not themselves authorize or execute; validators at the next boundary reject invalid external values. Inputs become typed output properties; no deliberate exceptions beyond normal allocation/type failures. Example JSON and field roles are in AI_TOOL_REGISTRY and FUNCTION_CALLING. Never accept server context/evidence from client JSON.
- **R — registration/binding:** synchronous pure work over reviewed definitions or untrusted bounded JSON. No provider/Agent I/O or cancellation. Invalid construction/configuration throws fixed InvalidOperationException, null required constructor dependencies ArgumentNullException; binding/lookups return false/null without echoing input. Authorization is separate. ToolRegistryTests covers each.
- **P — policy:** synchronous boolean over trusted context/definition and UTC clock; no side effects/credentials/I/O/timeout. Invalid caller/role/expiry/allowlist fails false. Example: policy.IsAuthorized(serverContext, registry.Find(ToolNames.SystemPing)!). Policy tests cover expired/forged owner.
- **E — bounded tool execution:** request-local gate/cache, independent policy/schema checks, audit before I/O, linked caller/tool/operation deadlines, typed result validation. No arbitrary executable input. Returns safe result/evidence, catches executor errors, never retries an executed/ambiguous tool. Cancellation before entry is definite Cancelled; after possible dispatch conservative Uncertain. Audit failures block dispatch or degrade evidence. Tests: ToolRegistryTests and AIToolIntegrationTests.
- **A — audit:** synchronous bounded lock/copy only, no logging/raw payload/I/O/cancellation. Invalid metadata throws fixed InvalidOperationException; invalid capacity ArgumentOutOfRangeException. Reads owner+operation isolated. Default4096 record eviction, restart loses history. Read is not authorization for new execution.
- **F — function orchestration/protocol:** bounded model rounds and private ephemeral parts; independent E/P rules; caller/whole/provider deadlines; only fixed safe failures escape as typed results. Never exposes thoughts/signatures or replays tools. Only trusted GenerateContent adapter gets opaque parts. Tests: FunctionProtocolTests/AIToolIntegrationTests.
- **C — conversation/HTTP composition:** existing session ownership/capacity/gate/history/deadline checks remain. Complete visible pair commits only on success with no late cancellation. Provider/model errors sanitized. Owner claims authorize tool opt-in; Device403, missing/invalid401. No credentials are logged or resolved by discovery/composition. Tests: existing ConversationTests/ConversationApiTests plus AIToolIntegrationTests.

## Contracts — src/Lumos.Contracts/ToolContracts.cs

All types in this section are public. Every positional parameter is an init-only property of the same name/type. Profile D applies throughout; they depend only on BCL collections/time/Guid and local enums. They introduce no package.

| Exact declaration/member | Purpose, inputs and output contract |
|---|---|
| `static class ToolNames; const string ListConnectedDevices = "list_connected_devices"; const string SystemPing = "system_ping"` | Compile-time reviewed Gemini names; SystemPing maps explicitly to existing Protocol.Ping, never by arbitrary translation |
| `enum ToolRisk { ReadOnly }` | Declared risk; no high-risk tools registered |
| `enum ToolExecutionLocation { Cloud, Agent }` | Describes actual bridge location |
| `enum ToolOutputContract { ConnectedDevices, PingReceipt }` | Selects closed output validation |
| `enum ToolExecutionStatus { Executing, Completed, Failed, Rejected, Offline, Cancelled, TimedOut, Uncertain }` | Application-owned state, not model assertion; Executing audit-only, see TOOL_SECURITY state diagram |
| `enum ToolResultCode { None, DevicesListed, PongVerified, UnknownTool, InvalidArguments, Unauthorized, UnsupportedDevice, AgentOffline, TaskFailed, TaskExpired, CancelledBeforeDispatch, CancelledAfterDispatch, TimedOutBeforeDispatch, TimedOutAfterDispatch, DeliveryUncertain, InvalidToolResult, TooManyCalls, ModelRoundLimit, ParallelCallsUnsupported, DuplicateConflict, AuditUnavailable }` | Allowlisted safe outcomes; no free-form exception field. Restriction/provider errors remain GenerationStatus |
| `record ToolArgumentSchema(int MinLength, int MaxLength, string Pattern); string Type => "string"` | Device string length/pattern JSON Schema; defaults1/64/ASCII safe identity pattern from registry |
| `record ToolInputSchema(IReadOnlyDictionary<string, ToolArgumentSchema> Properties, IReadOnlyList<string> Required); string Type => "object"; bool AdditionalProperties => false` | Closed JSON object schema; no model-provided schema accepted |
| `record ToolDefinition(string Name, string Description, ToolInputSchema InputSchema, ToolOutputContract OutputContract, string RequiredRole, ToolRisk Risk, int TimeoutMilliseconds, ToolExecutionLocation Location, bool Allowlisted)` | Full reviewed registration/discovery response; Name unique, Description human-readable, schema/input and output typed, explicit Owner/ReadOnly/location/time/allowlist |
| `record ConversationCaller(string OwnerId, bool IsAuthenticatedOwner)` | Server claims adapter; OwnerId store key, flag verified role. Never HTTP/model-deserialized privilege |
| `record ToolExecutionContext(string OwnerId, bool IsAuthenticatedOwner, Guid ConversationId, Guid OperationId, DateTimeOffset ExpiresAtUtc)` | Trusted identity/session/unique logical operation/UTC deadline; not an HTTP request DTO |
| `record ToolArguments(string? TargetDeviceId = null)` | Only validated device identity; null only for discovery; no free-form code or argument dictionary |
| `record ToolInvocation(Guid InvocationId, string Name, ToolArguments Arguments)` | Server unique invocation plus reviewed name/typed bound args |
| `record ConnectedDevice(string DeviceId, bool Connected)` | Sanitized registry ID/state snapshot; current implementation returns only connected=true entries |
| `record PingReceipt(Guid TaskId, string TargetDeviceId, string Output)` | Correlated verified receipt; Output must equal pong |
| `record ToolExecutionMetadata(Guid OperationId, Guid InvocationId, string? ToolName, string? TargetDeviceId, Guid? TaskId, ToolExecutionStatus Status, ToolResultCode Code, long ElapsedMilliseconds)` | Safe authoritative evidence: server IDs, known/null name, valid/null target, reserved/null task, enum state/code, nonnegative elapsed (may be0 before final timing is available) |
| `record ToolExecutionResult(ToolExecutionMetadata Metadata, IReadOnlyList<ConnectedDevice>? Devices = null, PingReceipt? Ping = null)` | Exactly appropriate successful typed output or no payload on non-success; coordinator validates before Gemini |

Related tests: RegistrationsAreClosedAndCannotBeExpandedByConfiguration, InvalidArgumentsNeverBind, CountLimitsAndMalformedExecutorOutputsFailSafely, DiscoveryAndPingUseRealSignalRAndNeverExposePrivateProtocol. Example: ToolRegistry.CreateDefault().Definitions returns two definitions; use returned metadata, not model text, to render execution success.

## Registry, policies and audit — src/Lumos.Brain/ToolRegistry.cs

| Exact type/member signature | Profile / purpose / inputs→outputs, dependencies and example/test |
|---|---|
| `sealed record ToolOptions` | R; immutable nonsecret settings below; validated at load/composition |
| `int MaxExecutions { get; init; } = 3` | 1–3 distinct executions; UnsafeBudgetsCannotStart |
| `int MaxModelRounds { get; init; } = 4` | 1–4 model rounds; last cannot dispatch; LimitsPreventFurtherExecution |
| `int OperationTimeoutMilliseconds { get; init; } = 20000` | 100–120000 whole budget including session waiting/model/tool work |
| `int ToolTimeoutMilliseconds { get; init; } = 5000` | 100–10000 per-tool budget |
| `void ToolOptions.Validate()` | R; no input, void or fixed configuration error; no side effects |
| `interface IToolRegistry; IReadOnlyList<ToolDefinition> Definitions { get; }` | R; immutable reviewed registrations, no keys |
| `ToolDefinition? IToolRegistry.Find(string? name)` | R; exact name→definition/null |
| `bool IToolRegistry.TryBind(string name, JsonElement arguments, out ToolArguments bound)` | R; untrusted object→typed args only on true; no execution |
| `sealed class ToolRegistry; ToolRegistry(IEnumerable<ToolDefinition> definitions)` | R; copy at most2 unique reviewed definitions, defensive read-only schema snapshots; reject unsafe schema/role/risk/location/contracts |
| `static ToolRegistry CreateDefault(int timeoutMilliseconds = 5000)` | R; trusted bounded timeout→the two definitions, no I/O |
| `ToolDefinition? ToolRegistry.Find(string? name)` | Implements lookup contract above |
| `bool ToolRegistry.TryBind(string name, JsonElement arguments, out ToolArguments bound)` | Implements closed binding above; duplicate/additional fields and nonstring identity rejected |
| `internal static bool KnownName(string? name)` | R; exact constants only; safe reflection-name filtering |
| `private static bool ValidDefinition(ToolDefinition? definition)` | R; validates immutable reviewed registration shape, returns false |
| `interface IToolAuthorizationPolicy; bool IsAuthorized(ToolExecutionContext context, ToolDefinition definition)` | P; independent privilege gate |
| `sealed class OwnerToolAuthorizationPolicy; OwnerToolAuthorizationPolicy(TimeProvider? clock = null)` | P; capture UTC clock; no credential lookup |
| `bool OwnerToolAuthorizationPolicy.IsAuthorized(ToolExecutionContext context, ToolDefinition definition)` | P; context/registration→Owner/allowlist/expiry boolean; PolicyRejectsUnauthenticatedExpiredOrForgedContexts |
| `interface IToolExecutor; Task<ToolExecutionResult> ExecuteAsync(ToolDefinition definition, ToolInvocation invocation, ToolExecutionContext context, CancellationToken cancellationToken)` | E; trusted typed bridge contract, no hidden tool retry; caller must honor token; coordinator additionally bounds waiting |
| `interface IToolAuditSink; void Record(ToolExecutionContext context, ToolExecutionMetadata metadata)` | A; safe server-owned metadata only; must accept initial record before I/O |
| `IReadOnlyList<ToolExecutionMetadata> IToolAuditSink.Read(string ownerId, Guid operationId)` | A; latest raw state entries for caller/operation, no model metadata |
| `sealed class InMemoryToolAuditSink; InMemoryToolAuditSink(int capacity = 4096)` | A; capacity1–4096; queue/lock only |
| `void InMemoryToolAuditSink.Record(ToolExecutionContext context, ToolExecutionMetadata metadata)` | A; validates safe fields/enums/op correlation, evicts oldest and enqueues; AuditDoesNotExposeOtherOwnersAndEvictsOldEntries |
| `IReadOnlyList<ToolExecutionMetadata> InMemoryToolAuditSink.Read(string ownerId, Guid operationId)` | A; copies only matching entries; no external I/O |

## Execution — src/Lumos.Brain/ToolExecutionCoordinator.cs

| Exact type/member signature | Profile / behavior and tests |
|---|---|
| `sealed class ToolExecutionCoordinator; ToolExecutionCoordinator(IToolRegistry registry, IToolAuthorizationPolicy policy, IToolExecutor executor, IToolAuditSink audit, ToolOptions options, TimeProvider? clock = null)` | E; validates options/dependencies, captures singleton services without I/O |
| ToolOperation BeginOperation(ToolExecutionContext context) | E; trusted context→new per-message cache/gate, no dispatch yet |
| IReadOnlyList<ToolExecutionMetadata> ReadEvidence(ToolExecutionContext context) | A/E; read owner+operation, group last invocation state, at most4 entries including rejections, map Executing→Uncertain; no retry. RejectionsCannotHideLaterCompletedExecution guards reduced execution budgets |
| `internal bool TryAudit(ToolExecutionContext context, ToolExecutionMetadata metadata)` | A/E; catches audit exceptions, returns false; never raw diagnostics |
| `internal static bool ValidResult(ToolDefinition definition, ToolInvocation invocation, ToolExecutionContext context, ToolExecutionResult? result)` | E; pure output/identity/task/enum/payload validation→bool; invalid output cannot become proof |
| `sealed class ToolOperation; internal ToolOperation(ToolExecutionCoordinator owner, ToolExecutionContext context)` | E; fresh bounded request state, no network |
| `Task<ToolExecutionResult> InvokeAsync(string name, JsonElement arguments, string? providerCallId, CancellationToken cancellationToken)` | E; validate/count/auth/bind→dedup/reserve/audit→typed executor with linked timeout→validated cached result. Example operation.InvokeAsync(ToolNames.SystemPing, validatedJson, "opaque-id", token). OperationDeduplicatesAndRejectsConflictingIds, RejectedOperationsDoNotExecute, CountLimitsAndMalformedExecutorOutputsFailSafely, CancellationAndTimeoutNeverReplayAnAmbiguousExecution |
| `private ToolExecutionResult Reject(string? name, string? target, ToolExecutionStatus status, ToolResultCode code)` | E/A; new rejection GUID/safe name/target/audit, no external I/O or raw unknown name reflection |

## Provider protocol — src/Lumos.Brain/FunctionProtocol.cs

All types/properties here are internal except the required public override ToString methods on internal types; none is HTTP input/output.

| Exact signature | Profile / purpose, input→output and dependencies |
|---|---|
| `sealed class ProviderFunctionTurn` | F; private cloned JSON parts plus internal string Name, string? CallId, JsonElement Arguments, int ByteCount; not a visible message |
| `private ProviderFunctionTurn(JsonElement parts, string name, string? id, JsonElement arguments, int bytes)` | F; defensive clone only, no I/O/cancellation |
| `static (GenerationStatus Status, ProviderFunctionTurn? Turn) Parse(JsonElement content)` | F; bounded untrusted GenerateContent content→one typed call or safe InvalidFunctionCall/ParallelFunctionCalls; no operation executed |
| object ModelContent() | F; provider-only role=model and original private parts, preserving opaque signatures/part order |
| object FunctionContent(ToolExecutionResult result) | F; validated typed output→user-role functionResponse with optional matching provider ID; no free-form output |
| `override string ToString()` | F; fixed [INTERNAL PROVIDER TURN], no raw values |
| `sealed record FunctionRequestContext(IReadOnlyList<ToolDefinition> Declarations, IReadOnlyList<(ProviderFunctionTurn Turn, ToolExecutionResult Result)> Exchanges, string? PinnedProviderId = null)` | F; immutable snapshot of authorized definitions and at most3 ephemeral exchanges |
| `bool IsValid { get; }` | F; definition/exchange/byte bounds→bool, synchronous no credential access |
| `void Apply(Dictionary<string, object> payload, IEnumerable<object> initial)` | F; mutates private provider payload with contents/declarations/AUTO config; no I/O itself; only adapter calls it |
| `override string ToString()` | F; fixed [INTERNAL FUNCTION CONTEXT] |

MalformedCallsFailClosed, OpaqueContinuationIsInternalAndHasNoSerializationSurface and TransportRejectsUnsafeResponseShapes cover malformed/duplicate/parallel/partial/injected parts. DiscoveryAndPingUseRealSignalRAndNeverExposePrivateProtocol checks actual serialized schema/roles/id/signatures/visible exclusion.

## Function orchestration — src/Lumos.Brain/FunctionCallOrchestrator.cs

| Exact signature | Profile / behavior |
|---|---|
| `record ToolOrchestrationResult(GenerationResult Generation, IReadOnlyList<ToolExecutionMetadata> Executions, int ModelRounds)` | D/F; safe final model status, actual evidence and logical count; generation.usage final-round only |
| `sealed class FunctionCallOrchestrator; FunctionCallOrchestrator(ProviderManager? providers, IToolRegistry registry, IToolAuthorizationPolicy policy, ToolExecutionCoordinator tools, ToolOptions options, TimeProvider? clock = null)` | F; captures singleton manager/registry/policy/coordinator/config/UTC; null providers disables generation, null required dependencies rejected |
| ToolExecutionContext CreateContext(ConversationCaller caller, Guid conversationId) | F; server caller/session→new operation GUID and bounded UTC deadline; no I/O |
| IReadOnlyList<ToolExecutionMetadata> ReadEvidence(ToolExecutionContext context) | F/A; coordinator safe latest evidence |
| `Task<ToolOrchestrationResult> RunAsync(GenerationRequest request, ToolExecutionContext context, CancellationToken cancellationToken)` | F; filter authorized declarations, bounded model→tool→model, pin selected provider, reject parallel/last-round execution, no replay; linked whole cancellation, typed missing/invalid/deadline/transport outcomes |
| `private ToolOrchestrationResult Outcome(GenerationStatus status, string? provider, int attempts, int rounds, ToolExecutionContext context)` | F; empty visible text plus safe status/accounting/evidence; no I/O except local audit read |
| `private void RecordRejected(ToolExecutionContext context, string? name, ToolResultCode code)` | F/A; bounded server GUID and safe known/null name; no model data reflected |

Example: Cloud's ConversationService invokes RunAsync only after session ownership and explicit opt-in. WholeOperationCancellationInterruptsModelAndDoesNotExecute, LimitsPreventFurtherExecution, ParallelCallsNeverPartiallyExecute, RepeatedPingReusesActualTask and ProviderFailureAfterPingRetainsEvidenceAndDoesNotReplay cover flow/limits/failures.

## Changed conversation/provider APIs

| Source / exact new or changed member | Profile / change, validation, dependencies and tests |
|---|---|
| `ConversationModels.cs: enum ConversationStatus gains Forbidden` | C; role refusal→HTTP403 |
| ConversationMessage: IReadOnlyList<ToolExecutionMetadata> Executions { get; init; } = [] | D/C; assistant-only bounded safe evidence, never provider opaque parts |
| `ConversationMessageRequest: bool EnableTools { get; init; }` | C; optionalfalse, existing three-parameter constructor unchanged; no declarations iffalse |
| `ConversationOutcome: IReadOnlyList<ToolExecutionMetadata> Executions { get; init; } = []; int ModelRounds { get; init; }` | D/C; evidence even failed turn; visible commits still paired; counts logical model requests when orchestration returns; outer cancellation may leave0/unknown; provider usage remains authoritative |
| ConversationConfiguration.cs: ToolOptions Tools { get; init; } = new() | R/C; nonsecret tools config, validated by existing Task<ConversationConfiguration> LoadAsync(string path, CancellationToken cancellationToken); unknown/null/unsafe fields rejected; setup failure disables optional Brain only |
| LumosPersonalityOptions.SystemInstructions | C; conditional authorized read-only functions replace obsolete blanket no-PC-tools wording; identity/language remain configurable |
| `ConversationService.cs: IConversationService.SendAuthorizedAsync(ConversationCaller caller, Guid conversationId, ConversationMessageRequest request, CancellationToken cancellationToken) returns Task<ConversationOutcome>` | C/E; trusted caller role plus session ownership; request shape, text/output bounds; no raw provider exception |
| `public Task<ConversationOutcome> ConversationService.SendAuthorizedAsync(ConversationCaller caller, Guid conversationId, ConversationMessageRequest request, CancellationToken cancellationToken)` | C; implementation delegates common bounded core |
| `public void ConversationService.ConfigureTools(FunctionCallOrchestrator orchestrator)` | C; composition-root one-time Interlocked wiring before listening, null throws ArgumentNullException; repeat throws fixed InvalidOperationException; no I/O |
| `public Task<ConversationOutcome> ConversationService.SendAsync(string ownerId, Guid conversationId, ConversationMessageRequest request, CancellationToken cancellationToken)` | C; existing signature preserved, owner string cannot assert tool privilege; PlainOwnerStringDoesNotGrantToolPermission |
| `private Task<ConversationOutcome> SendCoreAsync(ConversationCaller caller, Guid conversationId, ConversationMessageRequest request, CancellationToken cancellationToken)` | C; validate/derive context before store gate, run bounded update, reconcile audit even if cancelled |
| `private Task<ConversationOutcome> GenerateTurnAsync(ConversationSession session, ConversationMessageRequest request, ToolExecutionContext? toolContext, CancellationToken token)` | C/F; structured opt-in context, invoke orchestrator or old path; sanitize generation, commit only final complete pair; preserve metadata on model failure/output rejection |
| `PromptContextBuilder.cs: public GenerationContext BuildWithTools(IReadOnlyList<ConversationMessage> history, string text)` | C; trusted bounded tool/evidence instructions and existing visible complete-pair trimming; invalid context throws fixed argument/config error, service sanitizes |
| `private GenerationContext BuildCore(IReadOnlyList<ConversationMessage> history, string text, bool tools)` | C; common context, appended instructions count against character budget; public Build(history,text) retains false path |
| `InMemoryConversationStore.cs: private bool ValidUpdate(ConversationSession old, ConversationSession? updated)` | C; extends existing checks to assistant-only≤4 safe evidence entries, valid IDs/enums/target/time; no opaque/model metadata |
| `private Task<ConversationOutcome> ProcessAsync(string owner, Guid id, Func<ConversationSession, CancellationToken, Task<ConversationOutcome>>? update, bool delete, CancellationToken token)` | C; existing signature, defensively copies nested execution arrays on commit; cancellation/membership rechecks unchanged |
| GenerationModels.cs: GenerationStatus gains FunctionCallRequested, InvalidFunctionCall, ParallelFunctionCalls, ToolLimitExceeded | F; safe typed model/protocol failures; FunctionCallRequested is internal transport-stage success, never visible final conversation text |
| `GenerationRequest: internal FunctionRequestContext? Functions { get; init; } [JsonIgnore]` | F; no public/body setter; request text constructor/context remains compatible |
| `ProviderReply and GenerationResult: internal ProviderFunctionTurn? FunctionTurn { get; init; } [JsonIgnore]` | F; ephemeral provider-only parsed call; public constructors unchanged |
| `StructuredGeneration.cs: internal static bool GenerationRequestRules.TrySnapshot(GenerationRequest? request, out GenerationRequest snapshot)` | F/C; existing bounds plus valid function context requiring structured messages |
| `GeminiTransport.cs: public Task<ProviderReply> GenerateAsync(ProviderSettings provider, SecretValue secret, GenerationRequest request, CancellationToken cancellationToken)` | F; existing header-only fixed-HTTPS single-attempt adapter now applies declarations, parses complete calls, refuses forged results/code; input/call parsing bounds, body1MiB, no raw diagnostics; cancellation propagated |
| `ProviderManager.cs: public Task<GenerationResult> GenerateAsync(GenerationRequest request, CancellationToken cancellationToken)` | F; valid function round healthy/success; preserve private turn internally; pinned continuation skips other providers; singleton gates/retry/quota policy unchanged |
| `UsageTracker.cs: internal void Record(ProviderSettings provider, ProviderReply reply)` | F; existing signature; FunctionCallRequested is successful provider round for accounting, not successful tool |

Paths in the last table are under src/Lumos.Brain/. Existing unchanged members remain documented in CODE_REFERENCE_TASK_0202 and CODE_REFERENCE_PHASE_02. Tests: all184 pre-existing cases preserved; new58 initially, final61 additional cases after cancellation/one-of/evidence-retention checks,245 total passing.

## Cloud bridge and API

| Source / exact signature | Profile / purpose, side effects, errors, cancellation, tests |
|---|---|
| `src/Lumos.Cloud/CloudToolExecutor.cs: internal sealed class CloudToolExecutor(TaskCoordinator tasks, LocalCredentials credentials, IToolAuthorizationPolicy policy, TimeProvider clock, IToolAuditSink audit) : IToolExecutor` | E; captures singleton trusted registry/credentials/policy/clock/audit; reads only credential-map membership, never values |
| `public Task<ToolExecutionResult> ExecuteAsync(ToolDefinition definition, ToolInvocation invocation, ToolExecutionContext context, CancellationToken cancellationToken)` | E; discovery minimal IDs; ping registered identity→new TaskRequest→existing SubmitAsync exactlyonce→poll20ms with token. Records reserved correlation before awaiting dispatch. Offline/unsupported/definite refusal/error/expiry/cancel/uncertain typed; never infer success |
| `private ToolExecutionResult? VerifiedTerminal(ToolInvocation invocation, ToolExecutionContext context, TaskRequest request)` | E; local task lookup, compare request/task/protocol/status/pong; return typed terminal ornull. No new dispatch |
| `private static bool KnownName(string? name)` | R; exact two constants only |
| `private static ToolExecutionResult Result(ToolInvocation invocation, ToolExecutionContext context, ToolExecutionStatus status, ToolResultCode code, Guid? taskId = null, IReadOnlyList<ConnectedDevice>? devices = null, PingReceipt? ping = null)` | D/E; safe metadata factory, filters name/target; coordinator measures elapsed |
| `LocalAuthentication.cs: internal bool LocalCredentials.IsKnownDevice(string deviceId)` | P; map membership boolean only, no credential exposure/I/O |
| `BrainRuntime.cs: internal ConversationConfiguration Configuration { get; }` | C; retained nonsecret validated options for DI; existing constructor/loader signatures unchanged |
| `CloudApplication.cs: internal static WebApplication Build(LocalCredentials credentials, int port = 5140, TimeProvider? clock = null, ILoggerProvider? logProvider = null, BrainRuntime? brain = null)` | C; unchanged signature, singleton registry/policy/audit/executor/coordinator/orchestrator wiring and one-time ConfigureTools; explicit IPv4 loopback/listener/auth unchanged; invalid settings fail before listening |
| `ConversationEndpoints.cs: private static IResult Tools(ClaimsPrincipal user, IToolRegistry registry, IToolAuthorizationPolicy policy, TimeProvider clock)` | C/P; GET /api/tools, Owner only, policy-filtered ToolDefinition[], no provider/device I/O; no raw exception data or credentials; DiscoveryRequiresOwner |
| `private static Task<IResult> SendAsync(Guid conversationId, ConversationMessageRequest request, ClaimsPrincipal user, IConversationService service, CancellationToken cancellationToken)` | C; existing endpoint now creates server ConversationCaller and invokes SendAuthorizedAsync; request abort propagated |
| `private static IResult Reply(ConversationOutcome outcome)` | C; existing mapping adds Forbidden→403; successful visible turn200, failed function orchestration502, provider unavailable/hold503, deadline504, cancellation499; no partial session on failure |

Endpoint additions are backward-compatible: optional enableTools:false; output executions[] and modelRounds. Tool failures may coexist with a successful visible explanation200; inspect metadata. GET /api/tools returns readonly definitions even when Gemini is unavailable, and never resolves credentials. Existing owner/device HTTP/SignalR contracts and Agent source remain unchanged.

## Dependencies, project references and test access

Brain adds only ProjectReference ../Lumos.Contracts/Lumos.Contracts.csproj. New src/Lumos.Brain/AssemblyInfo.cs grants InternalsVisibleTo("Lumos.Tests") solely for internal wire/security regression fixtures, matching existing project test-access practice. Cloud→Brain/Contracts, Agent→Contracts, GeminiVerify→Brain; tests→allfour production layers. No new package/version. Existing SignalR.Client/Logging.Console10.0.15, Microsoft.NET.Test.Sdk17.14.1, xunit2.9.3 and runner.visualstudio3.1.4 remain; ASP.NET Core/SignalR server come from shared framework. ProjectStructureTests expected Brain edge updated; original cases preserved.

## Scripts and saved HTTP test

| Signature/path | Inputs/outputs/effects/errors/security/cancellation/example/tests |
|---|---|
| `scripts/Verify-AITools.ps1 [-AllowApiCharges] [-BaseUrl <string>] [-TargetDeviceId <string>]` | Owner-only opt-in, defaults IPv4 loopback5140/pc-one; charge guard before token lookup; resolves existing owner Process→User privately; running Cloud/Agent required;2 message POSTs128 output tokens/round, no failover,≤4 rounds and≤3 executions/message. With maximum3 model attempts this is≤24 generation attempts overall. Whole270s/HTTP125s/cleanup5s. Checks authoritative discovery and task snapshot/result exactpong correlation; prints only safe identifiers/status/time/final-round usage. No model text/raw errors. Deletes only its own UUID, otherwise TTL warning; no credential regeneration. Example in RUNBOOK. AST and no-charge guard verified; live execution pending |
| `Invoke-LumosToolJson([string] $Method, [string] $Path, [object] $Payload, [System.Threading.CancellationToken] $CancellationToken)` | Script-private helper using scoped $toolHttp; bounded local JSON HTTP with optional body, no redirect/cookies, disposes request/response; parsed JSON output. Failure fixed outer sanitized message; never prints headers/body; script budgets/token |
| `scripts/Verify-LocalConnectivity.ps1 [-RunPostman] [-ArtifactsPath <string>]` | Existing no-AI synthetic separate-process verifier; optional path resolved strictly inside repository, bin/{project}/debug fresh artifacts. Default Debug unchanged. No persistent credential provisioning. Starts/stops only owned child processes and optional noauth Postman; existing60s deadline. Real correlated ping/listener verified |
| postman/collections/local-security/tool-discovery.request.yaml | New11th saved noauth GET /api/tools assertion401; no credential, Gemini generation or shared workspace publication. Local collection lint11/0/0; actual11 requests/assertions pass |

## Automated test catalog

All new test methods are public Task async or void synchronous with no external credentials/live network dependency beyond loopback fixtures. Theory inputs are fixed synthetic data. Each fixture has a30-second bound; explicit waits2/5/10 seconds, tool-timeout tests100/150ms with cancellation, synchronization via TaskCompletionSource/registration events. Assertions throw xUnit exceptions on mismatch; no model text is executed.

| Class/source | Exact new test signatures (public) and responsibility |
|---|---|
| ToolRegistryTests — tests/Lumos.Tests/ToolRegistryTests.cs | void RegistrationsAreClosedAndCannotBeExpandedByConfiguration(); void InvalidArgumentsNeverBind(string json); void PolicyRejectsUnauthenticatedExpiredOrForgedContexts(); Task OperationDeduplicatesAndRejectsConflictingIds(); Task RejectedOperationsDoNotExecute(string name, bool owner, bool expired, ToolResultCode expected); Task CountLimitsAndMalformedExecutorOutputsFailSafely(); Task CancellationAndTimeoutNeverReplayAnAmbiguousExecution(); Task RejectionsCannotHideLaterCompletedExecution(); void AuditDoesNotExposeOtherOwnersAndEvictsOldEntries(); void UnsafeBudgetsCannotStart(int executions, int rounds, int whole, int tool) |
| FunctionProtocolTests — tests/Lumos.Tests/FunctionProtocolTests.cs | void MalformedCallsFailClosed(string json, GenerationStatus expected); void OpaqueContinuationIsInternalAndHasNoSerializationSurface(); Task TransportRejectsUnsafeResponseShapes(string finish, bool tools, string part, GenerationStatus expected); Task ProviderPinningSurvivesAuthorizedTransientFailover(); Task WholeOperationCancellationInterruptsModelAndDoesNotExecute() |
| AIToolIntegrationTests — tests/Lumos.Tests/AIToolIntegrationTests.cs | AIToolIntegrationTests(ITestOutputHelper output); Task DiscoveryAndPingUseRealSignalRAndNeverExposePrivateProtocol(); Task RepeatedPingReusesActualTask(bool newId); Task ProviderFailureAfterPingRetainsEvidenceAndDoesNotReplay(int status); Task UnavailableDeviceDoesNotProduceSuccess(string target, ToolExecutionStatus status, ToolResultCode code); Task ParallelCallsNeverPartiallyExecute(); Task ModelInjectionCannotExpandTheAllowlist(string name, string args, ToolResultCode code); Task ProseCannotInvokeOrProveTools(); Task LimitsPreventFurtherExecution(int executions, int rounds, ToolResultCode code); Task SilentAgentTimesOutWithoutInventingPong(); Task DiscoveryRequiresOwner(string kind, int expected); Task PlainOwnerStringDoesNotGrantToolPermission(); Task CancellationAfterDispatchRetainsUncertainEvidence() |

Private fixture helpers are test-only: ToolRegistryTests.Context()→ToolExecutionContext creates safe IDs/deadline; Coordinator(CountingExecutor executor, ToolOptions? options=null)→ToolExecutionCoordinator creates synthetic components; CountingExecutor.ExecuteAsync has the IToolExecutor signature and returns valid/invalid typed output or never-completing task to test the waiting bound, increments Calls. FunctionProtocolTests.Request()→GenerationRequest constructs synthetic structured context; RefuseExecutor.ExecuteAsync throws if any unwanted dispatch occurs. AIToolIntegrationTests.Runtime(GeminiHttpStub handler, ConversationConfiguration? conversation=null)→BrainRuntime uses only SyntheticSecretStore and injected fake HTTP; CreateAsync(LocalTestHost host)→Task<Guid> and SendAsync(LocalTestHost host,Guid id,bool tools=true)→Task<ConversationOutcome> use authenticated local fixture APIs; Call(string name,string args,string id="opaque-call",bool signed=false)→string creates fake function JSON; Text(string text)→string creates fake visible JSON. These helpers have no owner-secret/real-provider fallback. Test traces include only sanitized correlation IDs and fixedpong. Normal tests cannot bill Gemini.

## Evidence and limits

Baseline184 passing; final245 passing, zero failures/skips. Complete isolated six-project build0 warnings/errors. Ordinary Debug copy was blocked by the owner's running Cloud; it was left running and separate repository artifacts used. See DEV_LOG for actual commands/results, separate-process and fake-Gemini/real-SignalR correlation IDs. Owner must restart updated Cloud before live verification. No live AI-tool acceptance, durable audit/recovery, cross-request deduplication or Task02.04 is claimed.
