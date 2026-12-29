using System.Security.Cryptography;

namespace Lumos.Cloud;

/// <summary>Immutable browser session record. Never exposes the session ID or antiforgery token in formatting.</summary>
internal sealed record BrowserSession(
    string SessionId,
    string OwnerId,
    string AntiforgeryToken,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset ExpiresAtUtc,
    Guid? UserId = null)
{
    internal bool IsExpired(DateTimeOffset now) => ExpiresAtUtc <= now;

    /// <summary>Generates a fresh random session ID and antiforgery token (session fixation prevention).</summary>
    internal static (string SessionId, string AntiforgeryToken) GenerateTokens()
        => (Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
            Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)));

    public override string ToString() => $"BrowserSession: {OwnerId}";
}
