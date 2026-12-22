using System.Collections.Concurrent;
using System.Security.Cryptography;

namespace Lumos.Cloud;

/// <summary>Short-lived single-use pre-login antiforgery tokens (10-minute TTL, max 100 pending).</summary>
internal sealed class BrowserPreAuthStore(TimeProvider clock)
{
    private const int MaxTokens = 100;
    private static readonly TimeSpan TokenLifetime = TimeSpan.FromMinutes(10);
    private readonly ConcurrentDictionary<string, DateTimeOffset> _tokens = new(StringComparer.Ordinal);

    /// <summary>Generates a fresh pre-auth token. Returns null at capacity.</summary>
    internal string? Generate()
    {
        var now = clock.GetUtcNow();
        // Evict expired tokens before capacity check.
        foreach (var key in _tokens.Keys.ToArray())
            if (_tokens.TryGetValue(key, out var e) && e <= now) _tokens.TryRemove(key, out _);
        if (_tokens.Count >= MaxTokens) return null;
        var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        _tokens[token] = now.Add(TokenLifetime);
        return token;
    }

    /// <summary>Removes and validates a pre-auth token. Returns false if unknown, expired, or empty.</summary>
    internal bool Consume(string? token)
    {
        if (string.IsNullOrEmpty(token)) return false;
        if (!_tokens.TryRemove(token, out var expiry)) return false;
        return expiry > clock.GetUtcNow();
    }
}
