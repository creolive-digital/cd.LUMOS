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

    /// <summary>Loads an explicit absolute server-only file, rejecting paths inside the published public root.</summary>
    internal static BrowserCredentials? LoadFile(string? path, string? publicRoot)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path)) return null;
            var full = Path.GetFullPath(path);
            if (Path.GetFileName(full) != "browser-auth.json") return null;
            // Resolve the real path of publicRoot before comparison and symlink checks.
            // Deployment symlinks (e.g. /opt/lumos/current → /opt/lumos/releases/X.Y.Z)
            // appear as ReparsePoint ancestors and would otherwise cause false rejections.
            var realPublicRoot = publicRoot is not null ? ResolveRealPath(publicRoot) : null;
            if (realPublicRoot is not null && (full.Equals(Path.GetFullPath(realPublicRoot), StringComparison.OrdinalIgnoreCase)
                || full.StartsWith(Path.TrimEndingDirectorySeparator(Path.GetFullPath(realPublicRoot)) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))) return null;
            if (realPublicRoot is not null)
                for (var dir = new DirectoryInfo(Path.GetFullPath(realPublicRoot)); dir is not null; dir = dir.Parent)
                    if ((dir.Attributes & FileAttributes.ReparsePoint) != 0) return null;
            for (var dir = new DirectoryInfo(Path.GetDirectoryName(full)!); dir is not null; dir = dir.Parent)
                if ((dir.Attributes & FileAttributes.ReparsePoint) != 0) return null;
            if ((File.GetAttributes(full) & FileAttributes.ReparsePoint) != 0 || new FileInfo(full).Length > 4096) return null;
            return Load(Path.GetDirectoryName(full)!);
        }
        catch { return null; }
    }

    /// <summary>
    /// Resolves each path component through one level of symlink so that system-managed
    /// deployment symlinks (e.g. /opt/lumos/current → /opt/lumos/releases/X.Y.Z) are
    /// followed before the symlink-in-ancestry security check runs.
    /// </summary>
    private static string ResolveRealPath(string path)
    {
        try
        {
            var full = Path.GetFullPath(path);
            var root = Path.GetPathRoot(full) ?? string.Empty;
            var current = root;
            foreach (var part in full[root.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
            {
                current = Path.Combine(current, part);
                // Resolve one level of symlink for each component (directory or file).
                var di = new DirectoryInfo(current);
                if (di.Exists && di.LinkTarget is { } dirTarget)
                    current = Path.IsPathRooted(dirTarget) ? dirTarget
                        : Path.GetFullPath(dirTarget, Path.GetDirectoryName(current)!);
                else
                {
                    var fi = new FileInfo(current);
                    if (fi.Exists && fi.LinkTarget is { } fileTarget)
                        current = Path.IsPathRooted(fileTarget) ? fileTarget
                            : Path.GetFullPath(fileTarget, Path.GetDirectoryName(current)!);
                }
            }
            return current;
        }
        catch { return path; }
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
