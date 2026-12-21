# Task 02.04 — exact code reference

This catalog covers authored APIs/helpers/configuration/DTOs/routes/tests introduced or changed by Task02.04. Existing catalogs remain historical. All production public APIs also have XML docs. Compiler-generated record equality/deconstruction/accessors are standard C# behavior, not separately authored routines. Exact source paths below are repository-relative; execution/control behavior is specified by shared profiles plus each row.

## Method behavior profiles

- **D (typed data):** synchronous constructors/property access, inputs become immutable typed fields; no I/O/timeout/cancellation/credentials. No deliberate validation exception; boundary validators reject external invalid values. Records/context are not authorization. No raw output/auth field exists. Examples in TASK_APPROVAL/RUNBOOK.
- **V (pure validation):** bounded synchronous input→bool/null/safe code, no execution/credentials; fixed configuration exceptions for trusted invalid settings. No cancellation except async file hashing/loading explicitly listed. Untrusted values never appear in errors.
- **W (workspace/executable):** local owner-configured paths only, canonical/reparse/network/identity restrictions; bounded metadata/tree reads, no Git command or auth-file access. Invalid/inaccessible returnsfalse/null, config errors fixed InvalidOperationException; async I/O accepts token and propagates cancellation. Eligibility is not OS isolation.
- **P (process):** trusted constructor dependencies, fixed ArgumentList/no shell, cleared environment, bounded streams/deadlines, own child handle only. Production isolation denies generation. Returns typed safe result or fixed CodexOutputException, never raw provider/process errors. Only synthetic fake children used by normal tests.
- **R (Agent runtime):** wire/approval/identity/expiry validation, local allowlist/policy, one reader/active run, bounded queue/retained IDs. Caller/shutdown/task cancellation linked; safe state updates and2-second report bounds. No duplicate/reconnect replay; uncertainty quarantines. No raw errors/output.
- **C (Cloud/HTTP):** authenticated Owner/session/task ownership or assigned Device/current connection, exact immutable approval, single-use lock reservation; no local CLI process. Network5-second bounds, request cancellation propagated before approval; ambiguity after consuming approval preserves state/returns safe uncertainty. All diagnostics enum/fixed, no credential/raw exception body. HTTP auth/status mapping in TASK_APPROVAL.

## Public shared protocol — src/Lumos.Contracts/CodexContracts.cs

Profile D for every record/enum/constant; all positional parameters are init-only properties with the same type/name. DTO validation is separate. Dependencies: BCL Guid/time/collections/JSON string enums only. Test references: CodexRuntimeTests, CodexIntegrationTests, CodexSecurityTests.

| Exact declaration/signature | Field purpose / validation boundary |
|---|---|
| `static class CodexProtocol; const int Version = 1` | Additive Codex wire version; ping untouched |
| `enum CodexExecutionKind { ReadOnlyReview }` | Only supported execution kind, no write/generic shell |
| `enum CodexTaskState { Proposed, AwaitingApproval, Approved, Queued, Running, Succeeded, Failed, Rejected, Cancelled, TimedOut, Uncertain }` | Application state, not model prose; diagrams in TASK_APPROVAL |
| `enum CodexErrorCode { None, NotConfigured, Unavailable, UnsupportedVersion, InvalidExecutable, InvalidWorkspace, IsolationUnverified, ConfigurationUnreviewed, InvalidRequest, Forbidden, NotFound, Expired, AlreadyDecided, CapacityExceeded, AgentOffline, DispatchUncertain, InvalidTransition, ProcessStartFailed, NonzeroExit, MalformedOutput, OutputLimitExceeded, Cancelled, TimedOut, TerminationUncertain, Rejected, ResultUnavailable, DuplicateTask }` | Safe error allowlist; no raw exception field |
| `record CodexReviewRequest(string TargetDeviceId, string WorkspaceId, string Instruction, int TimeoutSeconds = 120, CodexExecutionKind Kind = CodexExecutionKind.ReadOnlyReview)` | Device/workspace safe IDs; instruction1–1024 nonblank/no unsupported controls;10–300 sec; exact kind |
| `CodexReviewRequest.override string ToString()` | Fixed redacted marker; no instruction formatting |
| `record CodexTaskProposal(Guid TaskId, CodexReviewRequest Request, DateTimeOffset CreatedAtUtc, DateTimeOffset ApprovalExpiresAtUtc, DateTimeOffset ExpiresAtUtc)` | Unique server ID, immutable request, UTC creation/≤2min decision/≤10min expiry |
| `CodexTaskProposal.override string ToString()` | Fixed marker, no content |
| `record CodexApproveRequest(CodexTaskProposal Proposal, bool ConfirmReadOnlyReview)` | Exact owner-reviewed echo and true confirmation, dedicated Owner API only |
| `record CodexDispatch(int ProtocolVersion, Guid ApprovalId, CodexTaskProposal Proposal, DateTimeOffset ApprovedAtUtc)` | Exact version/task/unique approval/request/server decision time |
| `record CodexCancellation(int ProtocolVersion, Guid TaskId, Guid ApprovalId)` | Typed dedicated owner cancellation correlation |
| `record CodexReviewResult(int ExitCode, int FindingCount, int EventCount)` | Actual exit0, count0–1000, events1–128 on success; no findings/source text |
| `record CodexTaskUpdate(int ProtocolVersion, Guid TaskId, Guid ApprovalId, CodexTaskState State, CodexErrorCode Code, CodexReviewResult? Result, DateTimeOffset ReportedAtUtc)` | Authenticated assigned-device report, bounded UTC/state/result correlation |
| `record CodexTaskSnapshot(CodexTaskProposal Proposal, CodexTaskState State, CodexErrorCode Code, Guid? ApprovalId = null, CodexReviewResult? Result = null, bool CancellationRequested = false)` | Owner-only full proposal and state; cancellation intent separate from proof |
| `CodexTaskSnapshot.override string ToString()` | State/code only |
| `record CodexTaskOutcome(CodexErrorCode Code, CodexTaskSnapshot? Task = null)` | Safe API operation status and optional owned snapshot |
| `record CodexTaskSummary(Guid TaskId, string TargetDeviceId, string WorkspaceId, CodexTaskState State, CodexErrorCode Code)` | Only task data Gemini can see; excludes request/approval/result |
| `record CodexAvailability(bool Installed, string? Version, bool NonInteractiveSupported, bool ReadOnlySupported, bool LiveExecutionEnabled, CodexErrorCode Code)` | Sanitized observed capability, never authentication; flag support is not confinement proof |
| `record CodexWorkspaceInfo(string Id, string DisplayName, bool Synthetic)` | Approved safe ID/nonsecret label/synthetic flag, no path |
| `record CodexAgentInfo(int ProtocolVersion, string DeviceId, CodexAvailability Availability, IReadOnlyList<CodexWorkspaceInfo> Workspaces)` | Authenticated assigned-device metadata; version/identity/≤8 safe unique entries checked |
| `static class CodexRules; static bool ValidRequest(CodexReviewRequest? request)` | V; validates shape/kind/IDs/instruction/duration, no I/O |
| `static bool ValidProposal(CodexTaskProposal? proposal)` | V; UUID and bounded UTC immutable timestamps; no expiry side effect |
| `static CodexErrorCode Validate(CodexDispatch? dispatch, string deviceId, DateTimeOffset now)` | V; typed approval/time/protocol/device→None/InvalidRequest/Forbidden/Expired |
| `static bool IsTerminal(CodexTaskState state)` | V; identifies succeeded/failed/rejected/cancelled/timed-out/uncertain no-new-execution states; uncertainty may reconcile terminal evidence |

