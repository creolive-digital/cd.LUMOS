# Code reference — Phase 02 / Task 01

Task02.02 supersedes this historical standalone checkpoint where noted: Cloud now references Brain, GenerationRequest gains optional structured Context, provider enums have string JSON converters, adapter excludes thought parts and recognizes typed invalid-key reasons, and CloudApplication.Build has an optional BrainRuntime parameter. Full exact current entries are [CODE_REFERENCE_TASK_0202.md](CODE_REFERENCE_TASK_0202.md). Owner provider smoke passed2026-12-21; live conversation verification remains pending. All existing one-shot/provider tests remain active.


Implementation date2026-12-20; owner-authorized GitHub publication2026-12-21. Namespace `Lumos.Brain`, C#14/net10.0. All public production declarations have XML documentation; constructor/parameter/default/property details below complement it. Paths are repository-relative. No new NuGet dependency. Library operations use no Cloud/Agent task API, conversation orchestration or executable instructions.

## Entry conventions / shared contracts

Each signature below is exact except namespace qualification/line wrapping. Its row plus its class profile defines purpose/concept, input/output, dependencies/call flow, validation, side effects/security, exceptions/cancellation/deadline, example/tests and limitations. Implicit parameterless constructors for configuration/clock/test classes only initialize defaults; no I/O/credential access. Record constructors/property accessors and generated equality/copy members only assign/compare values; they are not validation or identity boundaries. Required/init properties cannot be changed through ordinary setters after construction, though arrays are copied by the manager/resolver. Source XML describes every explicit public property/enum value/parameter.

All metadata IDs/models/references are validated nonsecret values. No method logs a key, raw response/error/request, prompt or model output. Records carrying prompts/output override ToString to omit content. SecretValue has no public raw-value accessor. All application error messages are fixed; transport/store failures are sanitized. Low-level transport requires a bounded caller token; ProviderManager supplies it. Cancellation/deadline from GenerateAsync is a typed result; file/store/snapshot APIs may propagate OperationCanceledException. Normal tests inject synthetic dependencies only.

## Configuration — `src/Lumos.Brain/ProviderConfiguration.cs`

`public sealed record ProviderSettings`: nonsecret configuration DTO; public required init string Id/CredentialReference/Model; public init int Priority=0, RequestsPerMinute=10; bool AllowTransientFailoverTarget=false; nullable decimal InputUsdPerMillion/CachedInputUsdPerMillion/OutputUsdPerMillion=null. Exact bounds/meaning for every property are in GEMINI_INTEGRATION's configuration table. No secret-value, endpoint URL or executable field exists. DTO creation does not read environment or validate; ProviderConfiguration.Validate consumes it. Example: the three mappings in config/gemini.providers.json. Tests: DefaultConfigurationHasOwnerMappingsWithoutReadingKeys, UnsafeConfigurationIsRejected and provider selection/accounting cases.

`public sealed record ProviderConfiguration`: public required init ProviderSettings[] Providers; int RequestTimeoutMilliseconds=30000, MaxAttemptsPerProvider=2, BaseBackoffMilliseconds=250, MaxBackoffMilliseconds=5000, CircuitFailureThreshold=3, CircuitOpenMilliseconds=30000. Bounds/defaults and dependencies are fully defined in GEMINI_INTEGRATION. Manager copies the collection; owner console loads nonsecret JSON. No secret resolution or network on construction/validation.

| Exact signature | Purpose / input→output / flow | Errors, effects, security, timeout / tests |
|---|---|---|
| `public static async Task<ProviderConfiguration> LoadAsync(string path, CancellationToken cancellationToken)` | Open owner-selected local JSON, limit64 KiB, deserialize case-insensitive names with unmapped properties disallowed, Validate, return config | Cancellable file I/O; JSON/I/O/access/argument/not-supported errors become generic InvalidOperationException without values/inner errors; cancellation propagates. Path is trusted local input, no remote endpoint. DefaultConfigurationHasOwnerMappingsWithoutReadingKeys; RUNBOOK |
| `public void Validate()` | Check1–16 nonnull providers, unique IDs/priorities/references, identifier/model/rate/price/timing bounds | Pure; generic InvalidOperationException, no values. UnsafeConfigurationIsRejected; call before creating manager/resolver/live helper |
| `internal static bool SafeName(string? value)` | Check `gemini-` lowercase diagnostic name,8–64 chars | Null/invalid false; no I/O. Prevents accidental arbitrary/credential-shaped diagnostics; config tests |
| `internal static bool SafeReference(string? value)` | Uppercase logical name,1–128, first uppercase/underscore, remaining uppercase/digits/underscore | False for paths, values, unknown syntax; used by config and environment resolver; lookup tests |
| `private static bool SafeModel(string? value)` | `gemini-` prefix, bounded ASCII letters/digits/._-, no URL syntax | Pure boolean; config/model URI injection tests; actual model access remains owner-unverified |
| `private static bool SafePrice(decimal? value)` | Null or0–1000000 | Pure boolean; estimate is USD, not a bill/spend cap; price tests |

