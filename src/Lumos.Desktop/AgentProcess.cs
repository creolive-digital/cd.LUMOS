using System.Diagnostics;
using System.IO;

namespace Lumos.Desktop;

/// <summary>Manages the Lumos.Agent background process. Restarts on unexpected exit.</summary>
internal sealed class AgentProcess : IDisposable
{
    private readonly LumosSettings _settings;
    private Process? _process;
    private volatile bool _stopping;

    public AgentProcess(LumosSettings settings)
    {
        _settings = settings;
    }

    public bool IsRunning => _process is { HasExited: false };

    public string? AgentExePath
    {
        get
        {
            // Look for Lumos.Agent.exe alongside this executable first.
            var exeDir = Path.GetDirectoryName(Environment.ProcessPath) ?? ".";
            var adjacent = Path.Combine(exeDir, "Lumos.Agent.exe");
            if (File.Exists(adjacent)) return adjacent;
            // Also check the sub-directory (installer layout).
            var subDir = Path.Combine(exeDir, "Agent", "Lumos.Agent.exe");
            if (File.Exists(subDir)) return subDir;
            return null;
        }
    }

    public void Start()
    {
        if (IsRunning) return;
        var exePath = AgentExePath;
        if (exePath is null) return;

        var token = _settings.LoadToken();
        if (string.IsNullOrEmpty(token)) return;

        _stopping = false;
        LaunchAgent(exePath, token);
    }

    private void LaunchAgent(string exePath, string token)
    {
        var info = new ProcessStartInfo
        {
            FileName = exePath,
            CreateNoWindow = true,
            UseShellExecute = false,
        };
        // Pass credentials via environment (never command-line args — visible in Task Manager).
        info.Environment["LUMOS_CLOUD_URL"] = _settings.ServerUrl ?? "http://127.0.0.1:5140";
        info.Environment["LUMOS_DEVICE_TOKEN"] = token;
        info.Environment["LUMOS_DEVICE_ID"] = _settings.DeviceId ?? string.Empty;
        // Clear owner token to prevent accidental privilege escalation.
        info.Environment["LUMOS_OWNER_TOKEN"] = string.Empty;
        info.Environment["LUMOS_DEVICE_TOKENS"] = string.Empty;

        _process = Process.Start(info);
        if (_process is not null)
        {
            _process.EnableRaisingEvents = true;
            _process.Exited += OnProcessExited;
        }
    }

    private void OnProcessExited(object? sender, EventArgs e)
    {
        if (_stopping) return;
        // Restart after a brief delay (avoid tight restart loops on config errors).
        Task.Delay(TimeSpan.FromSeconds(5)).ContinueWith(_ =>
        {
            if (!_stopping)
            {
                var exePath = AgentExePath;
                var token = _settings.LoadToken();
                if (exePath is not null && token is not null)
                    LaunchAgent(exePath, token);
            }
        });
    }

    public void Stop()
    {
        _stopping = true;
        try { _process?.Kill(entireProcessTree: true); } catch { }
        try { _process?.WaitForExit(2000); } catch { }
        _process?.Dispose();
        _process = null;
    }

    public void Dispose() => Stop();
}
