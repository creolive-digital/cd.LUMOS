namespace Lumos.Windows.SessionBridge;

/// <summary>
/// No-op implementation used when the Agent runs as a child process of the Desktop app
/// (interactive mode). In this mode capabilities execute directly in the user session and
/// do not need a bridge. IsAvailable is intentionally false so capabilities fall through
/// to their direct implementation path.
/// </summary>
public sealed class NullSessionBridge : ISessionBridge
{
    public static readonly NullSessionBridge Instance = new();

    public bool IsAvailable => false;

    public Task<byte[]> CaptureScreenAsync(int displayIndex, int maxWidth, int quality, CancellationToken ct)
        => Task.FromException<byte[]>(new InvalidOperationException("Bridge unavailable in interactive mode."));

    public Task<string> LaunchApplicationAsync(string executable, string arguments, CancellationToken ct)
        => Task.FromException<string>(new InvalidOperationException("Bridge unavailable in interactive mode."));
}
