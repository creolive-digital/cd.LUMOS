# Conversation engine — Task 02.02

## Task 02.03 extension — explicit read-only tools

The owner conversation evidence below verifies the earlier text-only engine. This extension preserves text-only behavior by default: ConversationMessageRequest adds EnableTools=false. With true, Cloud derives ConversationCaller from verified claims and the store checks the session owner before the bounded function loop. Plain SendAsync(ownerId,...) cannot assert tool privilege.

Message/turn outputs add executions[] and modelRounds. Assistant history stores only final visible text and at most four safe execution records; nested arrays are defensively copied and validated on commit. Prior tool arguments/results/opaque signatures are not replayed in later visible history. A failed model round after an executed tool returns its actual metadata without committing a partial user/assistant pair. Cancellation may return uncertain work and reserved task ID; do not resubmit blindly.

The default configured identity remains LUMOS/Anuradha with Sinhala/English/mixed-language support; capability instructions now condition PC access on explicitly supplied authorized read-only functions. No automatic local-data collection occurs. See FUNCTION_CALLING for full sequence, AI_TOOL_REGISTRY for config/wire examples and TOOL_SECURITY for authorization/state diagrams.245 automated cases pass; owner live AI-tool verification remains pending. All sessions and tool state remain volatile. Earlier no-function-calling statements below are historical where superseded.

## Owner live conversation verification — 2026-12-21, approximately10:55 local

Owner executed `./scripts/Verify-Conversation.ps1 -AllowApiCharges`. Exact sanitized evidence supplied by the owner:

```text
CONVERSATION: id=96736fcf-2f63-4f67-b44b-985d3728ccc0 turn=1 status=Succeeded elapsedMs=1152 inputTokens=113 outputTokens=26 totalTokens=139
CONVERSATION: id=96736fcf-2f63-4f67-b44b-985d3728ccc0 turn=2 status=Succeeded elapsedMs=818 inputTokens=156 outputTokens=11 totalTokens=167
MULTI-TURN VERIFIED: id=96736fcf-2f63-4f67-b44b-985d3728ccc0 turns=2 visibleMessages=4 codeWordCorrelated=True
```

Successful turns2/2; mean observed latency985 ms;269 input/37 output/306 total tokens. This verifies visible multi-turn context/history and code-word correlation for that run only. It does not establish persistent memory, long-term performance, tool execution or future availability. No live request was executed by the implementation agent. Earlier conversation-live-pending checkpoints below are superseded by this owner evidence; live AI-tool verification remains pending.


Owner authorization2026-12-21. Baseline restore succeeded; six-project build0 warnings/errors (4.74 s),121 tests passed (11 s). Final implementation build0 warnings/errors (6.28 s);184 tests passed (10 s). No live generation was executed by the implementation agent. One-shot/smoke and SignalR behavior are preserved. This task supersedes Task02.01's standalone-only boundary for Cloud→Brain integration; no tools, PC data collection, voice, Codex, database, mobile or deployment.

## Contract established before implementation

All routes require the existing Owner policy and derive ownership from authenticated NameIdentifier. Device role receives403; missing/invalid auth401. No client-supplied owner/role/system instructions. UUID session IDs; malformed/unknown/foreign/expired IDs return404 (empty GUID400). Responses and errors are typed; no raw exception/body diagnostics. User text and model answers remain untrusted data.

| Method / route | Input | Intended result |
|---|---|---|
| POST /api/conversations | Empty JSON object |201 / Location / new empty session |
| GET /api/conversations | None |200 / bounded metadata list |
| GET /api/conversations/{id:guid} | Session UUID |200 / bounded history |
| POST /api/conversations/{id:guid}/messages | text, maxOutputTokens(default256), authorizeTransientFailover(defaultfalse) |200 / committed turn and safe generation metadata |
| DELETE /api/conversations/{id:guid} | Session UUID |200 / safe deleted outcome |
| GET /api/providers/health | None |200 / configured state and sanitized health |
| GET /api/providers/usage | None |200 / reported per-provider usage/nullable estimates |

