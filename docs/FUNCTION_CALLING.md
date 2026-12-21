# Gemini structured function calling — Task 02.03

## Task02.04 extension — metadata/proposals, no model execution authority

A separate EnableCodexTools=false request property controls four reviewed declarations alongside existing EnableTools. Default clients still receive zero or original two functions. Authorized Codex context can contain6 declarations; short loop remains3 executions/4 rounds/20s, no parallel batches/replay. Only codex_review argument JSON can reach8192 characters for the bounded Unicode instruction; other argument bounds remain4096, transcript65536.

codex_review creates server-owned AwaitingApproval metadata, with ProposalOnly risk and no process. The model cannot call approve/cancel/implement or infer owner consent. A dedicated Owner API later approves an exact immutable proposal and dispatches typed Agent work asynchronously. codex_task_status returns only owned minimal state; no full request, approval, numeric review result, raw output, thought or local source is sent to Gemini.

Existing opaque signed continuation, provider pinning, singleton quota/failover/circuit/usage and final-round accounting remain. Production Codex live execution is unconditionally blocked until effective isolation gates verified. Owner13:32 evidence below verifies prior real AI discovery/ping, not Codex or complete provider token consumption.

## Owner live AI-tool verification — 2026-12-21, 13:32 local

Owner executed `./scripts/Verify-AITools.ps1 -AllowApiCharges -TargetDeviceId pc-one`. Exact sanitized owner-supplied evidence:

```text
AI TOOL: conversationId=556c5c42-cd50-4bfa-9131-767ff3fd67e0 tool=list_connected_devices invocationId=15c17437-47fb-4e18-aa38-45e7d36f7ddb taskId=none status=Completed code=DevicesListed elapsedMs=7160 finalRoundInputTokens=380 finalRoundOutputTokens=12 finalRoundTotalTokens=392
AI TOOL: conversationId=556c5c42-cd50-4bfa-9131-767ff3fd67e0 tool=system_ping invocationId=a009a567-b935-4793-a9d1-565bdb9359e2 taskId=a4119e50-e8c1-4f0a-a628-ec211c669e48 status=Completed code=PongVerified elapsedMs=5464 finalRoundInputTokens=511 finalRoundOutputTokens=13 finalRoundTotalTokens=524
AI TOOLS VERIFIED: conversationId=556c5c42-cd50-4bfa-9131-767ff3fd67e0 discovery=True correlatedPong=True
```

Successful tools2/2; mean observed operation duration6312 ms; final-round input891/output25/total916 tokens. These totals cover final rounds only, not complete provider consumption. Actual correlated SignalR ping verified by owner script. This is owner evidence, not agent live execution; it proves neither persistent memory nor Codex isolation. Historical pending-AI-tool checkpoints below are superseded by this run; live Codex verification remains pending.

## Official contract checked 2026-12-21

