using System.Net;
using Lumos.Contracts;

namespace Lumos.Agent;

/// <summary>Validated local settings; token is never serialized or printed.</summary>
internal sealed class AgentSettings
{
    internal Uri CloudAddress { get; }
    internal string DeviceId { get; }
    internal string Token { get; }
    /// <summary>Whether the connection uses HTTPS (remote) vs HTTP (local loopback only).</summary>
    internal bool IsRemoteHttps { get; }

    internal AgentSettings(Uri address, string deviceId, string token)
    {
        Span<byte> bytes = stackalloc byte[32];
        // Allow HTTP loopback (local dev) or HTTPS with any hostname (production remote).
        // Never allow HTTP with a non-loopback address (plaintext credentials in transit).
        var isHttpLoopback = address.Scheme == "http"
            && IPAddress.TryParse(address.Host, out var ip)
            && IPAddress.IsLoopback(ip);
        var isHttpsRemote = address.Scheme == "https"
            && !string.IsNullOrEmpty(address.Host);
        if (!isHttpLoopback && !isHttpsRemote)
            throw new InvalidOperationException("Agent local configuration is missing or invalid.");
        if (address.Port < 1 || address.UserInfo.Length != 0 || address.Query.Length != 0
            || address.Fragment.Length != 0 || address.AbsolutePath != "/")
            throw new InvalidOperationException("Agent local configuration is missing or invalid.");
        if (!ProtocolRules.IsDeviceId(deviceId) || token.Length != 44
            || !Convert.TryFromBase64String(token, bytes, out var length) || length != 32
            || Convert.ToBase64String(bytes) != token)
            throw new InvalidOperationException("Agent local configuration is missing or invalid.");
        CloudAddress = address;
        DeviceId = deviceId;
        Token = token;
        IsRemoteHttps = isHttpsRemote;
    }

    internal static AgentSettings Load(Func<string, string?> read)
    {
        if (!Uri.TryCreate(read("LUMOS_CLOUD_URL") ?? "http://127.0.0.1:5140", UriKind.Absolute, out var address))
            throw new InvalidOperationException("Agent local configuration is missing or invalid.");
        return new(address, read("LUMOS_DEVICE_ID") ?? "", read("LUMOS_DEVICE_TOKEN") ?? "");
    }
}
