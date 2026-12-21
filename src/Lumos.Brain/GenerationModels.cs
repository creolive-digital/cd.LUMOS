using System.Text.Json.Serialization;

namespace Lumos.Brain;

/// <summary>Safe provider operation outcomes; no raw provider exception/body text.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<GenerationStatus>))]
public enum GenerationStatus
{
    /// <summary>Usable text response.</summary>
    Succeeded,
    /// <summary>Invalid local request.</summary>
    InvalidRequest,
    /// <summary>Credential unavailable or invalid.</summary>
    MissingCredential,
    /// <summary>Provider authentication failed; no failover.</summary>
    AuthenticationFailed,
    /// <summary>Quota, billing, permission or policy restriction; no cross-project routing.</summary>
    UsageRestricted,
    /// <summary>Manager-wide hold after a usage restriction.</summary>
    PolicyHold,
    /// <summary>Explicit transient HTTP availability failure.</summary>
    ServiceUnavailable,
    /// <summary>Transport outcome uncertain; no automatic replay/failover.</summary>
    TransportFailure,
    /// <summary>Invalid or oversized provider response.</summary>
    InvalidResponse,
    /// <summary>Provider safety/content decision; no automatic failover.</summary>
    ContentBlocked,
    /// <summary>Configured local rate ceiling reached.</summary>
    LocalRateLimited,
    /// <summary>Provider cooldown/circuit has not elapsed.</summary>
    CoolingDown,
    /// <summary>Caller cancelled.</summary>
    Cancelled,
    /// <summary>Logical request deadline elapsed.</summary>
    DeadlineExceeded,
    /// <summary>API response reached output limit without text.</summary>
    OutputLimited,
    /// <summary>Validated structured single function request; not an execution result.</summary>
    FunctionCallRequested,
    /// <summary>Malformed or unsupported function protocol.</summary>
    InvalidFunctionCall,
    /// <summary>Parallel batch rejected before any execution.</summary>
    ParallelFunctionCalls,
    /// <summary>Orchestration budget exhausted without a final answer.</summary>
    ToolLimitExceeded
}

/// <summary>Provider health is local observed state, not a Google service guarantee.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<ProviderHealth>))]
public enum ProviderHealth
{
    /// <summary>No call has completed.</summary>
    Unknown,
    /// <summary>Last call succeeded.</summary>
    Healthy,
    /// <summary>Availability/transport failure observed.</summary>
    Degraded,
    /// <summary>Credential missing or rejected.</summary>
    CredentialUnavailable,
    /// <summary>Quota/billing/policy hold.</summary>
    Restricted,
    /// <summary>Configured local attempt rate reached.</summary>
    RateLimited
}

/// <summary>Local availability circuit states.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<CircuitState>))]
public enum CircuitState
{
    /// <summary>Normal operation.</summary>
    Closed,
    /// <summary>Transient threshold reached; requests held until cooldown.</summary>
    Open,
    /// <summary>One serialized probe allowed after cooldown.</summary>
    HalfOpen
}

/// <summary>One-shot or structured text generation request, without tools or executable instructions.</summary>
/// <param name="Prompt">Bounded nonempty text, never logged.</param>
/// <param name="MaxOutputTokens">One to 1024 output tokens.</param>
/// <param name="AuthorizeTransientFailover">Explicit per-request permission, also requires target configuration approval.</param>
public sealed record GenerationRequest(string Prompt, int MaxOutputTokens = 128, bool AuthorizeTransientFailover = false)
{
    /// <summary>Optional separate system instruction and visible context; null preserves the one-shot REST shape.</summary>
    public GenerationContext? Context { get; init; }
    [JsonIgnore]
    internal FunctionRequestContext? Functions { get; init; }
    /// <summary>Prevents accidental prompt disclosure through object formatting.</summary>
    public override string ToString() => "GenerationRequest [REDACTED]";
}

/// <summary>Reported tokens only; absent essential usage stays null, never estimated as zero.</summary>
/// <param name="InputTokens">Prompt count including cached input, if reported.</param>
/// <param name="OutputTokens">Candidate count, if reported.</param>
/// <param name="TotalTokens">Total count, if reported.</param>
/// <param name="CachedInputTokens">Reported cached subset; absent optional field means zero.</param>
/// <param name="ThoughtTokens">Reported reasoning count; absent optional field means zero.</param>
public sealed record TokenUsage(long? InputTokens = null, long? OutputTokens = null, long? TotalTokens = null,
    long CachedInputTokens = 0, long ThoughtTokens = 0);

/// <summary>Sanitized result of exactly one transport attempt.</summary>
/// <param name="Status">Safe classification.</param>
/// <param name="Text">Untrusted model text; never execute or log automatically.</param>
/// <param name="Usage">Available token metadata.</param>
/// <param name="RetryAfter">Server minimum wait, if provided.</param>
public sealed record ProviderReply(GenerationStatus Status, string Text, TokenUsage Usage, TimeSpan? RetryAfter = null)
{
    [JsonIgnore]
    internal ProviderFunctionTurn? FunctionTurn { get; init; }
    /// <summary>Formats status only, excluding generated text.</summary>
    public override string ToString() => $"ProviderReply: {Status}";
}