Invalid input400; session capacity503; session queue full429; unavailable configuration/credential503; provider failure502 or policy/rate503; deadline504; caller cancellation499 when writable. Failed/cancelled generations do not append partial turns. Deletion/session expiry is rechecked before committing. No HTTP POST idempotency guarantee or automatic conversation replay.

Implemented policies: fixed absolute TTL60 minutes, capacity64,20 retained messages in complete user/assistant pairs, bounded per-session pending operations4, per-message4000 user/8192 assistant characters, context24000 characters and30-second operation deadline. Configurable within hard limits. Per-session semaphore protects turns; a small registry lock protects capacity/ownership/membership. Busy/expired in-flight entries retain their capacity slot until operations exit. A singleton provider manager preserves quota/circuit/cooldown/accounting across requests. Missing/invalid optional provider configuration disables generation without breaking SignalR.

Context is structured Gemini contents with user/model roles plus a separate systemInstruction. Trim oldest complete pairs to meet history/context bounds. Personality defaults LUMOS / Anuradha, Sinhala/English/mixed-language support, no claims about unavailable tools or unverified execution. All are nonsecret owner-configurable. Drop flagged thought parts and all thought signatures from assistant text/history. No local PC data is collected or sent automatically; only explicit submitted conversation text and configured system instructions are sent.

Live conversation smoke is opt-in with explicit possible-charge acknowledgment, at most two message POSTs, bounded output/time and sanitized evidence. It has not been run by the agent. Automated tests use synthetic stores and fake provider HTTP only. All state/history is lost on application restart.

## Configuration and wire data

`config/conversation.json` is nonsecret, copied to the Cloud output by its project file. It is read once at startup. Unknown JSON fields are rejected; file size is limited to 64 KiB. Missing/invalid optional setup reports Unconfigured/InvalidConfiguration and leaves existing authenticated connectivity operational. A missing provider file with valid conversation settings uses configured session/personality limits but disables generation; an invalid conversation file uses safe defaults and disables generation.

| Section / property | Default | Validation / meaning |
|---|---|---|
| conversation.MaxSessions | 64 | 1–256 globally retained registry entries, across owners; active expired entries still count |
| conversation.MaxHistoryMessages | 20 | Even 2–40, complete visible user/assistant pairs |
| conversation.MaxMessageCharacters | 4000 | 1–8192 .NET UTF-16 characters per submitted text |
| conversation.MaxAssistantCharacters | 8192 | 1–8192; oversized/empty/NUL answer fails without commit, never silently truncated |
| conversation.MaxContextCharacters | 24000 | 1024–32768; system plus included message characters; must fit system plus maximum user text |
| conversation.SessionLifetimeMinutes | 60 | 1–1440, absolute UTC lifetime from creation, no sliding refresh |
| conversation.RequestTimeoutMilliseconds | 30000 | 100–120000, whole service operation including queue/context/provider work |
| conversation.MaxPendingPerSession | 4 | 1–16 active plus waiting read/update/delete operations |
| personality.Name | LUMOS | 1–64 nonblank single-line characters, no controls |
| personality.OwnerDisplayName | Anuradha | Same label bounds; display preference, never authentication identity |
| personality.SystemInstructions | Checked-in text | 1–6000 nonblank characters, no NUL; Sinhala/English/mixed language, useful software/productivity support, no claims about unavailable tools/unverified execution |

The builder prefixes configured instructions with the name/display preference. Total system instruction is also bounded by the provider's 8192-character hard limit. Structured requests contain at most 41 messages, alternate user/assistant and end in user; each text is at most 8192 characters and total system/messages at most 32768. Context is a defensive read-only copy before asynchronous provider work. Stored history is retained independently; context may omit older complete pairs earlier to meet its character budget. Characters are resource controls, not token estimates.