## Credentials — `src/Lumos.Brain/Credentials.cs`

`public sealed class SecretValue : IDisposable` is an opaque request-scoped credential lease. Private managed string only; never serialize/debug-dump it. No secure memory-erasure promise. Dependencies: .NET headers/string/Interlocked. Header attachment/redaction are internal, no token/property export. Example: store returns lease, manager `using` scopes it, adapter attaches header; constructor/ToString/error/echo tests use synthetic values.

| Exact signature | Purpose / inputs→outputs / effects | Validation/errors/cancellation / tests / limitations |
|---|---|---|
| `public SecretValue(string value)` | Store-provided value→opaque lease | Reject whitespace/empty, >4096 or non-visible ASCII with fixed ArgumentException, no value echoed. No I/O/async. Synthetic precedence/malformed tests |
| `internal void Attach(HttpRequestMessage request)` | Add x-goog-api-key from active lease | Header only, no URL; expired lease throws fixed InvalidOperationException; request must be trusted adapter-owned. HeaderAndPayloadAreCorrectWithOneAttempt |
| `internal string Redact(string text)` | Replace exact active-key echoes with [REDACTED]; disposed lease returns fixed redaction | Bounded returned text; no logging; not a universal arbitrary-secret detector. SecretEchoAndDiagnosticsAreRedacted |
| `public override string ToString()` | Fixed [REDACTED] | No value or metadata disclosure; tests above |
| `public void Dispose()` | Interlocked.Exchange clears reference, repeated disposal safe | Synchronous/no external effect; managed memory may still contain old strings; disposal does not retract upstream work |

`public interface ISecretStore`: `ValueTask<SecretValue?> ResolveAsync(string reference, CancellationToken cancellationToken)`. Input is a validated logical reference, not a credential. Output opaque lease/null; async cancellation contract supports future vault I/O. Implementations must not log values or place raw diagnostics in exceptions. Actual environment implementation below; production vault adapter is an integration seam only, not implemented/verified.

`public sealed class EnvironmentSecretStore : ISecretStore`: private explicit reader delegate and bool User-scope permission; no mutation, cache, rotation or constructor lookup. Tests never use the real factory; fake delegate simulates both scopes on any OS.

| Exact signature | Purpose / call flow / errors / example and tests |
|---|---|
| `public EnvironmentSecretStore(Func<string, EnvironmentVariableTarget, string?> read, bool allowUserScope)` | Store trusted reader and explicit fallback permission; null reader ArgumentNullException; no lookup. CredentialPrecedenceIsExplicit injects fake values |
| `public static EnvironmentSecretStore Create(bool allowWindowsUserScope = false)` | Capture Environment.GetEnvironmentVariable without reading; default Process-only, opt-in User only on Windows. Only guarded owner console invokes real factory; no normal test does |
| `public ValueTask<SecretValue?> ResolveAsync(string reference, CancellationToken cancellationToken)` | Check token/reference, read Process, fallback to User only when Process empty/missing and allowed; recheck cancellation, construct lease/null | Synchronous environment/registry read cannot be interrupted mid-call but checks before/after; cancellation propagates. Other errors/malformed nonempty override fail closed to null; no raw error. No value writes. CredentialPrecedenceIsExplicit/CredentialMappingIsLazyRestrictedAndSanitized |

`public sealed class ProviderCredentialResolver`: immutable copied provider→logical-reference dictionary plus injected ISecretStore. No constructor lookup. Only configured providers can select a reference; arbitrary IDs cannot read arbitrary environment names. Example: ProviderManager selected provider then ResolveAsync; future vault uses same logical mapping.