/// <summary>One logical operation, possibly containing bounded authorized availability retries.</summary>
/// <param name="ProviderId">Configured provider name, or null before selection.</param>
/// <param name="Status">Safe outcome.</param>
/// <param name="Text">Untrusted generated text, or empty on failure.</param>
/// <param name="Usage">Final attempt's available usage; aggregate usage is separate.</param>
/// <param name="Attempts">Number of transport attempts in this logical operation.</param>
public sealed record GenerationResult(string? ProviderId, GenerationStatus Status, string Text, TokenUsage Usage, int Attempts)
{
    [JsonIgnore]
    internal ProviderFunctionTurn? FunctionTurn { get; init; }
    /// <summary>Formats safe provider/status/attempt metadata only.</summary>
    public override string ToString() => $"GenerationResult: {ProviderId} {Status} attempts={Attempts}";
}

/// <summary>Cumulative per-provider attempt accounting; cost is an estimate, not a bill.</summary>
/// <param name="Attempts">Transport attempts including failures.</param>
/// <param name="Successes">Successful usable text responses.</param>
/// <param name="Failures">All other transport outcomes.</param>
/// <param name="ResponsesWithUsage">Attempts with all essential token counts.</param>
/// <param name="KnownInputTokens">Sum of available prompt counts only.</param>
/// <param name="KnownOutputTokens">Sum of available candidate counts only.</param>
/// <param name="KnownThoughtTokens">Sum of reported reasoning counts.</param>
/// <param name="KnownCachedTokens">Sum of reported cached input counts.</param>
/// <param name="KnownTotalTokens">Sum of available total counts only.</param>
/// <param name="EstimatedCostUsd">Null if any attempt lacks usage/prices; otherwise configured estimate.</param>
public sealed record ProviderUsage(long Attempts, long Successes, long Failures, long ResponsesWithUsage,
    long KnownInputTokens, long KnownOutputTokens, long KnownThoughtTokens, long KnownCachedTokens,
    long KnownTotalTokens, decimal? EstimatedCostUsd);

/// <summary>Safe provider snapshot; never contains credential values, prompts or generated text.</summary>
/// <param name="ProviderId">Configured safe name.</param>
/// <param name="Health">Last observed health.</param>
/// <param name="Circuit">Local circuit state.</param>
/// <param name="CooldownUntilUtc">Earliest next attempt.</param>
/// <param name="ConsecutiveTransientFailures">Availability failure count.</param>
/// <param name="Usage">Cumulative known/unknown accounting.</param>
public sealed record ProviderSnapshot(string ProviderId, ProviderHealth Health, CircuitState Circuit,
    DateTimeOffset? CooldownUntilUtc, int ConsecutiveTransientFailures, ProviderUsage Usage);

/// <summary>Injectable single-attempt provider transport; normal tests supply mocks.</summary>
public interface IProviderTransport
{
    /// <summary>Performs exactly one bounded generation attempt, without retries or failover.</summary>
    /// <param name="provider">Validated nonsecret provider settings.</param>
    /// <param name="secret">Opaque credential lease.</param>
    /// <param name="request">Validated bounded text request.</param>
    /// <param name="cancellationToken">Logical deadline/caller cancellation.</param>
    /// <returns>Safe reply; raw response/exception text never escapes.</returns>
    Task<ProviderReply> GenerateAsync(ProviderSettings provider, SecretValue secret,
        GenerationRequest request, CancellationToken cancellationToken);
}

/// <summary>Injectable clock, delay and nonsecurity jitter for deterministic resilience tests.</summary>
public interface IResilienceClock
{
    /// <summary>Current UTC time.</summary>
    DateTimeOffset UtcNow { get; }
    /// <summary>Returns jitter in [0,1); not used for credentials.</summary>
    double NextJitter();
    /// <summary>Cooperative cancellable backoff.</summary>
    /// <param name="delay">Nonnegative delay.</param>
    /// <param name="cancellationToken">Deadline/caller token.</param>
    /// <returns>Completes when delay elapses.</returns>
    Task DelayAsync(TimeSpan delay, CancellationToken cancellationToken);
}

/// <summary>Default UTC clock, cancellable delay and standard nonsecurity jitter.</summary>
public sealed class SystemResilienceClock : IResilienceClock
{
    /// <inheritdoc />
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
    /// <inheritdoc />
    public double NextJitter() => Random.Shared.NextDouble();
    /// <inheritdoc />
    public Task DelayAsync(TimeSpan delay, CancellationToken cancellationToken) => Task.Delay(delay, cancellationToken);
}
