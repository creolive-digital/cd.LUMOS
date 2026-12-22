using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Lumos.Cloud;

/// <summary>Hashed browser login credential loaded from local config. Never serializes or logs credential values.</summary>
internal sealed class BrowserCredentials
{
    private const int Iterations = 310_000;
    private const int KeyLength = 32;
    private const int SaltLength = 16;

    private readonly byte[] _salt;
    private readonly byte[] _hash;

    private BrowserCredentials(byte[] salt, byte[] hash) { _salt = salt; _hash = hash; }

    /// <summary>Loads from {configDir}/browser-auth.json. Returns null if not configured.</summary>
    internal static BrowserCredentials? Load(string configDir)
    {
        var path = Path.Combine(configDir, "browser-auth.json");
        if (!File.Exists(path)) return null;
        try
        {
            using var stream = File.OpenRead(path);
            using var doc = JsonDocument.Parse(stream);
            var root = doc.RootElement;
            if (!root.TryGetProperty("version", out var v) || v.GetInt32() != 1) return null;
            var saltB64 = root.GetProperty("saltBase64").GetString();
            var hashB64 = root.GetProperty("hashBase64").GetString();
            if (saltB64 is null || hashB64 is null) return null;
            var salt = Convert.FromBase64String(saltB64);
            var hash = Convert.FromBase64String(hashB64);
            if (salt.Length != SaltLength || hash.Length != KeyLength) return null;
            return new BrowserCredentials(salt, hash);
        }
        catch { return null; }
    }

    /// <summary>Hashes a password for saving. Caller writes the JSON config file.</summary>
    internal static (string saltBase64, string hashBase64) HashPassword(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(SaltLength);
        var hash = Rfc2898DeriveBytes.Pbkdf2(
            Encoding.UTF8.GetBytes(password), salt, Iterations, HashAlgorithmName.SHA256, KeyLength);
        return (Convert.ToBase64String(salt), Convert.ToBase64String(hash));
    }

    /// <summary>Constant-time password verification. Never discloses partial match.</summary>
    internal bool Verify(string candidate)
    {
        try
        {
            var computed = Rfc2898DeriveBytes.Pbkdf2(
                Encoding.UTF8.GetBytes(candidate), _salt, Iterations, HashAlgorithmName.SHA256, KeyLength);
            return CryptographicOperations.FixedTimeEquals(computed, _hash);
        }
        catch { return false; }
    }
}