Selected wire types retain the existing v1beta generateContent REST adapter. This does not migrate to Interactions. Official references checked before implementation: [GenerateContent](https://aistudio.google.com/api-reference/generate-content/generate-content), [function declarations/content types](https://aistudio.google.com/api-reference/caching), [function-calling guide](https://aistudio.google.com/docs/function-calling), [thinking/signatures](https://aistudio.google.com/docs/thinking). The current ai.google.dev redirects point to AI Studio; some guides now describe Interactions, so GenerateContent reference types determine this adapter.

Request tools[].functionDeclarations[] has name, description and parametersJsonSchema (closed object: type, properties, required, additionalProperties:false). Only independently authorized definitions are included. toolConfig.functionCallingConfig.mode is AUTO. System instructions remain separate; visible contents use user/model roles. No prose parsing occurs.

Response candidates[0].content.parts[].functionCall contains name, optional object args (defaults{} for discovery), optional opaque id. Require exactly one complete STOP call per round. Reject parallel batches atomically, duplicate/unknown call properties, malformed/oversized fields, thought-marked calls, mixed text/functionCall in one part and unsupported parts. MAX_TOKENS partial calls cannot execute. Functions without opted-in tool context remain blocked.

Continuation appends original model parts, then user-role functionResponse{name,id?,response}. The response is a validated typed object with status/code/invocationId/taskId/targetDeviceId/devices/ping. Provider id is echoed internally only. Existing one-shot and text-only conversations omit tools entirely.

## Opaque state and bounded loop

ProviderFunctionTurn privately clones original JSON parts, retaining signatures and their exact placement, including signed thought parts required for continuation. These values are opaque; they are never decoded or interpreted. There is no public data accessor; internal Functions/FunctionTurn are JsonIgnore and diagnostic ToString is fixed. Raw content lives only in an ephemeral logical request. Thought text/signatures never enter HTTP, visible history, later conversation context, logs or audit. Only final non-thought text is committed. Numeric thought-token accounting remains available. Unflagged model text remains untrusted.

Bounds: provider body1 MiB; returned internal parts32/65536 UTF-8 bytes; signature16384 characters; call name1–128 ASCII alphanumeric/underscore/hyphen; optional id1–256 characters; arguments4096 characters; at most3 exchanges and65536 bytes of combined continuation parts/results. Existing prompt/output/history limits remain.

```mermaid
sequenceDiagram
    actor Owner
    participant API as Owner API
    participant Brain as ConversationService and orchestrator
    participant Gemini as ProviderManager and Gemini
    participant Tools as Registry policy coordinator
    participant Cloud as CloudToolExecutor and TaskCoordinator
    participant Agent as Authenticated Agent
    Owner->>API: Message with enableTools true
    API->>Brain: Claims and store-authorized session
    Brain->>Gemini: Bounded roles system instructions authorized declarations
    Gemini-->>Brain: Single functionCall plus opaque model parts
    Brain->>Tools: Validate name arguments privilege expiry and cache
    alt Discovery
        Tools->>Cloud: Typed list request
        Cloud-->>Tools: Connected IDs and flags only
    else Ping
        Tools->>Cloud: Typed registered target
        Cloud->>Agent: SignalR system.ping with server task ID
        Agent-->>Cloud: Acknowledge and correlated pong
        Cloud->>Cloud: Verify identity assignment expiry state and result
        Cloud-->>Tools: Typed receipt or safe non-success
    end
    Tools-->>Brain: Validated result and authoritative evidence
    Brain->>Gemini: Same provider original model parts and functionResponse
    Gemini-->>Brain: Final visible text
    Brain->>Brain: Commit complete visible pair and sanitized metadata
    Brain-->>Owner: Untrusted text plus actual evidence
```

Defaults:3 distinct executions,4 model rounds,20-second whole operation,5-second tools; conversation/provider/caller budgets may shorten these. Last round cannot dispatch because no round remains for its result. A known invalid argument/offline/failure response can be explained by the model. Unknown/unauthorized/conflicting/excessive calls terminate safely.

## Retry, provider policy and usage

Before the first function turn, existing explicit caller/target availability-failover gates may apply. Thereafter the provider is pinned: opaque continuation and tool results never silently move to another project. Only existing availability retries can retry a model round. Tool execution remains outside the model retry loop; no tool replay occurs on provider failure, cancellation or ambiguous HTTP outcomes. Upstream quota/billing/policy restrictions retain the singleton manager-wide hold; no key/project rotation.

A valid function reply counts as a successful model round for health/usage, not as tool execution success. Usage tracks all physical attempts, input/output/thought/cache tokens and known/unknown estimated costs. generation.attempts aggregates attempts; modelRounds counts logical requests; generation.usage describes the final round, not total-turn usage. GET /api/providers/usage supplies process-lifetime totals.

Model failure after a completed tool retains safe execution evidence in the failed outcome; no partial visible pair is stored. Cancellation may leave uncertain work with task correlation; inspect it before any deliberate new message. No durable transcript, recovery, exactly-once HTTP semantics or persistent memory is promised.

Tests: FunctionProtocolTests checks parsing, internal signature isolation, partial/injected response rejection, pinning and cancellation. AIToolIntegrationTests covers fake Gemini→real Cloud→real WebSocket Agent, duplicates, offline/limits, quota holds, failure after execution and cancellation. These tests cannot contact Gemini or read real secrets. [Verify-AITools.ps1](../scripts/Verify-AITools.ps1) requires owner execution and charge acknowledgment; live AI-tool verification remains pending.