Record request/wire inputs disallow unknown JSON members. Example: server creates proposal, Owner POSTs new CodexApproveRequest(snapshot.Proposal,true); Gemini never constructs this authorization. EveryImmutableApprovalBindingIsEnforced, UnauthorizedDispatchNeverExecutes, ExpiryRejectionAndOwnerIsolationAreEnforced and UnrelatedDeviceAndInvalidTransitionsCannotForgeResults cover these boundaries.

## Agent configuration/workspaces — src/Lumos.Agent/CodexConfiguration.cs

All types are internal; public properties exist only for strict local JSON deserialization, not HTTP configuration. Profiles V/W; dependencies BCL file/URI/regex/SHA256/JSON only.

| Exact signature/member | Purpose / input→output, effects/errors/cancellation/tests |
|---|---|
| `sealed record CodexExecutionOptions` | Nonsecret local configuration; no generation enable flag |
| `const string SupportedVersion = "0.179.0"` | Version checked against actual installed/help observations; unknown versions fail |
| `string? ExecutablePath { get; init; }; string? ExecutableSha256 { get; init; }` | Defaultnull; reviewed native path/pinned64-hex file digest |
| `int QueueCapacity { get; init; } = 4; int RecordCapacity { get; init; } = 128` |1–8 waiting /1–256 retained and≥queue; one active fixed |
| `IReadOnlyList<CodexWorkspaceDefinition> Workspaces { get; init; } = []` |≤8 unique entries; no approved real workspace default |
| `void Validate()` | V; fixed error on unsafe capacities/null/duplicates, no I/O |
| `static Task<CodexExecutionOptions> LoadAsync(string? path, CancellationToken token)` | W; optional absent file→disabled defaults,≤32768-byte JSON→strict validated config; unknown/invalid fixed exception, token propagation |
| `static Task<CodexExecutionOptions> LoadOptionalAsync(string? path, CancellationToken token)` | W; invalid optional capability→empty defaults, cancellation propagates; preserves ping setup |
| `record CodexWorkspaceDefinition(string Id, string DisplayName, string Path, string ExpectedOrigin, bool Approved = false, bool Synthetic = false)` | D/W; trusted local ID/label/root/Git origin/explicit review+synthetic flags. Full fields never discovery output |
| `static class CodexPathPolicy; static string? Canonical(string? path, bool directory)` | W; reject traversal/relative/UNC/device/stream/network and any ancestor reparse; existing local canonical path/null, no traversal to target |
| `static Task<bool> ExecutableAsync(CodexExecutionOptions options, CancellationToken token)` | W; canonical .exe/MZ/pinned SHA256 verification; async file read, no execution/auth; false or cancellation |
| `sealed class CodexWorkspaceRegistry; CodexWorkspaceRegistry(CodexExecutionOptions options)` | W; validate/snapshot immutable allowlist, no remote/config mutation |
| `IReadOnlyList<CodexWorkspaceInfo> List()` | W; current approved synthetic eligibility→minimal copies, no path/secret |
| `CodexWorkspaceDefinition? Find(string id)` | W; exact ID and current eligibility→trusted local definition/null |
| `static bool IsApproved(CodexWorkspaceDefinition definition)` | W; root/tree≤512/Git config≤8192/origin/secret/instruction/reparse/alternate restrictions; no Git process/network; false on failure |
| `interface ICodexIsolationPolicy; CodexErrorCode Check(CodexWorkspaceDefinition workspace)` | V; independent effective-isolation authorization, not model or configurable assertion |
| `sealed class UnverifiedCodexIsolationPolicy; CodexErrorCode Check(CodexWorkspaceDefinition workspace)` | V; always IsolationUnverified, no I/O; cannot be enabled by owner approval |

