using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Lumos.Contracts;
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
            var devices = JsonSerializer.Deserialize<Dictionary<string, string>>(
                read("LUMOS_DEVICE_TOKENS") ?? "null");
            return Create(read("LUMOS_OWNER_TOKEN"), devices);
        }
        catch (JsonException)
        {
            throw new InvalidOperationException("Local credential configuration is missing or invalid.");
        }
    }

    internal static LocalCredentials Create(string? owner, IReadOnlyDictionary<string, string>? devices)
    {
        if (!IsToken(owner) || devices is null || devices.Count is < 1 or > 16
            || devices.Any(pair => !ProtocolRules.IsDeviceId(pair.Key) || !IsToken(pair.Value))
            || devices.Values.Append(owner!).Distinct(StringComparer.Ordinal).Count() != devices.Count + 1)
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
}

/// <summary>Header-only bearer authentication; never reads query credentials.</summary>
internal sealed class LocalAuthenticationHandler(IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger, UrlEncoder encoder, LocalCredentials credentials)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    /// <inheritdoc />
    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var headers = Request.Headers.Authorization;
        if (headers.Count != 1) return Task.FromResult(AuthenticateResult.NoResult());
        var value = headers[0];
        if (value is null || !value.StartsWith("Bearer ", StringComparison.Ordinal) || value.Length != 51)
            return Task.FromResult(AuthenticateResult.Fail("Invalid local credential."));
        var identity = credentials.Authenticate(value[7..]);
        return Task.FromResult(identity is null
            ? AuthenticateResult.Fail("Invalid local credential.")
            : AuthenticateResult.Success(new AuthenticationTicket(identity, Scheme.Name)));
    }
}
