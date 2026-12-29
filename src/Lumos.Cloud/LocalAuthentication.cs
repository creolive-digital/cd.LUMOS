using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Lumos.Contracts;
using Lumos.Persistence.Repositories;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace Lumos.Cloud;

/// <summary>Validated local credentials. Never serialize or log this object.</summary>
internal sealed class LocalCredentials
{
    private readonly Dictionary<string, string> _devices;
    private readonly string _owner;

    /// <summary>Checks configured identity membership without exposing its credential.</summary>
    internal bool IsKnownDevice(string deviceId) => _devices.ContainsKey(deviceId);

    private LocalCredentials(string owner, Dictionary<string, string> devices)
    {
        _owner = owner;
        _devices = devices;
    }

    internal static LocalCredentials Load(Func<string, string?> read)
    {
        try
        {
            var devicesJson = read("LUMOS_DEVICE_TOKENS");
            Dictionary<string, string>? devices = devicesJson is not null
                ? JsonSerializer.Deserialize<Dictionary<string, string>>(devicesJson)
                : new Dictionary<string, string>();
            return Create(read("LUMOS_OWNER_TOKEN"), devices);
        }
        catch (JsonException)
        {
            throw new InvalidOperationException("Local credential configuration is missing or invalid.");
        }
    }

    internal static LocalCredentials Create(string? owner, IReadOnlyDictionary<string, string>? devices)
    {
        // devices may be null or empty when device tokens come from the database (Milestone 2 pairing).
        devices ??= new Dictionary<string, string>();
        if (!IsToken(owner) || devices.Count > 16
            || devices.Any(pair => !ProtocolRules.IsDeviceId(pair.Key) || !IsToken(pair.Value))
            || (devices.Count > 0 && devices.Values.Append(owner!).Distinct(StringComparer.Ordinal).Count() != devices.Count + 1))
            throw new InvalidOperationException("Local credential configuration is missing or invalid.");
        return new LocalCredentials(owner!, new Dictionary<string, string>(devices, StringComparer.Ordinal));
    }

    internal static bool IsToken(string? token)
    {
        Span<byte> bytes = stackalloc byte[32];
        return token is { Length: 44 } && Convert.TryFromBase64String(token, bytes, out var written)
            && written == 32 && Convert.ToBase64String(bytes) == token;
    }

    internal ClaimsPrincipal? Authenticate(string token)
    {
        if (!IsToken(token)) return null;
        if (Matches(token, _owner)) return Identity("owner", "Owner");
        foreach (var pair in _devices)
            if (Matches(token, pair.Value)) return Identity(pair.Key, "Device");
        return null;
    }

    private static bool Matches(string candidate, string expected) =>
        CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(candidate), Encoding.ASCII.GetBytes(expected));

    private static ClaimsPrincipal Identity(string name, string role) => new(new ClaimsIdentity(
        [new Claim(ClaimTypes.NameIdentifier, name), new Claim(ClaimTypes.Role, role)], "Local"));

    /// <summary>Returns a Device ClaimsPrincipal for database-registered devices.</summary>
    internal static ClaimsPrincipal DeviceIdentity(string deviceId) => Identity(deviceId, "Device");

    /// <summary>SHA-256 hex hash of a bearer token for database storage and lookup.</summary>
    internal static string HashToken(string token)
    {
        var bytes = SHA256.HashData(Encoding.ASCII.GetBytes(token));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }
}

/// <summary>Header-only bearer authentication; never reads query credentials.</summary>
internal sealed class LocalAuthenticationHandler(IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger, UrlEncoder encoder, LocalCredentials credentials,
    IServiceScopeFactory scopeFactory)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    /// <inheritdoc />
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var headers = Request.Headers.Authorization;
        if (headers.Count != 1) return AuthenticateResult.NoResult();
        var value = headers[0];
        if (value is null || !value.StartsWith("Bearer ", StringComparison.Ordinal) || value.Length != 51)
            return AuthenticateResult.Fail("Invalid local credential.");

        var token = value[7..];

        // Check env-var credentials first (fast, no DB round-trip).
        var identity = credentials.Authenticate(token);
        if (identity is not null)
            return AuthenticateResult.Success(new AuthenticationTicket(identity, Scheme.Name));

        // Fall back to database-registered device tokens (Milestone 2 pairing).
        await using var scope = scopeFactory.CreateAsyncScope();
        var repo = scope.ServiceProvider.GetService<IRegisteredDeviceRepository>();
        if (repo is not null)
        {
            var tokenHash = LocalCredentials.HashToken(token);
            var device = await repo.FindByTokenHashAsync(tokenHash, CancellationToken.None);
            if (device is not null)
            {
                var dbIdentity = LocalCredentials.DeviceIdentity(device.DeviceId);
                // Update last-seen timestamp (best-effort; don't fail auth if this fails).
                try { await repo.TouchAsync(device.Id, DateTimeOffset.UtcNow, CancellationToken.None); } catch { }
                return AuthenticateResult.Success(new AuthenticationTicket(dbIdentity, Scheme.Name));
            }
        }

        return AuthenticateResult.Fail("Invalid local credential.");
    }
}