Tests: WorkspaceRegistryRequiresApprovedCanonicalSyntheticGitIdentity, WorkspaceAuditRefusesUnreviewedSurfaces, ExecutableValidationFailsClosed, ActualWindowsJunctionCannotEscapeApprovedWorkspace, GitAlternatesAndExecutableSettingsAreRejected, InvalidOptionalConfigurationFailsClosedWithoutAffectingPingSetup. Examples/configuration table in CODEX_RUNTIME; owner-only fixture recipe in RUNBOOK. Time-of-check races/secret contents/global policy not verified; production gate stays closed.

## Process adapter/parser — src/Lumos.Agent/CodexProcessRunner.cs

Profile P unless stated. No normal test invokes an actual Codex generation; fake native fixtures/children never execute binary data. Dependencies ProcessStartInfo/Process, streams/tasks/JSON/regex and Contracts. No package.

| Exact type/signature | Purpose / I/O, effects, failure/cancellation and tests |
|---|---|
| `static class CodexOutputSanitizer; static bool TryParse(string text, out int findingCount)` | V;≤4096-char exact one-property JSON findingCount0–1000→bool/count; extra/raw content refused, no I/O |
| `sealed class CodexEventParser` | Bounded ephemeral JSONL state, no content logging/public thought surface |
| `const int StreamLimit = 65536; const int LineLimit = 16384; int EventCount { get; private set; }` | Per-stream characters/line/event limits; max128 |
| `Task ReadAsync(TextReader reader, CancellationToken token)` | Stream consume with caller IO token, bounded lines/events/order; fixed CodexOutputException for malformed/limit; no raw errors escape |
| `CodexReviewResult? Result(int exitCode)` | V; exit0+completed valid numeric final→safe result, otherwise null |
| `private void ParseLine(string line)` | V; strict ordered/unique JSONL events, ignore private content, reject file-change/failure/unknown/trailing events |
| `sealed class CodexOutputException(CodexErrorCode code) : Exception; CodexErrorCode Code { get; }` | Fixed error message, safe enum only, no stdout/stderr detail |
| `record CodexRunResult(CodexTaskState State, CodexErrorCode Code, CodexReviewResult? Result = null)` | D; typed runtime outcome, no raw content |
| `interface ICodexProcessRunner; Task<CodexAvailability> ProbeAsync(CancellationToken token)` | Fixed version/help only, never login/auth/generation |
| `Task<CodexRunResult> ReviewAsync(CodexDispatch dispatch, CodexWorkspaceDefinition workspace, CancellationToken token)` | Exact approved read-only operation, independent gate, bounded result; no model flags |
| `interface ICodexChildProcess : IDisposable` | Trusted owned-handle seam for deterministic lifecycle tests |
| `TextReader Stdout { get; }; TextReader Stderr { get; }; TextWriter Stdin { get; }; int ExitCode { get; }; bool TreeCompletionConfirmed { get; }` | Owned streams/actual exit/full-tree evidence; not public API/output strings |
| `Task WaitAsync(CancellationToken token); Task<bool> TerminateAsync(CancellationToken token); void Dispose()` | Wait/terminate only created handle; bounded caller token, bool complete-tree proof; dispose handle |
| `interface ICodexChildFactory; ICodexChildProcess Start(ProcessStartInfo start)` | Trusted internally built plan→owned child; never remote arbitrary executable |
| `sealed class CodexChildFactory; ICodexChildProcess Start(ProcessStartInfo start)` | Process.Start only; failure caught/sanitized by runner |
| `private sealed class Child(Process process) : ICodexChildProcess` | Wraps returned Process only, same stream/exit properties above; TreeCompletionConfirmed=false, no OS proof claimed |
| `Child.Task WaitAsync(CancellationToken token); Task<bool> TerminateAsync(CancellationToken token); void Dispose()` | WaitForExitAsync, Kill(entireProcessTree:true) then bounded wait, false complete-tree proof; no external PID lookup; dispose |
| `sealed class CodexProcessRunner(CodexExecutionOptions options, ICodexIsolationPolicy isolation, ICodexChildFactory? factory = null)` | Capture trusted local settings/gate/owned-child factory; no constructor I/O |
| `static ProcessStartInfo StartInfo(string executable, string directory, IEnumerable<string> arguments)` | V/P; private trusted plan inputs→ArgumentList/no-shell/hidden/redirects, environment cleared except SystemRoot; no auth lookup |
| `Task<CodexAvailability> ProbeAsync(CancellationToken token)` | Native validation then fixed --version/exec --help with5s deadline; sanitized version/flags, LiveExecutionEnabled=false; unsupported/missing safe codes; caller cancellation propagates |
| `Task<CodexRunResult> ReviewAsync(CodexDispatch dispatch, CodexWorkspaceDefinition workspace, CancellationToken token)` | Recheck approval/proposal/expiry/gate/workspace/exe, fixed argv/stdin; consume streams/verify exit/tree/result; typed failure/uncertainty. Production gate denies before start |
| `private Task<string> ProbeTextAsync(string[] args, CancellationToken token)` | Fixed private probe args only, bounded text/exit; own cleanup on error, no diagnostic forwarding |
| `private static Task<string> ReadBoundedAsync(TextReader reader, CancellationToken token)` |≤65536 characters or fixed limit exception |
| `private static Task DrainAsync(TextReader reader, CancellationToken token)` | Bound/discard stderr; no logging |
| `private static Task WaitIoAsync(IEnumerable<Task> tasks, CancellationToken token)` | Await each concurrent reader/exit; first fault surfaced immediately, root cancellation propagated |

