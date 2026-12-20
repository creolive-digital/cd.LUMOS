using System.Net;
using Lumos.Contracts;

namespace Lumos.Agent;

/// <summary>Validated local settings; token is never serialized or printed.</summary>
internal sealed class AgentSettings
{
    internal Uri CloudAddress { get; }
    internal string DeviceId { get; }
    internal string Token { get; }

    internal AgentSettings(Uri address, string deviceId, string token)
    {
        Span<byte> bytes = stackalloc byte[32];
        if (address.Scheme != "http" || !IPAddress.TryParse(address.Host, out var ip) || !IPAddress.IsLoopback(ip)
            || address.Port < 1 || address.UserInfo.Length != 0 || address.Query.Length != 0
            || address.Fragment.Length != 0 || address.AbsolutePath != "/"
            || !ProtocolRules.IsDeviceId(deviceId) || token.Length != 44
            || !Convert.TryFromBase64String(token, bytes, out var length) || length != 32
            || Convert.ToBase64String(bytes) != token)
            throw new InvalidOperationException("Agent local configuration is missing or invalid.");
        CloudAddress = address;
        DeviceId = deviceId;
        Token = token;
    }

    internal static AgentSettings Load(Func<string, string?> read)
    {
        if (!Uri.TryCreate(read("LUMOS_CLOUD_URL") ?? "http://127.0.0.1:5140", UriKind.Absolute, out var address))
            throw new InvalidOperationException("Agent local configuration is missing or invalid.");
        return new(address, read("LUMOS_DEVICE_ID") ?? "", read("LUMOS_DEVICE_TOKEN") ?? "");
    }
}