- `public ProviderCredentialResolver(ProviderConfiguration configuration, ISecretStore store)`: Validate, copy ID/reference dictionary; null store ArgumentNullException; invalid config generic InvalidOperationException; no I/O. Configuration should be the same snapshot used to construct Manager.
- `public async ValueTask<SecretValue?> ResolveAsync(string providerId, CancellationToken cancellationToken)`: check cancellation, unknown ID→null without store call; await mapped reference; caller cancellation propagates, arbitrary store exception→null. No secret diagnostics/retry. Mapping/laziness/store-error tests and both failover gates verify correct provider-specific reference order.

## Data / interfaces — `src/Lumos.Brain/GenerationModels.cs`

DTOs are immutable records, no I/O/validation themselves. Prompt/output are untrusted, never executed/logged automatically. Nullable usage is unknown, not zero. Public enum values are documented in source; they are safe application codes, not raw Google messages. No HTTP API serializes these DTOs yet.

| Exact public type/signature | Fields / purpose / security / related tests |
|---|---|
| `enum GenerationStatus` | Succeeded, InvalidRequest, MissingCredential, AuthenticationFailed, UsageRestricted, PolicyHold, ServiceUnavailable, TransportFailure, InvalidResponse, ContentBlocked, LocalRateLimited, CoolingDown, Cancelled, DeadlineExceeded, OutputLimited; declaration order starts0; all outcome classification tests |
| `enum ProviderHealth` | Unknown, Healthy, Degraded, CredentialUnavailable, Restricted, RateLimited; observed local state, not live health assertion |
| `enum CircuitState` | Closed, Open, HalfOpen; local serialized availability circuit, not provider policy state |
| `sealed record GenerationRequest(string Prompt, int MaxOutputTokens = 128, bool AuthorizeTransientFailover = false)` | Bounded one-shot request; no history/tools/executable arguments; validation before key lookup. RequestValidationPrecedesSecrets |
| `public override string GenerationRequest.ToString()` | Fixed redacted request label; SecretEchoAndDiagnosticsAreRedacted |
| `sealed record TokenUsage(long? InputTokens = null, long? OutputTokens = null, long? TotalTokens = null, long CachedInputTokens = 0, long ThoughtTokens = 0)` | Available usage counts; no estimated tokenization. MissingUsageIsNotInvented/MalformedResponsesFailSafely |
| `sealed record ProviderReply(GenerationStatus Status, string Text, TokenUsage Usage, TimeSpan? RetryAfter = null)` | Single attempt result; Text is untrusted and empty on failure; internal typed metadata |
| `public override string ProviderReply.ToString()` | Status only; omits Text; error/redaction tests |
| `sealed record GenerationResult(string? ProviderId, GenerationStatus Status, string Text, TokenUsage Usage, int Attempts)` | Logical operation final attempt plus attempt count; aggregate usage separate; no raw exceptions |
| `public override string GenerationResult.ToString()` | Validated provider/status/attempts only, no text; redaction test |
| `sealed record ProviderUsage(long Attempts, long Successes, long Failures, long ResponsesWithUsage, long KnownInputTokens, long KnownOutputTokens, long KnownThoughtTokens, long KnownCachedTokens, long KnownTotalTokens, decimal? EstimatedCostUsd)` | Per-provider cumulative known sums/unknown cost; API_USAGE_TRACKING defines every field and formula; cost/accounting tests |
| `sealed record ProviderSnapshot(string ProviderId, ProviderHealth Health, CircuitState Circuit, DateTimeOffset? CooldownUntilUtc, int ConsecutiveTransientFailures, ProviderUsage Usage)` | Safe local observed metadata only; no secret/ref/prompt/output; circuit/rate/health tests |
| `interface IProviderTransport` | `Task<ProviderReply> GenerateAsync(ProviderSettings provider, SecretValue secret, GenerationRequest request, CancellationToken cancellationToken)`; exactly one attempt, no hidden retries/failover; trusted adapter/custom implementation must validate/return sane metadata and honor token; mocked in unit tests |
| `interface IResilienceClock` | `DateTimeOffset UtcNow { get; }`, `double NextJitter()`, `Task DelayAsync(TimeSpan delay, CancellationToken cancellationToken)`; UTC, nonsecurity jitter[0,1), cancellable backoff; injected deterministic fake in policy tests |
| `sealed class SystemResilienceClock : IResilienceClock` | `public DateTimeOffset UtcNow => DateTimeOffset.UtcNow`, `public double NextJitter() => Random.Shared.NextDouble()`, `public Task DelayAsync(TimeSpan delay, CancellationToken cancellationToken) => Task.Delay(delay,cancellationToken)`; framework UTC/timer cancellation, no I/O/secrets; no random credentials generated here |

