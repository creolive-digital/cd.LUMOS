namespace Lumos.Cloud;

/// <summary>Bounded registry of active live voice sessions; enforces per-instance concurrency limits.</summary>
internal sealed class VoiceSessionCoordinator : IDisposable
{
    private readonly int _maxSessions;
    private readonly HashSet<Guid> _activeSessions = [];
    private readonly object _lock = new();
    private bool _disposed;

    /// <summary>Creates a coordinator with a maximum session count (1–10).</summary>
    internal VoiceSessionCoordinator(int maxSessions = 2)
    {
        if (maxSessions is < 1 or > 10) throw new ArgumentOutOfRangeException(nameof(maxSessions));
        _maxSessions = maxSessions;
    }

    /// <summary>Tries to register a new session slot.
    /// Returns false and leaves <paramref name="sessionId"/> empty when capacity is reached or disposed.</summary>
    internal bool TryStart(out Guid sessionId)
    {
        sessionId = Guid.Empty;
        lock (_lock)
        {
            if (_disposed || _activeSessions.Count >= _maxSessions) return false;
            sessionId = Guid.NewGuid();
            _activeSessions.Add(sessionId);
            return true;
        }
    }

    /// <summary>Releases a session slot; safe to call after expiry, disconnect or error.</summary>
    internal void Release(Guid sessionId)
    {
        lock (_lock) { _activeSessions.Remove(sessionId); }
    }

    /// <summary>Returns the current active session count.</summary>
    internal int ActiveCount { get { lock (_lock) { return _activeSessions.Count; } } }

    /// <inheritdoc />
    public void Dispose()
    {
        lock (_lock) { _disposed = true; _activeSessions.Clear(); }
    }
}
