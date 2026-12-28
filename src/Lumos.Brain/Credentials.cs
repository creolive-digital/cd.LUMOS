using System.Net.Http;

namespace Lumos.Brain;

/// <summary>Opaque, redacted credential lease; disposal releases references, not guaranteed memory zeroing.</summary>
public sealed class SecretValue : IDisposable
{
    private string? _value;

    /// <summary>Creates a lease without exposing the value through a property.</summary>
    /// <param name="value">Secret obtained inside the resolver; never log this argument.</param>
    /// <exception cref="ArgumentException">Value is empty or unsafe for a header; no value appears in the exception.</exception>
    public SecretValue(string value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > 4096 || value.Any(c => c < 33 || c > 126))
            throw new ArgumentException("Credential is missing or invalid.");
        _value = value;
    }

    internal void Attach(HttpRequestMessage request)
    {
        var value = _value ?? throw new InvalidOperationException("Credential lease expired.");
        request.Headers.Add("x-goog-api-key", value);
    }

    /// <summary>Builds a WebSocket URI with the credential as the 'key' query parameter.
    /// The returned URI is sensitive; never log it or store it beyond the connection setup call.</summary>
    internal Uri BuildWebSocketUri(Uri baseUri)
    {
        var value = _value ?? throw new InvalidOperationException("Credential lease expired.");
        var uriBuilder = new UriBuilder(baseUri) { Query = "key=" + Uri.EscapeDataString(value) };
        return uriBuilder.Uri;
    }

    internal string Redact(string text) => _value is { } value
        ? text.Replace(value, "[REDACTED]", StringComparison.Ordinal) : "[REDACTED]";

    /// <summary>Returns a fixed redaction marker; never returns the secret.</summary>
    public override string ToString() => "[REDACTED]";

    /// <summary>Releases the managed reference; .NET strings cannot promise secure erasure.</summary>
    public void Dispose() => Interlocked.Exchange(ref _value, null);
}

/// <summary>Async secret-store boundary for environment now and an owner-integrated production vault later.</summary>
public interface ISecretStore
{
    /// <summary>Resolves a configured reference without logging or exposing values in exceptions.</summary>
    /// <param name="reference">Validated reference name, not a secret.</param>
    /// <param name="cancellationToken">Cancellation for store I/O.</param>
    /// <returns>Opaque lease, or null when missing/invalid/unavailable.</returns>
    ValueTask<SecretValue?> ResolveAsync(string reference, CancellationToken cancellationToken);
}

/// <summary>Process-first resolver with optional Windows User fallback; never writes environment values.</summary>
public sealed class EnvironmentSecretStore : ISecretStore
{
    private readonly Func<string, EnvironmentVariableTarget, string?> _read;
    private readonly bool _allowUserScope;

    /// <summary>Creates a resolver with an explicit reader; tests supply synthetic readers only.</summary>
    /// <param name="read">Read dependency; must not log values.</param>
    /// <param name="allowUserScope">Whether Windows User fallback is authorized for local development.</param>
    public EnvironmentSecretStore(Func<string, EnvironmentVariableTarget, string?> read, bool allowUserScope)
    {
        _read = read ?? throw new ArgumentNullException(nameof(read));
        _allowUserScope = allowUserScope;
    }

    /// <summary>Creates, but does not read, the real environment reader for explicit owner operations.</summary>
    /// <param name="allowWindowsUserScope">Opt in to local User environment fallback; false for production.</param>
    /// <returns>Lazy environment store.</returns>
    public static EnvironmentSecretStore Create(bool allowWindowsUserScope = false) =>
        new(Environment.GetEnvironmentVariable, allowWindowsUserScope && OperatingSystem.IsWindows());

    /// <inheritdoc />
    public ValueTask<SecretValue?> ResolveAsync(string reference, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!ProviderConfiguration.SafeReference(reference)) return ValueTask.FromResult<SecretValue?>(null);
        try
        {
            var value = _read(reference, EnvironmentVariableTarget.Process);
            if (string.IsNullOrEmpty(value) && _allowUserScope) value = _read(reference, EnvironmentVariableTarget.User);
            cancellationToken.ThrowIfCancellationRequested();
            // A malformed nonempty Process override fails closed; it does not silently fall back.
            return ValueTask.FromResult<SecretValue?>(string.IsNullOrEmpty(value) ? null : new SecretValue(value));
        }
        catch (Exception)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return ValueTask.FromResult<SecretValue?>(null);
        }
    }
}

/// <summary>Restricts secret lookup to the configured provider-to-reference mapping.</summary>
public sealed class ProviderCredentialResolver
{
    private readonly Dictionary<string, string> _references;
    private readonly ISecretStore _store;

    /// <summary>Copies validated mappings without resolving any credential.</summary>
    /// <param name="configuration">Nonsecret validated settings.</param>
    /// <param name="store">Environment or future vault implementation.</param>
    public ProviderCredentialResolver(ProviderConfiguration configuration, ISecretStore store)
    {
        configuration.Validate();
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _references = configuration.Providers.ToDictionary(p => p.Id, p => p.CredentialReference, StringComparer.Ordinal);
    }

    /// <summary>Resolves only the selected provider; an unknown provider cannot read arbitrary environment keys.</summary>
    /// <param name="providerId">Configured provider identifier.</param>
    /// <param name="cancellationToken">Cancels store I/O.</param>
    /// <returns>Opaque lease or null; arbitrary store failures are sanitized.</returns>
    public async ValueTask<SecretValue?> ResolveAsync(string providerId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!_references.TryGetValue(providerId, out var reference)) return null;
        try { return await _store.ResolveAsync(reference, cancellationToken); }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception) { return null; }
    }
}