The real child adapter cannot prove full containment and never attests it. Process plan parsing is verified with appended --help only; no effective sandbox or authenticated generation claim. Tests: AvailabilityChecksKnownVersionAndRequiredControls, MissingSandboxControlsStayUnsupported, ProductionGateBlocksBeforeAnyProcessStart, ProcessPlanIsFixedAndChildEnvironmentIsEmptyOfSecrets, InvalidProcessOutputCannotBecomeSuccess, ProcessStartAndUnconfirmedTreeHaveSafeOutcomes, ParserBoundsEventsAndRequiresValidatedNumericFinalResult, ParserRejectsInvalidEventOrderAndDuplicateFields, ParentExitWithoutTreeProofIsUncertainAndAttemptsOwnedCleanup, ProcessCancellationUsesOwnedHandleAndConfirmedTermination, StreamLimitsRejectStdoutAndStderr, OutputViolationDoesNotWaitForProcessExit, RunnerRefusesMissingApprovalAndExpiredDispatch.

## Agent queue — src/Lumos.Agent/CodexRuntimeManager.cs

Profile R. All types internal; dependencies options/registry/isolation/runner/time/channel/lock/semaphore and Contracts only.

| Exact signature | Purpose / behavior and test |
|---|---|
| `interface ICodexRuntime` | Agent metadata/queue/cancel/snapshot/background lifecycle boundary |
| `Task<CodexAgentInfo> GetInfoAsync(CancellationToken token)` | At most one active capability probe/cache30s; excess requests Unavailable, minimal eligible workspaces; no generation |
| `Task<CodexErrorCode> EnqueueAsync(CodexDispatch dispatch, CancellationToken token)` | Validate identity/version/approval/expiry/workspace, reserve ID/queue, publish receipt, return immediately; no complete review wait |
| `Task<CodexErrorCode> CancelAsync(CodexCancellation cancellation, CancellationToken token)` | Correlated owned ID+approval; cancel queued definitively/running cooperatively, no model permission |
| `IReadOnlyList<CodexTaskUpdate> Snapshots()` | Locked safe cache copy for state-only reconnect, never execute |
| `Task RunAsync(Func<CodexTaskUpdate, CancellationToken, Task> report, CancellationToken token)` | Single-use background worker, one active run, bounded shutdown/reporting; never reconnect replay |
| `sealed class CodexRuntimeManager; CodexRuntimeManager(string device, CodexExecutionOptions options, ICodexProcessRunner? runner = null, ICodexIsolationPolicy? isolation = null, TimeProvider? clock = null)` | Validate device/options/capture trusted dependencies; production defaults are physical runner+deny policy |
| `private sealed class Entry(CodexDispatch dispatch)` | Immutable dispatch, cancellation source, Ready receipt barrier and safe current update; bounded by record capacity |
| `private Task ExecuteAsync(Entry entry, CancellationToken stopping)` | Await receipt, check terminal/quarantine, revalidate workspace/time/policy, linked run budget, invoke once; bounded cleanup/unknown termination→uncertainty |
| `private static bool ValidResult(CodexRunResult result)` | V; safe terminal/code/result bounds, no payload on failure |
| `private Task FinishAsync(Entry entry, CodexRunResult result)` | Update cache/time under lock, quarantine uncertainty, publish safe evidence |
| `private Task PublishAsync(Entry entry)` | Copy safe update then report2s, swallow raw transport errors, retain cache for reconnect |

Examples: enqueue server dispatch, observe state; never manually synthesize owner approval. QueueCapacityConcurrencyAndDeduplicationAreEnforced, UnauthorizedDispatchNeverExecutes, CancellationAndDeadlineReachTheOwnedRunner, UncertainRuntimeCannotStartAnotherTask and real SignalR tests cover lifecycle.

