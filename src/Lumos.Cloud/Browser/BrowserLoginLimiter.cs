using System.Collections.Concurrent;

namespace Lumos.Cloud;

/// <summary>IP-based sliding-window rate limiter for browser login; never reveals credential state to callers.</summary>
internal sealed class BrowserLoginLimiter(TimeProvider clock)
{
    private const int MaxAttempts = 5;
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(15);

    private readonly ConcurrentDictionary<string, List<DateTimeOffset>> _attempts = new(StringComparer.Ordinal);

    /// <summary>Records a login attempt for the IP. Returns false if the window is full.</summary>
    internal bool TryRecord(string ip)
    {
        var now = clock.GetUtcNow();
        var list = _attempts.GetOrAdd(ip, _ => []);
        lock (list)
        {
            list.RemoveAll(t => now - t > Window);
            if (list.Count >= MaxAttempts) return false;
            list.Add(now);
            return true;
        }
    }

    /// <summary>Clears the IP's attempt history on successful authentication.</summary>
    internal void ResetOnSuccess(string ip) => _attempts.TryRemove(ip, out _);
}