## REST adapter — `src/Lumos.Brain/GeminiTransport.cs`

`public sealed class GeminiTransport : IProviderTransport, IDisposable` owns an HttpClient/handler. The endpoint is fixed Google HTTPS; model is an escaped validated identifier. There is no configured alternate host or credential query parameter. Standard redirects/cookies disabled; injected custom handlers/transports are trusted code. No raw exception/body/request diagnostics returned. Exactly one SendAsync; retry policy belongs to Manager. Response body≤1 MiB/text≤65536 chars; request prompt1–8192/output1–1024/candidateCount1. Owner smoke sets128 output; no tools/history. API_SCHEMA described in GEMINI_INTEGRATION. Constructors make no request and do not resolve credentials.

| Exact signature | Purpose / call flow / outputs | Errors/cancellation/security / tests |
|---|---|---|
| `public GeminiTransport(HttpMessageHandler handler, TimeProvider? clock = null)` | Null-check, force redirects/cookies off for standard handlers, create owned HttpClient with caller-controlled cancellation, UTC clock | ArgumentNullException if handler null; caller transfers handler ownership. StandardHandlerDisablesRedirectsAndCookiesWithoutNetworkAccess; mocks cannot contact network |
| `public static GeminiTransport Create()` | Default safe HttpClientHandler; lazy owner-only production factory | No API call/key read; only guarded console invokes; never normal tests |
| `public async Task<ProviderReply> GenerateAsync(ProviderSettings provider, SecretValue secret, GenerationRequest request, CancellationToken cancellationToken)` | Validate bounded request/provider, create POST, Attach key header, JsonContent one user part and cap/candidateCount; SendAsync(ResponseHeadersRead,token); bounded read; parse safe status/usage/content; redact key echoes; dispose response/request/document | Caller cancellation propagates; other faults→TransportFailure with no diagnostics; invalid data→safe codes. No logging or retry. Prompt/output redacted in formatting, functionCall/safety refused. Header/payload/error/usage/oversize/echo/blocked/limit tests |
| `private static ProviderReply Reply(GenerationStatus status)` | Empty-text/unknown-usage safe result helper | No I/O, retry or credential access |
| `private static GenerationStatus Classify(HttpStatusCode code, JsonElement? root)` | Known restriction status/body codes override availability;401 auth;500/502/503/504 service availability; others invalid request | Never uses raw error.message; may not classify every Google semantic subcode; ErrorClassificationDoesNotExposeBody; no cross-project retry on restrictions |
| `private static TimeSpan? ParseRetryAfter(HttpResponseMessage response, DateTimeOffset now)` | Parse≤512-character header as nonnegative integer seconds or HTTP date relative to injected UTC; missing/malformed→null, past→zero, huge→TimeSpan.MaxValue | No raw header output; manager preserves minimum and saturates future timestamp; deterministic RetryAfterIsMetadataOnlyAtTransport |
| `private static async Task<string?> ReadBoundedAsync(HttpContent content, CancellationToken cancellationToken)` | Reject advertised body>1 MiB; async stream/read8192-byte chunks under token, cap cumulative bytes; decode UTF8 | Cancellation propagates through caller; oversized→null; no disk writes; OversizedResponseIsRejected |
| `private static long? Count(JsonElement value, string name)` | Optional numeric0..1e9 count, otherwise null | Pure; caller supplies object; no untrusted output/logging |
| `private static bool ValidUsage(JsonElement root)` | Missing usage allowed unknown; reject invalid types/counts, cached>input, total<input+candidate+thought when essential counts present | Pure; malformed metadata tests |
| `private static TokenUsage ReadUsage(JsonElement? root)` | Valid optional metadata→nullable essential counts plus optional zero cached/thought; invalid/missing→unknown | No estimates, secrets or I/O; missing/error accounting tests |
| `public void Dispose()` | Dispose owned client/handler | Does not persist payloads or guarantee remote cancellation/billing reversal |

## Accounting — `src/Lumos.Brain/UsageTracker.cs`

`internal sealed class UsageTracker` has private numeric counters, known-cost decimal and sticky unknown-cost flag only. It stores no text/credentials. Manager serializes all access. No persistence, price lookup or external bill reconciliation.