AgentRuntime.cs constructor adds optional ICodexRuntime? codex=null after existing settings/logger/clock arguments. Agent RunAsync starts/awaits Codex worker, always cleans up own connection even if worker shutdown unconfirmed. RegisterAsync replays snapshots only. New private Task ReceiveCodexAsync(CodexDispatch dispatch) enqueues typed work and safely reports capacity/quarantine refusal; private Task ReportCodexAsync(CodexTaskUpdate update,CancellationToken cancellationToken) invokes correlated hub method/logs only task ID/code. No owner processes terminated. Program.cs loads only LUMOS_CODEX_CONFIG or output/config/codex.runtime.json via optional loader; failure disables capability while ping remains. Agent csproj adds content copy only, no new reference/package.

## Cloud coordinator — src/Lumos.Cloud/CodexTaskCoordinator.cs

Profile C. No local process API or Agent reference. Uses existing TaskCoordinator registry and IHubContext<AgentHub>, credentials membership only, UTC clock and trusted limits.

| Exact signature | Purpose / validation/output/effects |
|---|---|
| `record CodexTaskOptions(int Capacity = 128, int ApprovalSeconds = 120, int LifetimeSeconds = 600); void Validate()` | V/C;1–256 tasks,10–120 decision seconds, lifetime>decision and≤600; invalid trusted setup fixed exception |
| `sealed class CodexTaskCoordinator(IHubContext<AgentHub> hub, TaskCoordinator devices, LocalCredentials credentials, TimeProvider clock, CodexTaskOptions options)` | Capture singleton dependencies, bounded dictionary/lock; no constructor I/O |
| `private sealed class Entry(string owner, CodexTaskSnapshot snapshot)` | Server owner, immutable current snapshot, last device report/start time; never client owner input |
| `Task<(CodexErrorCode Code, CodexAgentInfo? Info)> GetAgentAsync(string owner, string device, CancellationToken token)` | Safe owner/device→current connection RPC5s, validate returned device/version/limits/names, no paths; caller cancellation propagates |
| `Task<CodexTaskOutcome> ProposeAsync(string owner, CodexReviewRequest request, CancellationToken token)` | Validate typed input/approved synthetic discovery/capacity, new UUID+UTC deadlines and AwaitingApproval; no process/dispatch |
| `CodexTaskOutcome Get(string owner, Guid id)` | Owner-isolated snapshot/expiry or indistinguishable NotFound |
| `Task<CodexTaskOutcome> ApproveAsync(string owner, Guid id, CodexApproveRequest approval, CancellationToken token)` | Exact UTC proposal/equality/confirmation/single-use/online checks, reserve unique approval then send once; ambiguous send preserves actual receipt state, never retry |
| `CodexTaskOutcome Reject(string owner, Guid id)` | Owner AwaitingApproval→Rejected; duplicate/expired denied |
| `Task<CodexTaskOutcome> CancelAsync(string owner, Guid id, CancellationToken token)` | Definite preapproval cancel or separate intent+typed approved cancellation; offline/ambiguous→uncertain, no inferred stop |
| `CodexErrorCode Report(string device, string connection, CodexTaskUpdate? update)` | Authenticated current connection/assignment/task/approval/time/state/result validation; idempotent same update, no contradictory overwrite |
| `private Entry? Owned(string owner, Guid id)` | V; safe owner/nonempty ID and exact stored owner lookup |
| `private CodexTaskSnapshot Refresh(Entry entry)` | V/C; unapproved decision expiry definite TimedOut, dispatched expiry Uncertain |
| `private static bool SafeOwner(string? owner)` | V; ASCII ID1–128 |
| `private static bool ValidUpdate(CodexTaskUpdate update)` | V; known state/code, success-only numeric result; no executable/raw payload |
| `private static bool ValidInfo(CodexAgentInfo? info, string device)` | V; assigned device/version, safe capability version/code,≤8 unique synthetic IDs/labels |

TaskCoordinator.cs adds server-only string? Connection(string device) and bool CurrentConnection(string device,string connection), both locked, never exposed in DTO/log. AgentHub.cs IAgentClient adds Task<CodexAgentInfo> GetCodexInfo(), Task ReceiveCodexTask(CodexDispatch dispatch), Task CancelCodexTask(CodexCancellation cancellation). AgentHub constructor adds CodexTaskCoordinator; public CodexErrorCode ReportCodexUpdate(CodexTaskUpdate? update) derives Device/current connection from auth, no body identity. Existing ping methods unchanged.

CloudApplication.Build(LocalCredentials credentials,int port=5140,TimeProvider? clock=null,ILoggerProvider? logProvider=null,BrainRuntime? brain=null,CodexTaskOptions? codexOptions=null) validates/registers singleton options/coordinator, maps Owner APIs and expanded reviewed registry. Loopback-only/auth/body/SignalR boundaries unchanged. No new project reference.

Tests: ExactOwnerApprovalRunsFakeCodexThroughRealSignalR, EveryImmutableApprovalBindingIsEnforced, ExpiryRejectionAndOwnerIsolationAreEnforced, UnrelatedDeviceAndInvalidTransitionsCannotForgeResults, DedicatedOwnerCancellationStopsOnlyOwnedTask, CapacityAndOfflineAreExplicit, ReconnectNeverReplaysCodexExecution, ApprovalDoesNotBypassProductionIsolation.

