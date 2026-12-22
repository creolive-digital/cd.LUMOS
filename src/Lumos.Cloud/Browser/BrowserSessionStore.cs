using System.Collections.Concurrent;

namespace Lumos.Cloud;

/// <summary>Bounded in-memory browser session registry. Thread-safe; never retains session IDs in logs.</summary>
internal sealed class BrowserSessionStore(TimeProvider clock)
{
    private const int MaxSessions = 16;
    private static readonly TimeSpan SessionDuration = TimeSpan.FromHours(24);
    internal static readonly TimeSpan IdleTimeout = TimeSpan.FromHours(2);

    private readonly ConcurrentDictionary<string, BrowserSession> _sessions = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, DateTimeOffset> _lastAccess = new(StringComparer.Ordinal);

    /// <summary>Creates a new session with a fresh random ID (session fixation prevention). Returns null at capacity.</summary>
    internal BrowserSession? Create(string ownerId)
    {
        var now = clock.GetUtcNow();
        // Evict expired and idle sessions before capacity check.
        foreach (var key in _sessions.Keys.ToArray())
        {
            if (!_sessions.TryGetValue(key, out var s)) continue;
            var idle = _lastAccess.TryGetValue(key, out var la) && now - la > IdleTimeout;
            if (s.IsExpired(now) || idle) { _sessions.TryRemove(key, out _); _lastAccess.TryRemove(key, out _); }
        }
        if (_sessions.Count >= MaxSessions) return null;
        var (sessionId, token) = BrowserSession.GenerateTokens();
        var session = new BrowserSession(sessionId, ownerId, token, now, now.Add(SessionDuration));
        _sessions[sessionId] = session;
        _lastAccess[sessionId] = now;
        return session;
    }

    /// <summary>Returns a valid session or null if unknown, expired or idle. Updates last-access on success.</summary>
    internal BrowserSession? Get(string sessionId)
    {
        if (!_sessions.TryGetValue(sessionId, out var session)) return null;
        var now = clock.GetUtcNow();
        if (session.IsExpired(now)) { _sessions.TryRemove(sessionId, out _); _lastAccess.TryRemove(sessionId, out _); return null; }
        if (_lastAccess.TryGetValue(sessionId, out var lastAccess) && now - lastAccess > IdleTimeout)
        {
            _sessions.TryRemove(sessionId, out _); _lastAccess.TryRemove(sessionId, out _); return null;
        }
        _lastAccess[sessionId] = now;
        return session;
    }

    internal void Remove(string sessionId) { _sessions.TryRemove(sessionId, out _); _lastAccess.TryRemove(sessionId, out _); }
}