- `internal void Record(ProviderSettings provider, ProviderReply reply)`: increment attempt/success/failure; sum only available counts; essential-count completeness increments ResponsesWithUsage; configured decimal formula from API_USAGE_TRACKING. Any missing essential count/rate makes cumulative cost unknown for this instance. Failed/cancelled attempts may be charged and are not assumed free. Inputs must be safe validated transport output. Pure bounded arithmetic under Manager gate; no cancellation/timeout needed. PriorityAndCostAccountingArePerProvider/UnknownUsageOrPricesRemainUnknown/retry/deadline cases.
- `internal ProviderUsage Snapshot()`: return immutable known sums and nullable cost; cost null for zero attempts or any unknown-cost attempt. No mutation/I/O; per-provider snapshot tests.

## Manager — `src/Lumos.Brain/ProviderManager.cs`

`public sealed class ProviderManager`: owns copied config, ordered private State[], resolver/transport/clock dependencies and one SemaphoreSlim. A manager-wide policy-hold bool prevents further automatic calls after restrictions. No background health probe/queue, global/static usage, secret cache, persistence or distributed enforcement. Transport/store lifetimes owned by caller; manager state is managed memory. Examples: synthetic tests construct with fake store/handler; guarded smoke constructs with real lazy store/transport only after acknowledgment.

Private `sealed class State(ProviderSettings settings)` holds settings, UsageTracker, bounded timestamp queue, ProviderHealth, CircuitState, optional cooldown and failure count; no secrets/output. Defaults Unknown/Closed, zero counters/null cooldown. Queue bounded by local RequestsPerMinute≤1000; state count≤16.

| Exact signature | Purpose / call flow / input/output | Errors, validation, effects, cancellation and tests |
|---|---|---|
| `public ProviderManager(ProviderConfiguration configuration, ProviderCredentialResolver credentials, IProviderTransport transport, IResilienceClock? clock = null)` | Validate/copy config, sort priority, null-check dependencies, default system clock; no key lookup/API call | Generic config error/ArgumentNullException; same resolver/config snapshot expected. Priority/mapping/default-config tests |
| `public async Task<GenerationResult> GenerateAsync(GenerationRequest request, CancellationToken cancellationToken)` | Validate first; link whole-operation timeout; acquire gate; policy hold; start at primary; check cooldown/circuit/rate; resolve selected reference; one transport attempt; Record; success reset or safe failure handling; bounded availability retry/backoff or explicitly authorized target | No raw errors; expected cancellation→Cancelled/deadline→DeadlineExceeded. Uncertain network/timeout/auth/content/input/missing credential never automatically routes. Known restrictions set global hold. Cancellation of attempted call records unknown usage/failure. Rate queue/gate/time budget bounds; cannot retract server work. All infrastructure policy tests |
| `public async Task<IReadOnlyList<ProviderSnapshot>> GetSnapshotsAsync(CancellationToken cancellationToken)` | Await gate, return priority-ordered immutable snapshots, release in finally | Cancellation propagates while waiting; no key/HTTP call. Snapshot waits for current operation, so transient in-flight HalfOpen is internal rather than a live event stream; health/circuit/usage tests |
| `private static DateTimeOffset AddSafely(DateTimeOffset now, TimeSpan wait)` | Saturate future wait at DateTimeOffset.MaxValue instead of overflow/shortening | No I/O; long Retry-After preserves hold; RetryAfterBeyondDeadlineStopsWithoutAnotherAttempt |
| `private static GenerationResult Result(string? id, GenerationStatus status, int attempts)` | Empty-text/unknown-final-usage result helper | No raw details or effects; normal failure/validation/cancellation paths |

Circuit transition details, jitter formula, per-provider cooldown, explicit failover gates, rate restrictions and known limitations are in GEMINI_INTEGRATION. Defaults:30-second whole operation,≤3 attempts/provider, local cap10/minute, base250 ms/jitter≤25%/max5 s, threshold3/open30 s. Google quotas/billing are authoritative; never reset/reconfigure/switch projects to avoid them. No automatic quota hold reset is exposed; operator resolves upstream condition before deliberate reinitialization. Direct custom transports must honor cancellation; manager bounds its wait but cannot stop already accepted remote work.

## Owner diagnostic — `src/Lumos.Brain/ProviderSmokeVerifier.cs`