Additional startup settings, Process scope only: LUMOS_GEMINI_CONFIG (default output/config/gemini.providers.json), LUMOS_CONVERSATION_CONFIG (default output/config/conversation.json). These are trusted nonsecret file paths, not API keys. Existing owner/device/port configuration is unchanged. No reload/reset endpoint exists. Existing provider JSON/model/reference/rate/retry/cost properties remain as documented in GEMINI_INTEGRATION.

| DTO | Exact fields / semantics |
|---|---|
| CreateConversationRequest | Empty object {}; unknown members, null or malformed body rejected400 |
| ConversationMessageRequest | text:string required/nonblank/no NUL; maxOutputTokens:int default256,1–1024; authorizeTransientFailover:bool defaultfalse; unknown members rejected |
| ConversationMessage | messageId:UUID; role:User/Assistant; content:bounded untrusted text; createdAtUtc:server UTC |
| ConversationSession | conversationId:UUID; createdAtUtc; expiresAtUtc; messages:read-only complete pairs; no owner token/ID field |
| ConversationSummary | conversationId; createdAtUtc; expiresAtUtc; messageCount; no content |
| ConversationListResponse | conversations:summary array, bounded by registry capacity |
| ConversationOutcome | status:allowlisted string; session:successful history or null; generation:sanitized final-attempt metadata or null. generation.text is empty; answer already lives in history |
| GenerationResult metadata | providerId (configured safe name or null), status (safe string), text (empty here), usage (available numeric counts), attempts; no prompt/raw error/header/key/signature |
| ProviderHealthResponse | configurationStatus:Unconfigured/Configured/InvalidConfiguration; providers:[providerId,health,circuit,cooldownUntilUtc,consecutiveTransientFailures] |
| ProviderUsageResponse | configurationStatus; providers:[providerId,usage]; usage fields/formula/unknown semantics remain API_USAGE_TRACKING |

Successful create returns201 with Location /api/conversations/{id}. Read/list/message/delete success is200; delete returns a Succeeded outcome with no session. Invalid input/empty UUID400; bad UUID syntax has no route404; unknown/foreign/expired404; queue full429; capacity/config/missing or rejected credential/usage hold/local rate/cooldown503; service/provider deadline504; other provider failure502. Cancellation is499 when a response can still be written; disconnected clients normally observe their own cancellation. Invalid binding may have an empty body, never raw request diagnostics. Health/usage snapshot waits are separately bounded to5 seconds and return503 Busy on timeout. No new listener; HTTP remains IPv4 loopback only. Conversation request bodies cap64 KiB; existing task/hub caps remain8192 bytes.

## Call flow and concurrency

```mermaid
sequenceDiagram
    participant O as Authenticated owner
    participant C as Cloud API
    participant S as ConversationService
    participant R as InMemoryConversationStore
    participant P as Singleton ProviderManager
    participant G as Gemini transport
    O->>C: POST conversations / {}
    C->>S: Create(claim-derived owner)
    S->>R: Allocate bounded UUID session
    R-->>O: 201 / empty visible history
    O->>C: POST id/messages / text
    C->>S: SendAsync(owner,id,request,abort)
    S->>R: Reserve bounded operation / await session gate
    R->>R: Check owner, membership and absolute expiry
    R->>S: Current immutable snapshot
    S->>S: Build separate system + user/model context
    S->>P: GenerateAsync(structured request,linked deadline)
    P->>P: Existing quota/circuit/rate/credential policies
    P->>G: One attempt / fixed HTTPS / opaque key header
    G-->>P: Safe status + visible text only + usage
    P-->>S: Final result / persistent local accounting
    alt Usable visible result and current session
        S->>R: Proposed complete user/assistant pair
        R->>R: Recheck cancellation/expiry/membership / atomic commit
        R-->>C: Successful bounded snapshot + metadata
        C-->>O: 200 / no thought text or raw diagnostics
    else Failure, cancellation or expiry
        R-->>C: Safe outcome / history unchanged
        C-->>O: Typed rejection
    end
    Note over R: Release session gate and pending slot in finally
```

