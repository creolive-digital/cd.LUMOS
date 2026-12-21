# AI tool registry — Task 02.03

The implemented registry contains exactly two reviewed read-only operations. Tools require an authenticated Owner **and** an explicit message request with `enableTools:true`. Default text clients remain text-only. Gemini requests are proposals; application authorization and validation decide execution. No new Windows execution capability, package or executable instruction format was added.

| Function | Input JSON (closed) | Typed output | Required role / risk | Location / default timeout |
|---|---|---|---|---|
| list_connected_devices | {} | ConnectedDevice[]: registered connected device IDs and true connectivity flags | Owner / ReadOnly | Cloud / 5000 ms |
| system_ping | {"targetDeviceId":"pc-one"} | PingReceipt(TaskId,TargetDeviceId,"pong") only after verified success | Owner / ReadOnly | Agent through existing system.ping / 5000 ms |

Discovery excludes offline identities, tokens, connection IDs, addresses and machine properties. Ping accepts exactly one case-sensitive string field, length1–64, ASCII letters/digits/dot/underscore/hyphen; the identity must also exist in the server's authenticated device map. A registered offline target yields Offline/AgentOffline; an unknown configured identity yields Rejected/UnsupportedDevice. No task is reserved in either case. Connectivity may change after discovery.

Registrations are trusted code in [ToolRegistry.cs](../src/Lumos.Brain/ToolRegistry.cs), immutable after construction. Every ToolDefinition includes Name, Description, InputSchema, OutputContract, RequiredRole, Risk, TimeoutMilliseconds, Location and Allowlisted. Duplicate/unreviewed names, incorrect schemas/locations/contracts, non-Owner privileges and excessive timeouts cause a fixed registration error. JSON binding rejects extra/duplicate properties, invalid types and nested executable objects. Extension requires reviewed code, schemas, typed outputs, authorization, tests and documentation; configuration cannot register commands.

## Layers and execution

Contracts defines transport-independent typed declarations, invocations, results and evidence. Brain references Contracts and owns registry, policy, orchestration and bounded audit. Cloud references Brain/Contracts, implements IToolExecutor using its existing registry/task coordinator. Agent still references only Contracts and executes only the pre-existing PingExecutor. There is no circular reference, new project or new NuGet dependency.

Cloud DI registers singleton IToolRegistry, IToolAuthorizationPolicy, IToolExecutor, IToolAuditSink, ToolExecutionCoordinator, FunctionCallOrchestrator and validated ToolOptions. BrainRuntime's existing singleton ProviderManager/store/service are retained; tools are wired once before listening. No credential lookup or provider probe occurs during composition. Missing optional Gemini configuration still permits authenticated direct SignalR ping and read-only discovery.

ToolOperation creates one request-local cache. Validation/policy checks precede execution. Its key is the validated function name plus target identity; repeated semantic calls reuse the same evidence/task. A reused opaque provider call ID must retain its original semantic key; conflicts are rejected. The cache reserves an uncertain entry before dispatch, including exceptions/cancellation, so later model rounds cannot replay it. At most four call proposals and three distinct executions exist by hard limit. Separate HTTP requests are separate logical operations: **no durable or cross-request idempotency guarantee** exists.

The coordinator validates outputs against the declared contract before sending them to Gemini. It accepts only bounded unique valid device IDs, or exact task/target/pong correlation. Typed failure outputs contain no device list/ping payload. Malicious/free-form results become Failed/InvalidToolResult. Audit must accept the initial record before execution; audit failure blocks dispatch. The default sink retains at most4096 safe metadata records, evicting oldest, with owner/operation isolation; it is not durable security audit storage.

## Configuration

Nonsecret [conversation.json](../config/conversation.json):

| Property under tools | Default | Hard range / behavior |
|---|---:|---|
| maxExecutions | 3 | 1–3 distinct tools per message |
| maxModelRounds | 4 | 1–4 logical Gemini rounds; last round cannot dispatch another tool |
| operationTimeoutMilliseconds | 20000 | 100–120000 ms; includes model calls, waits and tool work |
| toolTimeoutMilliseconds | 5000 | 100–10000 ms; shortened by remaining whole-operation budget |

The existing conversation deadline (default30000 ms), provider deadlines, request/token/session/queue limits remain additional bounds. A budget starts before the session gate, so waiting cannot gain fresh execution time. Configuration validation fails closed for invalid ranges/unknown members. Invalid optional Brain configuration does not disable local transport authentication.

## Discovery and opt-in example

Owner-authenticated GET /api/tools returns ToolDefinition[], no model/device work and no credentials. Device credentials receive403; missing/invalid credentials401. The existing POST /api/conversations/{conversationId}/messages adds optional enableTools:false and returns existing fields plus executions[] and modelRounds. Existing constructor/wire fields remain compatible. See [RUNBOOK](RUNBOOK.md) for secure header setup; never put tokens in URLs.

```json
{"text":"Use system_ping for pc-one and report the verified result.","maxOutputTokens":128,"authorizeTransientFailover":false,"enableTools":true}
```

An HTTP200 means a visible model answer was committed, not that every proposed operation succeeded. Inspect executions[].status/code/taskId; assistant prose is untrusted. Unknown/unauthorized functions terminate safely. Invalid known arguments/offline/failure can return typed failure to the model for explanation. Execution proof remains independent of that explanation.

See [FUNCTION_CALLING](FUNCTION_CALLING.md), [TOOL_SECURITY](TOOL_SECURITY.md) and [exact API catalog](CODE_REFERENCE_TASK_0203.md). Automated coverage: ToolRegistryTests, FunctionProtocolTests and AIToolIntegrationTests. Owner-only live AI-tool verification remains pending. No Task02.04, commit, push or deployment is authorized automatically.
