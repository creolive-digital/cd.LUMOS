using System.Net;
using Lumos.Brain;

namespace Lumos.Tests;

/// <summary>All provider tests use these synthetic stores/handlers; none reads real environment credentials.</summary>
internal static class ProviderTestData
{
    internal static ProviderConfiguration Configuration(int count = 3, bool allowTargets = true) => new()
    {
        Providers = Enumerable.Range(0, count).Select(i => new ProviderSettings
        {
            Id = "gemini-provider-" + i, CredentialReference = "SYNTHETIC_KEY_" + i,
            Model = "gemini-test-model", Priority = i, AllowTransientFailoverTarget = allowTargets,
            InputUsdPerMillion = 2, CachedInputUsdPerMillion = 0.5m, OutputUsdPerMillion = 4
        }).ToArray()
    };

    internal static ProviderReply Success() => new(GenerationStatus.Succeeded, "synthetic response",
        new TokenUsage(100, 10, 115, 20, 5));
    internal static ProviderReply Unavailable(TimeSpan? wait = null) => new(GenerationStatus.ServiceUnavailable, "", new(), wait);

    internal static ProviderManager Manager(ProviderConfiguration config, FakeProviderTransport transport,
        FakeResilienceClock? clock = null, SyntheticSecretStore? store = null) =>
        new(config, new ProviderCredentialResolver(config, store ?? new SyntheticSecretStore()), transport, clock ?? new FakeResilienceClock());

    internal static string RepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
            if (File.Exists(Path.Combine(directory.FullName, "Lumos.slnx"))) return directory.FullName;
        throw new DirectoryNotFoundException("Source checkout is required.");
    }
}

/// <summary>Synthetic-only vault substitute; rejects unexpected references instead of falling back to environment.</summary>
internal sealed class SyntheticSecretStore : ISecretStore
{
    internal int Calls { get; private set; }
    internal List<string> References { get; } = [];
    internal bool Missing { get; init; }
    internal bool Throw { get; init; }
    /// <inheritdoc />
    public ValueTask<SecretValue?> ResolveAsync(string reference, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Calls++;
        References.Add(reference);
        if (!reference.StartsWith("SYNTHETIC_KEY_", StringComparison.Ordinal)) throw new InvalidOperationException("Unexpected synthetic reference.");
        if (Throw) throw new InvalidOperationException("synthetic-sensitive-diagnostic");
        return ValueTask.FromResult<SecretValue?>(Missing ? null : new SecretValue("synthetic-test-credential"));
    }
}

/// <summary>Deterministic clock advances only when the test requests or awaits a fake backoff.</summary>
internal sealed class FakeResilienceClock : IResilienceClock
{
    private DateTimeOffset _now = new(2026, 12, 20, 0, 0, 0, TimeSpan.Zero);
    internal List<TimeSpan> Delays { get; } = [];
    internal double Jitter { get; init; }
    /// <inheritdoc />
    public DateTimeOffset UtcNow => _now;
    /// <inheritdoc />
    public double NextJitter() => Jitter;
    /// <inheritdoc />
    public Task DelayAsync(TimeSpan delay, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Delays.Add(delay);
        Advance(delay);
        return Task.CompletedTask;
    }
    internal void Advance(TimeSpan delta) => _now = _now.Add(delta);
}

/// <summary>Scripted provider mock with a safe call-order trace.</summary>
internal sealed class FakeProviderTransport : IProviderTransport
{
    internal Queue<ProviderReply> Replies { get; } = new();
    internal List<string> Providers { get; } = [];
    internal Func<CancellationToken, Task<ProviderReply>>? Behavior { get; init; }
    /// <inheritdoc />
    public Task<ProviderReply> GenerateAsync(ProviderSettings provider, SecretValue secret,
        GenerationRequest request, CancellationToken cancellationToken)
    {
        Providers.Add(provider.Id);
        return Behavior is null ? Task.FromResult(Replies.Count == 0 ? ProviderTestData.Success() : Replies.Dequeue()) : Behavior(cancellationToken);
    }
}

/// <summary>Mock HTTP boundary. It cannot contact a network and receives synthetic keys only.</summary>
internal sealed class GeminiHttpStub(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond) : HttpMessageHandler
{
    internal int Calls { get; private set; }
    /// <inheritdoc />
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Calls++;
        return respond(request, cancellationToken);
    }

    internal static HttpResponseMessage Json(string body, int status = 200) => new((HttpStatusCode)status)
    { Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json") };
}
