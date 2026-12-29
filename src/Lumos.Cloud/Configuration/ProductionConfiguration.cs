using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Lumos.Cloud.Configuration;

/// <summary>
/// Strongly typed, fail-closed production configuration. Loaded from LUMOS_PRODUCTION_CONFIG env var
/// (path to JSON file). Required in Production mode; ignored in LocalDevelopment.
/// Must not contain API keys, passwords or connection strings — those remain in separate env vars or restricted files.
/// </summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ProductionConfiguration
{
    private static readonly JsonSerializerOptions s_opts = new()
    {
        PropertyNameCaseInsensitive = true,
        AllowTrailingCommas = true,
    };

    // ---- Network ----

    /// <summary>Public-facing HTTPS origin, e.g. "https://lumos.example.com". Required in Production mode.</summary>
    [JsonPropertyName("publicOrigin")]
    public string? PublicOrigin { get; init; }

    /// <summary>IP address(es) of trusted reverse proxy (comma-separated). Default: 127.0.0.1 (Nginx on same host).</summary>
    [JsonPropertyName("trustedProxies")]
    public string TrustedProxies { get; init; } = "127.0.0.1";

    /// <summary>Internal Kestrel listener port. Must match Nginx proxy_pass. Default: 5140.</summary>
    [JsonPropertyName("internalPort")]
    public int InternalPort { get; init; } = 5140;

    /// <summary>Browser HTTPS listener port for direct TLS (0 = disabled; use Nginx TLS termination instead).</summary>
    [JsonPropertyName("browserPort")]
    public int BrowserPort { get; init; }

    // ---- Security ----

    /// <summary>Require HTTPS for all browser requests (default: true in Production).</summary>
    [JsonPropertyName("requireHttps")]
    public bool RequireHttps { get; init; } = true;

    /// <summary>Session idle timeout in minutes (default: 120).</summary>
    [JsonPropertyName("sessionIdleTimeoutMinutes")]
    public int SessionIdleTimeoutMinutes { get; init; } = 120;

    /// <summary>Session absolute lifetime in hours (default: 24).</summary>
    [JsonPropertyName("sessionAbsoluteLifetimeHours")]
    public int SessionAbsoluteLifetimeHours { get; init; } = 24;

    // ---- Rate limiting ----

    /// <summary>Maximum API requests per minute per IP (default: 300). 0 = unlimited.</summary>
    [JsonPropertyName("apiRateLimitPerMinute")]
    public int ApiRateLimitPerMinute { get; init; } = 300;

    /// <summary>Maximum request body size in bytes (default: 65536).</summary>
    [JsonPropertyName("maxRequestBodyBytes")]
    public long MaxRequestBodyBytes { get; init; } = 65536;

    // ---- Logging ----

    /// <summary>Minimum log level in production (default: Information).</summary>
    [JsonPropertyName("logLevel")]
    public string LogLevel { get; init; } = "Information";

    // ---- Deployment ----

    /// <summary>Application version label for health endpoints and logs.</summary>
    [JsonPropertyName("deploymentVersion")]
    public string? DeploymentVersion { get; init; }

    /// <summary>Whether health endpoints expose detailed component status (default: false for public safety).</summary>
    [JsonPropertyName("healthDetailPublic")]
    public bool HealthDetailPublic { get; init; }

    /// <summary>Whether the scheduler background service is enabled (default: true).</summary>
    [JsonPropertyName("schedulerEnabled")]
    public bool SchedulerEnabled { get; init; } = true;

    /// <summary>GitHub Releases base URL for the Windows installer download page (optional).
    /// Example: "https://github.com/owner/repo/releases". Null = download page hidden.</summary>
    [JsonPropertyName("githubReleasesUrl")]
    public string? GitHubReleasesUrl { get; init; }

    // ---- Validation ----

    /// <summary>Validates all required production settings. Throws <see cref="InvalidOperationException"/> on failure.</summary>
    public void ValidateForProduction()
    {
        if (string.IsNullOrWhiteSpace(PublicOrigin))
            throw new InvalidOperationException("Production mode requires 'publicOrigin' to be configured.");
        if (!Uri.TryCreate(PublicOrigin, UriKind.Absolute, out var origin)
            || string.IsNullOrEmpty(origin.Host))
            throw new InvalidOperationException($"'publicOrigin' must be an absolute URI with a host, got: '{PublicOrigin}'.");
        if (origin.Scheme is not ("https" or "http"))
            throw new InvalidOperationException($"'publicOrigin' scheme must be 'https' or 'http', got: '{origin.Scheme}'.");
        if (RequireHttps && origin.Scheme != "https")
            throw new InvalidOperationException($"'publicOrigin' must use HTTPS when requireHttps is true, got: '{PublicOrigin}'. Set requireHttps=false for HTTP-only deployment.");
        if (InternalPort is < 1 or > 65535)
            throw new InvalidOperationException($"'internalPort' must be 1-65535, got: {InternalPort}.");
        if (BrowserPort is < 0 or > 65535)
            throw new InvalidOperationException($"'browserPort' must be 0-65535, got: {BrowserPort}.");
        if (SessionIdleTimeoutMinutes is < 5 or > 1440)
            throw new InvalidOperationException($"'sessionIdleTimeoutMinutes' must be 5-1440, got: {SessionIdleTimeoutMinutes}.");
        if (SessionAbsoluteLifetimeHours is < 1 or > 168)
            throw new InvalidOperationException($"'sessionAbsoluteLifetimeHours' must be 1-168, got: {SessionAbsoluteLifetimeHours}.");
        ValidateTrustedProxies();
    }

    /// <summary>Parses and returns trusted proxy IP addresses. Throws on invalid entries.</summary>
    public IReadOnlyList<IPAddress> GetTrustedProxyAddresses()
    {
        var list = new List<IPAddress>();
        foreach (var part in TrustedProxies.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!IPAddress.TryParse(part, out var addr))
                throw new InvalidOperationException($"Invalid trusted proxy IP address: '{part}'.");
            list.Add(addr);
        }
        return list;
    }

    private void ValidateTrustedProxies()
    {
        // Force parse; throws if any entry is invalid.
        GetTrustedProxyAddresses();
    }

    /// <summary>Loads from path; throws if file not found or invalid in Production mode.</summary>
    public static async Task<ProductionConfiguration> LoadAsync(string path, CancellationToken cancellationToken)
    {
        if (!File.Exists(path))
            throw new InvalidOperationException($"Production configuration file not found: '{path}'.");
        await using var stream = File.OpenRead(path);
        var config = await JsonSerializer.DeserializeAsync<ProductionConfiguration>(stream, s_opts, cancellationToken)
            ?? throw new InvalidOperationException("Production configuration file deserialized as null.");
        return config;
    }
}
