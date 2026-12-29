using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Lumos.Agent;

/// <summary>
/// File-based agent configuration stored in %ProgramData%\LUMOS\service\.
/// Written by the Desktop app after enrollment; read by the Windows Service.
/// Token is DPAPI LocalMachine-scope encrypted so it is inaccessible to remote
/// attackers but readable by any process on the same machine (acceptable for a
/// local agent token that only gives device-level access to the owner's server).
/// </summary>
internal sealed class AgentConfigFile
{
    private static readonly string Dir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        "LUMOS", "service");

    private static readonly string ConfigPath = Path.Combine(Dir, "agent-config.json");
    private static readonly string TokenPath  = Path.Combine(Dir, "agent-token.bin");

    [JsonPropertyName("cloudUrl")]
    public string CloudUrl  { get; init; } = string.Empty;

    [JsonPropertyName("deviceId")]
    public string DeviceId  { get; init; } = string.Empty;

    /// <summary>
    /// Tries to read the config + decrypted token. Returns null when not present or unreadable.
    /// Does NOT throw — the agent falls back to env vars if this returns null.
    /// </summary>
    internal static (AgentConfigFile config, string token)? TryLoad()
    {
        try
        {
            if (!File.Exists(ConfigPath) || !File.Exists(TokenPath)) return null;
            var json  = File.ReadAllText(ConfigPath);
            var cfg   = JsonSerializer.Deserialize<AgentConfigFile>(json);
            if (cfg is null) return null;

            var encrypted = File.ReadAllBytes(TokenPath);
            var tokenBytes = ProtectedData.Unprotect(encrypted, null, DataProtectionScope.LocalMachine);
            var token = Encoding.UTF8.GetString(tokenBytes);
            return (cfg, token);
        }
        catch { return null; }
    }

    /// <summary>
    /// Writes the config file and DPAPI LocalMachine-encrypted token.
    /// Called by the Desktop app after successful enrollment.
    /// </summary>
    internal static void Save(string cloudUrl, string deviceId, string token)
    {
        Directory.CreateDirectory(Dir);
        var cfg = new AgentConfigFile { CloudUrl = cloudUrl, DeviceId = deviceId };
        File.WriteAllText(ConfigPath, JsonSerializer.Serialize(cfg, new JsonSerializerOptions { WriteIndented = true }));

        var tokenBytes  = Encoding.UTF8.GetBytes(token);
        var encrypted   = ProtectedData.Protect(tokenBytes, null, DataProtectionScope.LocalMachine);
        File.WriteAllBytes(TokenPath, encrypted);
    }
}