`public sealed record ProviderProbeResult(string ProviderId, GenerationStatus Status, long ElapsedMilliseconds, TokenUsage Usage)` contains only safe output metadata, no generated content/credentials/raw errors. Latency is whole-probe elapsed time including resolution, not isolated network RTT. Generated record formatting is safe because fields are validated names/enums/numeric usage.

`public sealed class ProviderSmokeVerifier`: injected ISecretStore/IProviderTransport, no constructor lookup or own transport lifetime. Independent diagnostics do not return one provider's answer as failover for another's restricted functional request.

- `public ProviderSmokeVerifier(ISecretStore store, IProviderTransport transport)`: null guards; no effects, no key lookup or request.
- `public async Task<IReadOnlyList<ProviderProbeResult>> VerifyAsync(ProviderConfiguration configuration, bool acknowledgeApiCharges, CancellationToken cancellationToken)`: false acknowledgment throws fixed InvalidOperationException before lookup; Validate; ordered providers, each in a fresh single-provider manager overriding MaxAttemptsPerProvider=1 and both failover flags false; fixed harmless prompt/128 cap; collect only safe outcomes/elapsed/usage. Caller cancellation stops remaining providers and may return a prefix. Each attempted provider has the configured deadline; custom dependencies must honor tokens. Tests SmokeRequiresExplicitChargeAcknowledgment/MockedSmokeProbesEachProviderAtMostOnce prove zero calls when unapproved and≤1 each even after quota/service failures. A bool guard is not a production identity/approval system; owner-only invocation is operational policy.

## Console/script/project/config entries

`tools/Lumos.GeminiVerify/Program.cs`: async top-level entry point; no hand-written public Program API. Inputs: exact `--allow-api-charges`, nonsecret config path, optional model identifier (2–3 args). Guard exits2 **before** loading config/creating real store/transport when absent. Load/copy optional model/validate; subscribe Ctrl+C cancellation; create explicit Windows User-fallback store and safe transport; call ProviderSmokeVerifier acknowledgment true; print only provider/status/elapsed/input/output/total/thought/cache counts; no Text. Exit0 all configured providers succeeded,1 any nonsuccess/incomplete,2 invalid invocation/config/runtime generic failure,3 cancelled. Exceptions never printed. No live execution occurred; no-opt-in refusal was actually run and returned expected2, script statically parsed only. See RUNBOOK for owner command/charge warning.

`scripts/Verify-GeminiProviders.ps1`: `[CmdletBinding()] param([switch] $AllowApiCharges, [string] $ConfigurationPath = (Join-Path $PSScriptRoot '../config/gemini.providers.json'), [string] $Model)`. No named functions. Before any execution it rejects missing explicit flag. Resolve Debug DLL path under tools, require prior build, invoke fixed dotnet executable with nonsecret CLI args; nonzero exit throws fixed sanitized status guidance. It never reads/modifies/copies key values, prints auth objects or runs in tests/CI automatically. Owner execution may incur up to one generation/provider (three by default),128 output tokens each, independently, no retries/failover. Cancellation through console Ctrl+C; per-provider configured deadlines. Script was parsed without executing; live validation pending. Repeated operator execution is another billable run, not an automatic retry.

`config/gemini.providers.json`: all configuration properties/defaults/bounds documented above/in GEMINI_INTEGRATION; references match owner mapping01/02/03, priorities10/20/30, modelgemini-3.5-flash-lite, target failoverfalse, ratesnull. No credential values or cloud project IDs extracted. Model availability/Google auth/quota/billing unverified until owner smoke. Changing config does not automatically reload existing managers.

Project settings: Brain and GeminiVerify use Microsoft.NET.Sdk, net10.0, LangVersion14.0, nullable/implicit usings enabled, GenerateDocumentationFile=true; verifier OutputType=Exe; Brain default library. Both have **no NuGet packages**. Solution adds `/src/` Brain and `/tools/` GeminiVerify. Reference graph: Brain→none; GeminiVerify→Brain; Tests adds Brain; existing Cloud/Agent→Contracts and Contracts→none unchanged. Six strict architecture cases verify exact edges. SDK/global.json pin unchanged10.0.404.

Changed `src/Lumos.Cloud/CloudApplication.cs`, same `internal static WebApplication Build(LocalCredentials credentials, int port = 5140, TimeProvider? clock = null, ILoggerProvider? logProvider = null)` signature: use CreateEmptyBuilder with explicit Production/root/empty args, in-memory settings, UseKestrel loopback, AddRouting and UseConsoleLifetime. No default environment-provider enumeration; prevents normal local tests ingesting unrelated Gemini variables. Existing role/auth/routes/body/handshake/loopback/logging behavior remains as Phase01 catalog; all prior cases plus fresh separate-process pong verify this refactor. No Gemini store/client registration in Cloud/Agent.

