namespace Lumos.Windows.SessionBridge;

/// <summary>
/// Abstracts desktop-session operations needed by capabilities that require an interactive
/// user session (screen capture, application launch). When the Agent runs as a Windows
/// Service (NetworkService), these operations are routed via a named pipe to the Desktop
/// app running in the interactive session. When the Agent runs as a child process of the
/// Desktop, the null implementation is used and capabilities execute directly.
/// </summary>
public interface ISessionBridge
{
    /// <summary>True when a Desktop session helper is connected and ready.</summary>
    bool IsAvailable { get; }

    /// <summary>Captures the specified display and returns a JPEG-encoded byte array.</summary>
    Task<byte[]> CaptureScreenAsync(int displayIndex, int maxWidth, int quality, CancellationToken ct);

    /// <summary>Launches the specified executable in the interactive session.</summary>
    Task<string> LaunchApplicationAsync(string executable, string arguments, CancellationToken ct);
}