```mermaid
stateDiagram-v2
    [*] --> Active: Owner create within capacity
    Active --> Waiting: Read, send or delete / reserve pending slot
    Waiting --> Active: Cancelled, failed or rejected / no turn commit
    Waiting --> Active: Successful visible turn / atomic bounded commit
    Waiting --> Deleted: Authorized delete after gate acquisition
    Active --> Expired: Absolute UTC TTL
    Waiting --> Expired: TTL during wait or generation / no late commit
    Expired --> [*]: Purge when no active or waiting operation
    Deleted --> [*]
```

Registry membership/counters are guarded by a short synchronous lock. Per-session SemaphoreSlim serializes complete operations; provider I/O occurs outside the registry lock. Concurrent accepted sends observe the previously committed turn when they acquire the gate; scheduling order is not promised as FIFO. Full queues fail promptly instead of accumulating unbounded waiters. Expiry is checked lazily at access/list/create/commit; expired in-use entries remain pinned against capacity bypass until all operations exit. No gate is disposed while waiters can use it.

Read/delete use the same session gate. Delete can wait, return Busy or time out; a completed delete prevents any later operation on that entry from committing. Cancellation of a waiter returns its slot. Create/list are bounded synchronous memory operations with no external I/O. Conversation requests have a whole-operation budget; the existing provider manager adds its own bounded budget and may finish earlier. Cancellation prevents a new commit after the final cancellation check, but cannot retract a commit already completed or remote charged work.

The manager intentionally serializes generations globally to preserve its established accounting/resilience design, so different conversations may wait for provider capacity within their deadlines. It is registered once per Cloud process, not once per conversation/request. Monitor endpoints read its existing snapshots and never trigger probes. Missing keys are discovered only when an authorized message needs a provider.

## Verification and limitations

Actual final verification: build0 warnings/errors;184 tests passed,0 failed/skipped (121 baseline plus63 new cases). Real authenticated Kestrel conversation HTTP runs against synthetic Gemini stores/HTTP handlers; existing SignalR tests and separate processes are real local transport. Mocked success proves our request/response/state logic against fixtures, not live model compatibility. Seven saved new noauth requests extend the existing local Postman collection: all10 collection assertions passed with no generation. Script was parsed without execution.

The first181-case full run passed180/failed1: existing reconnect replay returned503. A targeted retry passed; the test now additionally waits for the new Cloud registry, rather than trusting a possibly queued registration event. Initial503's precise application code was not captured, so its cause is not asserted as proven. Safe-code failure diagnostics were added without weakening assertions or changing Agent/ping production code. Subsequent181-case and final184-case suites passed. Intermediate failure evidence remains in DEV_LOG/TRX.

No live conversation run occurred. Owner provider smoke at09:50 is separate successful evidence and does not verify live multi-turn/personality/language quality. Opt-in Verify-Conversation.ps1 submits at most two harmless128-token turns, verifies code-word correlation/history and deletes its own temporary session. It prints only safe ID/status/latency/available usage. Per-request failoverfalse plus existing maximum3 attempts/provider bounds it to6 physical generations; every owner invocation may incur charges. Whole run270 seconds plus5-second cleanup. See RUNBOOK; normal tests/CI must not run it.

Sessions/history, usage, circuit/cooldown and policy hold disappear on application restart. No database, durable replay/idempotency, billing reconciliation/hard spend cap, streaming/voice/tool execution, Codex, mobile or deployment. Authentication supports one configured owner; display names are not identities. A POST can commit and its response be lost; callers must inspect history and not blindly replay. Deleting a session does not delete upstream provider records/charges. Stored text is ordinary managed memory, not encrypted storage or guaranteed erasure. Do not put secrets/private PC data into messages or system instructions. Active-key echo redaction is not a universal detector for arbitrary secrets. Prompt/personality rules guide model behavior but are not an authorization boundary or proof that arbitrary unflagged model text is truthful/free of reasoning.