## Automated test/helper inventory

Paths `tests/Lumos.Tests/ProviderInfrastructureTests.cs`, `GeminiTransportTests.cs`, `ProviderTestDoubles.cs`. All tests use synthetic stores/keys/prompts and a handler with **no network implementation**, never the real environment/transport factory. Shared profile: pure assertions/fake task scheduling, no real secret lookup; known config file is read without values; fake clock advances instead of sleeping. Real deadline test uses cancellable infinite fake delay and≤5 s test waits/TCS. Failures raise xUnit exceptions; no actual credential text can appear because only synthetic inputs exist. XML summaries describe all public test methods. No new test package/mocking framework. Overall test command and output recorded in DEV_LOG.

`public sealed class ProviderInfrastructureTests` (implicit constructor no effects):

| Exact public test signature | Input fixtures / purpose / related implementation |
|---|---|
| `Task CredentialPrecedenceIsExplicit(string? process, string? user, bool allowUser, int reads, bool available)` | Five Process/User/missing/malformed scenarios; exact read target/count/redacted lease; fake delegate only |
| `Task CredentialMappingIsLazyRestrictedAndSanitized()` | Unknown ID/reference no lookup; mapped store error sanitized; no constructor lookup |
| `Task DefaultConfigurationHasOwnerMappingsWithoutReadingKeys()` | Load checked-in nonsecret JSON; verify IDs/references/disabled target flags only |
| `void UnsafeConfigurationIsRejected(string kind)` | Eleven invalid collection/uniqueness/name/reference/model/price/rate/deadline/attempt cases; generic exception |
| `Task PriorityAndCostAccountingArePerProvider()` | Reverse config order; primary selected twice; known totals/cost/health and untouched other providers |
| `Task UnknownUsageOrPricesRemainUnknown(bool missingUsage)` | Missing counts or prices→null cost, honest completeness |
| `Task TransientFailoverRequiresBothGates(bool caller, bool target, int expectedCalls)` | Four gate combinations; exact attempt/provider/reference order |
| `Task UsageRestrictionCreatesManagerWideHold()` | Known restriction stops initial routing and future requests even after fake time advances |
| `Task NoFailoverForUncertainOrNontransientFailures(GenerationStatus status)` | Auth/input/content/transport/invalid response→one attempt, no alternate project |
| `Task MissingCredentialStopsBeforeAnyAttempt()` | Null synthetic store→zero HTTP attempts, no fallback |
| `Task RetryAfterAndJitterAreHonored()` | Fake2 s server minimum then225 ms jittered retry; success3 attempts, unknown failed-attempt cost |
| `Task RetryAfterBeyondDeadlineStopsWithoutAnotherAttempt()` | Two-day wait cannot become another request inside30 s; cooldown retained |
| `Task CircuitOpensCoolsDownAndRecovers()` | Two service failures/open, premature refusal, eligible recovery probe closes |
| `Task LocalRateGateNeverRoutesAroundItsLimit()` | One/minute primary cap stops routing despite authorization; fake minute permits same provider again |
| `Task CancellationAndDeadlinesAreBounded(bool callerCancels)` | TCS synchronization plus cancellable fake infinite delay; caller/deadline safe outcomes and unknown usage |
| `Task RequestValidationPrecedesSecrets(string prompt, int tokens)` | Four invalid prompt/output fixtures→no lookup/network |
| `Task SmokeRequiresExplicitChargeAcknowledgment()` | False guard→no credential/transport call |
| `Task MockedSmokeProbesEachProviderAtMostOnce()` | Explicit synthetic diagnostic: restriction/service/success produce three statuses, exactly one call/reference each despite configured3 retries |

`public sealed class GeminiTransportTests` (implicit constructor no effects):

