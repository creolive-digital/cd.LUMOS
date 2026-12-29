using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.ServiceProcess;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Lumos.Desktop;

/// <summary>
/// Manages the Lumos.Agent background process.
/// When the Windows Service "LUMOS Agent" is installed, uses ServiceController to
/// start/stop/monitor it and writes credentials to %ProgramData%\LUMOS\service\.
/// Falls back to spawning a child process when the service is not present.
/// </summary>
internal sealed class AgentProcess : IDisposable
{
    private const string ServiceName = "LUMOS Agent";

    private readonly LumosSettings _settings;
    private Process? _process;
    private volatile bool _stopping;
    private bool _usingService;

    public AgentProcess(LumosSettings settings)
    {
        _settings = settings;
    }

    public bool IsRunning
    {
        get
        {
            if (_usingService) return IsServiceRunning();
            return _process is { HasExited: false };
        }
    }

    public string? AgentExePath
    {
        get
        {
            var exeDir = Path.GetDirectoryName(Environment.ProcessPath) ?? ".";
            var adjacent = Path.Combine(exeDir, "Lumos.Agent.exe");
            if (File.Exists(adjacent)) return adjacent;
            var subDir = Path.Combine(exeDir, "Agent", "Lumos.Agent.exe");
            if (File.Exists(subDir)) return subDir;
            return null;
        }
    }

    public void Start()
    {
        if (IsRunning) return;

        var token = _settings.LoadToken();
        if (string.IsNullOrEmpty(token)) return;

        // Write credentials for the service (also used if service falls back to child process).
        WriteServiceConfig(token);

        _stopping = false;

        // Prefer the Windows Service when it is installed.
        if (IsServiceInstalled())
        {
            _usingService = true;
            StartService();
        }
        else
        {
            _usingService = false;
            var exePath = AgentExePath;
            if (exePath is null) return;
            LaunchAgent(exePath, token);
        }
    }

    // --- Windows Service helpers ---

    private static bool IsServiceInstalled()
    {
        try
        {
            using var sc = new ServiceController(ServiceName);
            _ = sc.Status; // throws InvalidOperationException if not found
            return true;
        }
        catch { return false; }
    }

    private static bool IsServiceRunning()
    {
        try
        {
            using var sc = new ServiceController(ServiceName);
            return sc.Status == ServiceControllerStatus.Running;
        }
        catch { return false; }
    }

    private static void StartService()
    {
        try
        {
            using var sc = new ServiceController(ServiceName);
            if (sc.Status != ServiceControllerStatus.Running &&
                sc.Status != ServiceControllerStatus.StartPending)
                sc.Start();
        }
        catch { /* logged by callers */ }
    }

    private static void StopService()
    {
        try
        {
            using var sc = new ServiceController(ServiceName);
            if (sc.Status == ServiceControllerStatus.Running)
                sc.Stop();
        }
        catch { }
    }

    private void WriteServiceConfig(string token)
    {
        try
        {
            var dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                "LUMOS", "service");
            Directory.CreateDirectory(dir);

            var cfg = new { cloudUrl = _settings.ServerUrl ?? "http://127.0.0.1:5140", deviceId = _settings.DeviceId ?? "" };
            File.WriteAllText(Path.Combine(dir, "agent-config.json"),
                JsonSerializer.Serialize(cfg, new JsonSerializerOptions { WriteIndented = true }));

            var tokenBytes = Encoding.UTF8.GetBytes(token);
            var encrypted  = ProtectedData.Protect(tokenBytes, null, DataProtectionScope.LocalMachine);
            File.WriteAllBytes(Path.Combine(dir, "agent-token.bin"), encrypted);
        }
        catch { /* non-fatal — service config is best-effort */ }
    }

    // --- Child process helpers ---

    private void LaunchAgent(string exePath, string token)
    {
        var info = new ProcessStartInfo
        {
            FileName = exePath,
            CreateNoWindow = true,
            UseShellExecute = false,
        };
        // Pass credentials via environment (never command-line args — visible in Task Manager).
        info.Environment["LUMOS_CLOUD_URL"]    = _settings.ServerUrl ?? "http://127.0.0.1:5140";
        info.Environment["LUMOS_DEVICE_TOKEN"] = token;
        info.Environment["LUMOS_DEVICE_ID"]    = _settings.DeviceId ?? string.Empty;
        // Clear owner token to prevent accidental privilege escalation.
        info.Environment["LUMOS_OWNER_TOKEN"]    = string.Empty;
        info.Environment["LUMOS_DEVICE_TOKENS"]  = string.Empty;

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
        Task.Delay(TimeSpan.FromSeconds(5)).ContinueWith(_ =>
        {
            if (!_stopping)
            {
                var exePath = AgentExePath;
                var token   = _settings.LoadToken();
                if (exePath is not null && token is not null)
                    LaunchAgent(exePath, token);
            }
        });
    }

    public void Stop()
    {
        _stopping = true;
        if (_usingService)
            StopService();
        try { _process?.Kill(entireProcessTree: true); } catch { }
        try { _process?.WaitForExit(2000); } catch { }
        _process?.Dispose();
        _process = null;
    }

    public void Dispose() => Stop();
}
