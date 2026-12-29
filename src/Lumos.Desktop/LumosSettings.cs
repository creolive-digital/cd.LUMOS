using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Lumos.Desktop;

/// <summary>Persistent settings for the LUMOS Desktop App. Stores server URL and device credentials.</summary>
internal sealed class LumosSettings
{
    private static readonly string SettingsDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LUMOS", "Desktop");
    private static readonly string SettingsPath = Path.Combine(SettingsDir, "settings.json");
    private static readonly string TokenPath = Path.Combine(SettingsDir, "device.token");

    public string? ServerUrl { get; set; }
    public string? DeviceId { get; set; }
    public string? DeviceName { get; set; }

    public bool IsConfigured => !string.IsNullOrEmpty(ServerUrl) && !string.IsNullOrEmpty(DeviceId)
        && !string.IsNullOrEmpty(LoadToken());

    public static LumosSettings Load()
    {
        try
        {
            if (!File.Exists(SettingsPath)) return new LumosSettings();
            var json = File.ReadAllText(SettingsPath);
            return JsonSerializer.Deserialize<LumosSettings>(json) ?? new LumosSettings();
        }
        catch { return new LumosSettings(); }
    }

    public void Save()
    {
        Directory.CreateDirectory(SettingsDir);
        var json = JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(SettingsPath, json);
    }

    public void SaveToken(string token)
    {
        Directory.CreateDirectory(SettingsDir);
        // Encrypt token using Windows DPAPI (current user only).
        var tokenBytes = Encoding.UTF8.GetBytes(token);
        var encrypted = ProtectedData.Protect(tokenBytes, null, DataProtectionScope.CurrentUser);
        File.WriteAllBytes(TokenPath, encrypted);
    }

    public string? LoadToken()
    {
        try
        {
            if (!File.Exists(TokenPath)) return null;
            var encrypted = File.ReadAllBytes(TokenPath);
            var tokenBytes = ProtectedData.Unprotect(encrypted, null, DataProtectionScope.CurrentUser);
            return Encoding.UTF8.GetString(tokenBytes);
        }
        catch { return null; }
    }

    public void ClearCredentials()
    {
        try { if (File.Exists(TokenPath)) File.Delete(TokenPath); } catch { }
        DeviceId = null;
        DeviceName = null;
        Save();
    }
}