| Exact public test signature | Purpose / output / security contract |
|---|---|
| `void StandardHandlerDisablesRedirectsAndCookiesWithoutNetworkAccess()` | Construct/dispose handler only; verify no redirect/cookie context |
| `Task HeaderAndPayloadAreCorrectWithOneAttempt()` | Mock sees HTTPS fixed origin/path, no query, synthetic header only, cap128/candidate1/no tools; typed usage/text; one call |
| `Task ErrorClassificationDoesNotExposeBody(int httpStatus, string status, GenerationStatus expected)` | Ten HTTP/Google-code combinations; no raw key-echo error text and one attempt |
| `Task RetryAfterIsMetadataOnlyAtTransport(bool dateHeader)` | Injected ManualClock, exact60 s delta/date; no retry |
| `Task MissingUsageIsNotInvented()` | Valid text/no metadata→nullable counts |
| `Task MalformedResponsesFailSafely(string body)` | Eight JSON/shape/count/coherence failures→InvalidResponse/empty output |
| `Task BlockedOrToolOutputIsRejected(string body)` | Three safety/functionCall cases→ContentBlocked, no execution |
| `Task SecretEchoAndDiagnosticsAreRedacted()` | Synthetic key echo redacted; request/result/lease formatting omits sensitive text |
| `Task AuthenticationExceptionIsSanitized()` | Fake HttpRequestException containing synthetic key→safe TransportFailure |
| `Task OversizedResponseIsRejected()` | >1 MiB fake body refused |
| `Task OutputLimitDoesNotTriggerRetry()` | MAX_TOKENS without text→OutputLimited, one call |

Internal helpers in ProviderTestDoubles, all synthetic/test-only, ordinary implicit constructors unless shown:

- `static class ProviderTestData`: `static ProviderConfiguration Configuration(int count = 3, bool allowTargets = true)` creates fake IDs/references/model/hypothetical rates; `static ProviderReply Success()` returns safe synthetic text/known usage; `static ProviderReply Unavailable(TimeSpan? wait = null)` produces transient fake; `static ProviderManager Manager(ProviderConfiguration config, FakeProviderTransport transport, FakeResilienceClock? clock = null, SyntheticSecretStore? store = null)` composes only fake dependencies; `static string RepositoryRoot()` walks assembly ancestors for Lumos.slnx, throws DirectoryNotFoundException if checkout absent. No environment or external reads except repo metadata/config test.
- `sealed class SyntheticSecretStore : ISecretStore`: Calls/References trace logical references, Missing/Throw init switches; `public ValueTask<SecretValue?> ResolveAsync(string reference, CancellationToken cancellationToken)` checks cancellation and SYNTHETIC_KEY_ prefix, records safe reference, returns synthetic lease/null or synthetic error. Cannot fall back to real environment.
- `sealed class FakeResilienceClock : IResilienceClock`: UTC fixed2026-12-20, Delays list, Jitter init; `public DateTimeOffset UtcNow { get; }`, `public double NextJitter()`, `public Task DelayAsync(TimeSpan delay, CancellationToken cancellationToken)` records/advances synchronously after cancellation check; `internal void Advance(TimeSpan delta)` moves only fake time. No machine-clock change/real backoff sleep.
- `sealed class FakeProviderTransport : IProviderTransport`: queued Replies, safe Providers trace, optional cancellable async Behavior; `public Task<ProviderReply> GenerateAsync(ProviderSettings provider, SecretValue secret, GenerationRequest request, CancellationToken cancellationToken)` records provider and returns scripted/default fake reply, never attaches/reads a real value or uses network.
- `sealed class GeminiHttpStub(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond) : HttpMessageHandler`: trusted synthetic responder, Calls count; `protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)` only invokes fake delegate; `internal static HttpResponseMessage Json(string body, int status = 200)` builds synthetic UTF8 JSON response. Exception tests deliberately throw synthetic-only diagnostic strings.

Existing ProjectStructureTests method/logic preserved; added Brain/Verifier cases and expected Tests→Brain edge to maintain the strict six-project graph. Existing ManualClock/SignalR helper methods remain cataloged in CODE_REFERENCE_TASK_02; provider date tests reuse the fake clock without reading keys. All prior local protocol/auth/reconnect/cancellation tests remain active.

## Known limits and owner gate

No live Gemini call, credential/model validation or bill reconciliation was performed. Owner-reported nonempty references and121 passing offline/local tests are separate evidence. Environment is not an encrypted production vault; lease release is not guaranteed zeroing; rate/circuit/usage/hold state is volatile/single-process; generation can incur charges after client cancellation and has no idempotency guarantee. No hard spend cap, production vault, conversation/AI tool execution or Cloud provider endpoint. Task02.01 owner review/live smoke pending; no automatic commit/push or later task begun.
