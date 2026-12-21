using System.Text.Json;
using System.Text.Json.Serialization;

namespace Lumos.Brain;

/// <summary>Nonsecret provider configuration; credential values are never accepted here.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ProviderSettings
{
    /// <summary>Unique safe diagnostic name.</summary>
    public required string Id { get; init; }
    /// <summary>Environment/vault reference, never a credential value.</summary>
    public required string CredentialReference { get; init; }
    /// <summary>Explicit Gemini model identifier, without URL/path syntax.</summary>
    public required string Model { get; init; }
    /// <summary>Lower numbers have higher priority; priorities must be unique.</summary>
    public int Priority { get; init; }
    /// <summary>Allows this provider to receive explicitly authorized transient failover only.</summary>
    public bool AllowTransientFailoverTarget { get; init; }
    /// <summary>Local attempt-per-minute ceiling; not a claim about Google's quota.</summary>
    public int RequestsPerMinute { get; init; } = 10;
    /// <summary>Optional USD per million uncached input tokens.</summary>
    public decimal? InputUsdPerMillion { get; init; }
    /// <summary>Optional USD per million cached input tokens.</summary>
    public decimal? CachedInputUsdPerMillion { get; init; }
    /// <summary>Optional USD per million output plus reasoning tokens.</summary>
    public decimal? OutputUsdPerMillion { get; init; }
}

/// <summary>Bounded, nonsecret provider collection and resilience policy.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ProviderConfiguration
{
    /// <summary>One to sixteen providers; copied by the manager.</summary>
    public required ProviderSettings[] Providers { get; init; }
    /// <summary>Whole logical request timeout, including gate/backoff/HTTP, in milliseconds.</summary>
    public int RequestTimeoutMilliseconds { get; init; } = 30000;
    /// <summary>Maximum attempts on one provider for explicit transient service failures.</summary>
    public int MaxAttemptsPerProvider { get; init; } = 2;
    /// <summary>Base exponential delay in milliseconds.</summary>
    public int BaseBackoffMilliseconds { get; init; } = 250;
    /// <summary>Maximum locally computed jittered delay; server Retry-After is never shortened.</summary>
    public int MaxBackoffMilliseconds { get; init; } = 5000;
    /// <summary>Consecutive transient failures that open a provider circuit.</summary>
    public int CircuitFailureThreshold { get; init; } = 3;
    /// <summary>Minimum open-circuit duration in milliseconds.</summary>
    public int CircuitOpenMilliseconds { get; init; } = 30000;

    /// <summary>Loads nonsecret JSON asynchronously and rejects unsafe/unknown configuration.</summary>
    /// <param name="path">Owner-selected local JSON path.</param>
    /// <param name="cancellationToken">Cancels file I/O.</param>
    /// <returns>Validated nonsecret settings.</returns>
    /// <exception cref="InvalidOperationException">Missing, malformed or invalid configuration; values are not echoed.</exception>
    public static async Task<ProviderConfiguration> LoadAsync(string path, CancellationToken cancellationToken)
    {
        try
        {
            await using var stream = File.OpenRead(path);
            if (stream.Length > 65536) throw new InvalidOperationException("Invalid provider configuration.");
            var configuration = await JsonSerializer.DeserializeAsync<ProviderConfiguration>(stream,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true }, cancellationToken);
            if (configuration is null) throw new InvalidOperationException("Invalid provider configuration.");
            configuration.Validate();
            return configuration;
        }
        catch (Exception error) when (error is JsonException or IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            throw new InvalidOperationException("Provider configuration is unavailable or invalid.");
        }
    }

    /// <summary>Checks all collection, identifier, cost and timing bounds without resolving secrets.</summary>
    /// <exception cref="InvalidOperationException">Configuration is invalid; no values are returned in the error.</exception>
    public void Validate()
    {
        if (Providers is not { Length: > 0 and <= 16 }
            || Providers.Any(p => p is null || !SafeName(p.Id) || !SafeModel(p.Model)
                || !SafeReference(p.CredentialReference) || p.Priority < 0 || p.RequestsPerMinute is < 1 or > 1000
                || !SafePrice(p.InputUsdPerMillion) || !SafePrice(p.OutputUsdPerMillion) || !SafePrice(p.CachedInputUsdPerMillion))
            || Providers.Select(p => p.Id).Distinct(StringComparer.Ordinal).Count() != Providers.Length
            || Providers.Select(p => p.Priority).Distinct().Count() != Providers.Length
            || Providers.Select(p => p.CredentialReference).Distinct(StringComparer.Ordinal).Count() != Providers.Length
            || RequestTimeoutMilliseconds is < 100 or > 120000 || MaxAttemptsPerProvider is < 1 or > 3
            || BaseBackoffMilliseconds is < 1 or > 10000 || MaxBackoffMilliseconds < BaseBackoffMilliseconds
            || MaxBackoffMilliseconds > 30000 || CircuitFailureThreshold is < 1 or > 10
            || CircuitOpenMilliseconds is < 100 or > 3600000)
            throw new InvalidOperationException("Invalid provider configuration.");
    }

    internal static bool SafeName(string? value) => value is { Length: > 7 and <= 64 }
        && value.StartsWith("gemini-", StringComparison.Ordinal)
        && value.All(c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '-');
    internal static bool SafeReference(string? value) => value is { Length: > 0 and <= 128 }
        && (value[0] is >= 'A' and <= 'Z' or '_') && value.All(c => c is >= 'A' and <= 'Z' or >= '0' and <= '9' or '_');
    private static bool SafeModel(string? value) => value is { Length: > 0 and <= 128 }
        && value.StartsWith("gemini-", StringComparison.Ordinal)
        && value.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.');
    private static bool SafePrice(decimal? value) => value is null or >= 0 and <= 1000000;
}
