using System.Diagnostics;

namespace Lumos.Brain;

/// <summary>Sanitized independent provider probe; never contains generated text or credentials.</summary>
/// <param name="ProviderId">Validated provider name.</param>
/// <param name="Status">Safe generation outcome.</param>
/// <param name="ElapsedMilliseconds">Whole probe elapsed time, including secret resolution.</param>
/// <param name="Usage">Available final-attempt token usage.</param>
public sealed record ProviderProbeResult(string ProviderId, GenerationStatus Status, long ElapsedMilliseconds, TokenUsage Usage);

/// <summary>Explicitly acknowledged diagnostic: at most one independent generation attempt per provider.</summary>
public sealed class ProviderSmokeVerifier
{
    private readonly ISecretStore _store;
    private readonly IProviderTransport _transport;

    /// <summary>Creates a lazy verifier; dependency construction alone never resolves a key or sends a request.</summary>
    /// <param name="store">Explicit environment/vault store, or synthetic store in tests.</param>
    /// <param name="transport">Single-attempt adapter, or mock in tests; lifetime owned by caller.</param>
    public ProviderSmokeVerifier(ISecretStore store, IProviderTransport transport)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _transport = transport ?? throw new ArgumentNullException(nameof(transport));
    }

    /// <summary>Probes providers independently with fixed harmless text,128 output tokens and no retries/failover.</summary>
    /// <param name="configuration">Validated nonsecret provider collection.</param>
    /// <param name="acknowledgeApiCharges">Explicit owner acknowledgment; false fails before any credential lookup.</param>
    /// <param name="cancellationToken">Cancels current request and prevents remaining probes.</param>
    /// <returns>Safe completed-probe metadata; cancellation may return a prefix of providers.</returns>
    /// <exception cref="InvalidOperationException">Charge acknowledgment absent or configuration invalid; no secrets included.</exception>
    public async Task<IReadOnlyList<ProviderProbeResult>> VerifyAsync(ProviderConfiguration configuration,
        bool acknowledgeApiCharges, CancellationToken cancellationToken)
    {
        if (!acknowledgeApiCharges) throw new InvalidOperationException("Explicit owner acknowledgment of API charges is required.");
        configuration.Validate();
        var results = new List<ProviderProbeResult>();
        foreach (var provider in configuration.Providers.OrderBy(p => p.Priority))
        {
            if (cancellationToken.IsCancellationRequested) break;
            // Independent diagnostics, not an alternate route for a quota-blocked functional request.
            var single = configuration with { Providers = [provider with { AllowTransientFailoverTarget = false }], MaxAttemptsPerProvider = 1 };
            var manager = new ProviderManager(single, new ProviderCredentialResolver(single, _store), _transport);
            var watch = Stopwatch.StartNew();
            var result = await manager.GenerateAsync(new GenerationRequest("Reply with only OK.", 128), cancellationToken);
            results.Add(new(provider.Id, result.Status, watch.ElapsedMilliseconds, result.Usage));
        }
        return results;
    }
}