## HTTP handlers — src/Lumos.Cloud/CodexEndpoints.cs

Profile C; all route types/handlers internal and Owner-only. Exact endpoint paths/typed input/response/status effects are in TASK_APPROVAL. Each mapped lambda gets ClaimsPrincipal/CodexTaskCoordinator/CancellationToken (where async), derives server Owner and passes only typed requests. No route accepts executable/path/flags.

- `record CodexDecisionRequest`: strict empty{} for reject/cancel.
- `record CodexDiscoveryResponse(CodexErrorCode Code,CodexAvailability? Availability=null,IReadOnlyList<CodexWorkspaceInfo>? Workspaces=null)`: only capability or ID/labels.
- `record CodexResultResponse(Guid TaskId,CodexTaskState State,CodexErrorCode Code,CodexReviewResult? Result)`: safe numeric result, no original instruction.
- `static class CodexEndpoints; static void Map(WebApplication app)`: register eight paths, RequireAuthorization("Owner"), no I/O during mapping.
- `private static IResult Discovery((CodexErrorCode Code,CodexAgentInfo? Info) response,bool workspaces)`: safe selected projection/status.
- `private static IResult Result(CodexTaskOutcome outcome,Guid taskId)`: owned success numeric result or409 ResultUnavailable.
- `private static IResult Reply(CodexTaskOutcome outcome,int success=200)` and `private static int Status(CodexErrorCode code)`: safe JSON/status mapping.
- `private static Task<IResult> GuardAsync(Func<Task<IResult>> action,CancellationToken token)`: caller abort499 before consumed decision, other safe Unavailable503; no raw error.
- `private static string Owner(ClaimsPrincipal user)`: NameIdentifier only, no body owner.

AllCodexRoutesRequireOwner, ProposalCannotSupplyPathsFlagsOrAuthorization and actual local tests cover auth/contracts. Eight saved noauth Postman request YAML files cover401 before work;19 total saved collection checks, no workspace publication or credentials.

## Gemini/registry additions and changed public APIs

