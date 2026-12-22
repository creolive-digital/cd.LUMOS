using System.Collections.Concurrent;

namespace Lumos.Cloud;

/// <summary>Bounded in-memory browser session registry. Thread-safe; never retains session IDs in logs.</summary>
internal sealed class BrowserSessionStore(TimeProvider clock)
{
    private const int MaxSessions = 16;
    private static readonly TimeSpan SessionDuration = TimeSpan.FromHours(24);

    private readonly ConcurrentDictionary<string, BrowserSession> _sessions = new(StringComparer.Ordinal);

    /// <summary>Creates a new session with a fresh random ID (session fixation prevention). Returns null at capacity.</summary>
    internal BrowserSession? Create(string ownerId)
    {
        var now = clock.GetUtcNow();
        // Evict expired sessions before capacity check.
        foreach (var key in _sessions.Keys.ToArray())
            if (_sessions.TryGetValue(key, out var s) && s.IsExpired(now))
                _sessions.TryRemove(key, out _);
        if (_sessions.Count >= MaxSessions) return null;
        var (sessionId, token) = BrowserSession.GenerateTokens();
        var session = new BrowserSession(sessionId, ownerId, token, now, now.Add(SessionDuration));
        _sessions[sessionId] = session;
        return session;
    }

    /// <summary>Returns a valid session or null if unknown or expired.</summary>
    internal BrowserSession? Get(string sessionId)
    {
        if (!_sessions.TryGetValue(sessionId, out var session)) return null;
        if (session.IsExpired(clock.GetUtcNow())) { _sessions.TryRemove(sessionId, out _); return null; }
        return session;
    }

    internal void Remove(string sessionId) => _sessions.TryRemove(sessionId, out _);
}
