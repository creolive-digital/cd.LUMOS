namespace Lumos.Cloud;

/// <summary>Bounded, synchronized in-memory browser sessions; no token logging.</summary>
internal sealed class BrowserSessionStore(TimeProvider clock)
{
    private readonly object _gate = new();
    private readonly Dictionary<string, (BrowserSession Session, DateTimeOffset Access)> _sessions = new(StringComparer.Ordinal);
    internal static readonly TimeSpan IdleTimeout = TimeSpan.FromHours(2);
    /// <summary>Creates a random 24-hour session, evicting expired entries; capacity 16.</summary>
    internal BrowserSession? Create(string ownerId, Guid? userId = null)
    {
        lock (_gate)
        {
            var now = clock.GetUtcNow();
            foreach (var pair in _sessions.ToArray())
                if (pair.Value.Session.IsExpired(now) || now - pair.Value.Access >= IdleTimeout) _sessions.Remove(pair.Key);
            if (_sessions.Count >= 16) return null;
            var (id, token) = BrowserSession.GenerateTokens();
            var session = new BrowserSession(id, ownerId, token, now, now.AddHours(24), userId);
            _sessions.Add(id, (session, now));
            return session;
        }
    }
    /// <summary>Validates expiry and refreshes idle access atomically with revocation.</summary>
    internal BrowserSession? Get(string sessionId)
    {
        lock (_gate)
        {
            if (!_sessions.TryGetValue(sessionId, out var entry)) return null;
            var now = clock.GetUtcNow();
            if (entry.Session.IsExpired(now) || now - entry.Access >= IdleTimeout) { _sessions.Remove(sessionId); return null; }
            _sessions[sessionId] = (entry.Session, now);
            return entry.Session;
        }
    }
    /// <summary>Returns true when the session exists and is not expired or idle-timed-out, without refreshing the idle timer.</summary>
    internal bool IsActive(string sessionId)
    {
        lock (_gate)
        {
            if (!_sessions.TryGetValue(sessionId, out var entry)) return false;
            var now = clock.GetUtcNow();
            return !entry.Session.IsExpired(now) && now - entry.Access < IdleTimeout;
        }
    }
    /// <summary>Revokes one session; cannot be resurrected by a concurrent read.</summary>
    internal void Remove(string sessionId) { lock (_gate) _sessions.Remove(sessionId); }
}