Paths src/Lumos.Contracts/ToolContracts.cs, src/Lumos.Brain/* and src/Lumos.Cloud/CloudToolExecutor.cs/ConversationEndpoints.cs. Existing two-tool behavior remains default.

| Exact addition/change | Purpose / limits/tests |
|---|---|
| `ToolNames.CodexStatus="codex_status"; ListWorkspaces="list_workspaces"; CodexReview="codex_review"; CodexTaskStatus="codex_task_status"` | Reviewed metadata/proposal names only; no approve/cancel/implement |
| `ToolRisk.ProposalOnly; ToolOutputContract.CodexMetadata; ToolExecutionStatus.AwaitingApproval` | Proposal is explicitly not process authorization/success |
| `ToolResultCode.CodexStatusObserved, WorkspacesListed, CodexProposalCreated, CodexTaskObserved, CodexUnavailable` | Closed safe function outcomes |
| `ToolExecutionContext.bool AllowCodexTools { get; init; }` | Server-only second opt-in; never owner execution approval |
| `ToolArguments.string? WorkspaceId { get; init; }; string? ReviewInstruction { get; init; }; Guid? CodexTaskId { get; init; }` | Closed typed workspace/instruction/status ID; ToString override fixed/redacted |
| `ToolExecutionResult.CodexToolMetadata? Codex { get; init; }` | Optional closed minimal metadata; no code/raw text |
| `record CodexToolMetadata(CodexAvailability? Availability=null,IReadOnlyList<CodexWorkspaceInfo>? Workspaces=null,CodexTaskSummary? Task=null)` | Exactly selected output type; structural validation before provider |
| `ConversationMessageRequest.bool EnableCodexTools { get; init; }` | Defaultfalse; requires EnableTools and authenticated Owner |
| `static ToolRegistry CreateWithCodex(int timeoutMilliseconds=5000)` | Six reviewed definitions; CreateDefault still exactlytwo |
| `internal static bool CodexName(string? name)` | Exact four names; KnownName now six |
| `private static IReadOnlyList<ToolDefinition> CodexDefinitions(int timeout)` | Trusted fixed closed schemas and risk/output/location, no I/O |
| `private bool BindCodex(string name,JsonElement arguments,out ToolArguments bound)` | Exact fields/types/lengths/regex/GUID/controls; no authorization interpretation |
| `private static bool ValidDefinition(ToolDefinition? definition)` | Constructor now≤6 definitions, exact codex schema/risk/location, duplicates rejected |
| `OwnerToolAuthorizationPolicy.IsAuthorized(ToolExecutionContext context,ToolDefinition definition)` | Existing Owner/UTC/allowlist plus separate Codex opt-in and ProposalOnly-only review risk |
| `FunctionCallOrchestrator.CreateContext(ConversationCaller caller,Guid conversationId,bool allowCodexTools)` | New overload; existing two-param overload defaultsfalse; no I/O |
| `ToolExecutionCoordinator.private static bool ValidCodexResult(ToolDefinition definition,ToolInvocation invocation,ToolExecutionResult result)` | Closed capability/workspace/task shape, safe IDs/state/code, proposal AwaitingApproval; no result/source |
| `ToolOperation.InvokeAsync(string name,JsonElement arguments,string? providerCallId,CancellationToken cancellationToken)` | Existing signature; dedup key now includes workspace/instruction/task ID, defensive metadata list copy |
| `CloudToolExecutor.private Task<ToolExecutionResult> ExecuteCodexAsync(ToolInvocation invocation,ToolExecutionContext context,CancellationToken token)` | Short owner metadata/proposal adapter only; never approve/execute/wait for complete Codex |
| `private static CodexTaskSummary Summary(CodexTaskSnapshot snapshot); private static bool CodexName(string? name)` | Minimal projection/exact local constants, no raw prompt/result |
| `ConversationEndpoints.Tools(ClaimsPrincipal user,IToolRegistry registry,IToolAuthorizationPolicy policy,TimeProvider clock,bool includeCodex=false)` | GET /api/tools stays2 by default; explicit Owner ?includeCodex=true shows6; no I/O |
| `ProviderFunctionTurn.FunctionContent(ToolExecutionResult result)` | Adds only safe codex metadata; signed continuation stays internal |
| `FunctionRequestContext.IsValid` | Up to6 authorized declarations, same3 exchanges/65536-byte continuation bound |
| `ProviderFunctionTurn.Parse(JsonElement content); ToolRegistry.TryBind(...)` | Existing4KiB arg bound retained except codex_review≤8192 chars for bounded Unicode instruction; JSON/body limits otherwise unchanged |
| `ConversationService.SendCoreAsync(...)` | Require EnableTools for EnableCodexTools, trusted context passes explicit flag |
| `PromptContextBuilder.BuildCore(...)` | Bounded trusted guidance: proposal is AwaitingApproval, cannot infer consent/approve/cancel/share output; still counts toward context cap |

Schema: codex_status/list_workspaces require only targetDeviceId; codex_review requires targetDeviceId/workspaceId/instruction (fixed model default120sec review); codex_task_status requires canonical nonempty UUID taskId. All additional/duplicate/mistyped fields fail. Short function budget unchanged3 executions/4 model rounds/20sec; actual long review is never in that loop. Singleton provider/quota/retry/pinning/accounting unchanged.

Tests: AdditionalFieldsAndInvalidCodexArgumentsAreRejected, ModelRegistryCannotAuthorizeOrCancelExecution, GeminiProposalCannotApproveOrReceiveRepositoryContent, ExistingToolOptInDoesNotEnableCodex; all245 previous cases preserved.

## Owner verification script

`scripts/Verify-CodexRuntime.ps1` has Preflight (default) and Live parameter sets. Exact parameters: [switch]Preflight; [switch]Live; [switch]AllowCodexUsage; [guid]ApprovedTaskId=Empty; [string]BaseUrl="http://127.0.0.1:5140"; [string]TargetDeviceId="pc-one"; [string]WorkspaceId="lumos-synthetic".

Preflight does metadata GETs only: owner/authenticated connected device, configured installation/help/version and approved synthetic workspace. Prints safe booleans/version/code/IDs; a passed preflight does not establish isolation. Live requires acknowledgment and an existing separately approved bound task. It observes at most one task, submits/approves/cancels/replays zero tasks, requires live-enabled capability and verifies task/approval/device/workspace/kind/state/result correlation. Production denies before polling as live is disabled. Account allocation/possible charges belong to owner approval.

Script-private `Get-LumosCodexJson([string] $Path)` uses scoped loopback HttpClient, header-only owner token resolved privately Process→User, redirects/cookies off,10s HTTP /40s preflight or400s live total, parsed JSON or fixed safe error, response disposed. No auth query/login/Codex credential read or unrestricted output. Missing usage flag refuses before credentials/requests. AST and refusal guard checked, neither preflight against owner credentials nor live generation automatically executed. RUNBOOK has exact commands.

## Tests and helper catalog

All new test classes under tests/Lumos.Tests use xUnit/BCL/current references only. Async tests return Task; sync tests void. Theory arguments are fixed synthetic data. Existing LocalTestHost adds optional CodexTaskOptions? codexOptions=null; RunningAgent adds optional ICodexRuntime? codex=null. No real secret fallback/generation.32 runtime +25 integration +18 security cases =75 new,320 overall.

- CodexRuntimeTests: WorkspaceRegistryRequiresApprovedCanonicalSyntheticGitIdentity(); WorkspaceAuditRefusesUnreviewedSurfaces(string name); ExecutableValidationFailsClosed(); AvailabilityChecksKnownVersionAndRequiredControls(string version,bool supported); MissingSandboxControlsStayUnsupported(); ProductionGateBlocksBeforeAnyProcessStart(); ProcessPlanIsFixedAndChildEnvironmentIsEmptyOfSecrets(); InvalidProcessOutputCannotBecomeSuccess(string kind); ProcessStartAndUnconfirmedTreeHaveSafeOutcomes(); ParserBoundsEventsAndRequiresValidatedNumericFinalResult(); ParserRejectsInvalidEventOrderAndDuplicateFields(string json); QueueCapacityConcurrencyAndDeduplicationAreEnforced(); UnauthorizedDispatchNeverExecutes(string kind); CancellationAndDeadlineReachTheOwnedRunner(bool timeout); UncertainRuntimeCannotStartAnotherTask().
- CodexIntegrationTests(ITestOutputHelper output): ExactOwnerApprovalRunsFakeCodexThroughRealSignalR(); AllCodexRoutesRequireOwner(string kind,int expected); ProposalCannotSupplyPathsFlagsOrAuthorization(string json); ExpiryRejectionAndOwnerIsolationAreEnforced(); EveryImmutableApprovalBindingIsEnforced(string field); UnrelatedDeviceAndInvalidTransitionsCannotForgeResults(); DedicatedOwnerCancellationStopsOnlyOwnedTask(); ApprovalDoesNotBypassProductionIsolation(); CapacityAndOfflineAreExplicit(); ReconnectNeverReplaysCodexExecution(); GeminiProposalCannotApproveOrReceiveRepositoryContent(); ExistingToolOptInDoesNotEnableCodex().
- CodexSecurityTests: ActualWindowsJunctionCannotEscapeApprovedWorkspace(); InvalidOptionalConfigurationFailsClosedWithoutAffectingPingSetup(); AdditionalFieldsAndInvalidCodexArgumentsAreRejected(string name,string arguments); ModelRegistryCannotAuthorizeOrCancelExecution(); ParentExitWithoutTreeProofIsUncertainAndAttemptsOwnedCleanup(); ProcessCancellationUsesOwnedHandleAndConfirmedTermination(); StreamLimitsRejectStdoutAndStderr(bool stderr); OutputViolationDoesNotWaitForProcessExit(); RunnerRefusesMissingApprovalAndExpiredDispatch(); GitAlternatesAndExecutableSettingsAreRejected(bool alternate).
- Security private Windows helpers: void CreateJunction(string link,string target), void RemoveJunction(string link,string fixtureRoot), extern SafeFileHandle CreateFile(string path,uint access,uint sharing,IntPtr security,uint creation,uint flags,IntPtr template), extern bool DeviceIoControl(SafeFileHandle handle,uint code,byte[] input,int inputLength,IntPtr output,int outputLength,out int bytesReturned,IntPtr overlapped). Only owned artifact paths; System32/kernel32 reparse creation/unlink, no shell/elevation; explicit boundary before unlink/cleanup. First fixture cleanup failure retained in DEV_LOG, corrected test passes.

CodexTestDoubles.cs:
- SyntheticCodexWorkspace(): creates owned artifact Git/source/fake nonexecuted MZ fixture, Definition/Options/FakeExecutable; CodexDispatch Dispatch(string? instruction=null) creates exact synthetic approval; void Dispose() verifies artifacts boundary then removes owned fixture only.
- VerifiedFakeCodexIsolation.Check(CodexWorkspaceDefinition workspace)→None only injected tests.
- FakeCodexRunner.ProbeAsync(CancellationToken token)→synthetic status; ReviewAsync(CodexDispatch dispatch,CodexWorkspaceDefinition workspace,CancellationToken token) counts/controls fake execution and Entered channel; no binary/network.
- CodexRuntimeHarness(SyntheticCodexWorkspace fixture,FakeCodexRunner runner,CodexExecutionOptions? options=null,bool verified=true) starts bounded fake worker; Task<CodexTaskUpdate> WaitAsync(Guid taskId,CodexTaskState state) synchronizes with8-second limit; ValueTask DisposeAsync() stops only owned worker.
- FakeCodexChildFactory.Start(ProcessStartInfo start) captures plans/returns queued fake child or throws fixed synthetic diagnostic.
- FakeCodexChild(string stdout,string stderr="",int exit=0) owns in-memory streams, controllable tree/termination/wait; Task WaitAsync(CancellationToken token), Task<bool> TerminateAsync(CancellationToken token), void Dispose(). No actual process.
- Integration private helpers: CodexRuntimeManager Runtime(SyntheticCodexWorkspace fixture,FakeCodexRunner runner); Task<CodexTaskSnapshot> ProposeAsync(LocalTestHost host); Task<HttpResponseMessage> ApproveAsync(LocalTestHost host,CodexTaskSnapshot task); Task<CodexTaskSnapshot> WaitAsync(LocalTestHost host,Guid taskId,CodexTaskState state). Authenticated real loopback fixture calls only;30-second fixture cancellation and registration/events/poll bounds.
- Parser test private constant ValidEvents is synthetic JSONL; no sensitive output.

## Evidence and unresolved gates

Baseline245 pass; final320 pass,0 failures/skips. Complete isolated build0 warnings/errors13.14s; final tests17s. DeadlineCrossingDuringValidationDoesNotStartProcess adds a deterministic final-validation expiry guard (TimedOut/Expired, zero runner calls); its private AdvancingIsolation(ManualClock clock).Check(CodexWorkspaceDefinition workspace) advances only the fake clock and returns None. This fake policy never enters production composition. Actual fake-Codex/real-SignalR task/result/approval evidence, real reconnect and separate-process ping/loopback/Postman results are recorded in DEV_LOG. Script/live/effective isolation status is explicit: live Codex not run and production blocked. No commit/push, Phase03 or actual source review.
