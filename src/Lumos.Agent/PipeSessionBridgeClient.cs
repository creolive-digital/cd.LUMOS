using System.IO.Pipes;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Lumos.Windows.SessionBridge;

namespace Lumos.Agent;

/// <summary>
/// Named pipe client that routes desktop-session operations (screen capture, app launch)
/// to the SessionBridgeServer running inside the LUMOS Desktop application.
/// Used when the Agent runs as a Windows Service (NetworkService) which has no access
/// to the interactive desktop.
/// Pipe name: \\.\pipe\LUMOS.SessionBridge
/// Protocol: newline-delimited UTF-8 JSON — one request line, one response line.
/// </summary>
internal sealed class PipeSessionBridgeClient : ISessionBridge
{
    internal const string PipeName = "LUMOS.SessionBridge";
    private const int ConnectTimeoutMs = 5_000;

    private volatile bool _available;

    public bool IsAvailable => _available;

    /// <summary>
    /// Start a background loop that probes the bridge every 30 seconds.
    /// Updates IsAvailable so callers automatically see the bridge recover after Desktop restarts.
    /// </summary>
    public void StartReconnectLoop(CancellationToken ct)
    {
        _ = Task.Run(async () =>
        {
            await ProbeAsync(ct).ConfigureAwait(false);
            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30));
            try
            {
                while (await timer.WaitForNextTickAsync(ct).ConfigureAwait(false))
                    await ProbeAsync(ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException) { }
        }, ct);
    }

    /// <summary>
    /// Probe the pipe server once to confirm the Desktop app is reachable.
    /// Updates IsAvailable; failures are non-fatal.
    /// </summary>
    public async Task ProbeAsync(CancellationToken ct)
    {
        try
        {
            using var pipe = new NamedPipeClientStream(
                ".", PipeName, PipeDirection.InOut,
                PipeOptions.Asynchronous, TokenImpersonationLevel.Identification);
            await pipe.ConnectAsync(ConnectTimeoutMs, ct).ConfigureAwait(false);
            _available = true;
        }
        catch { _available = false; }
    }

    public async Task<byte[]> CaptureScreenAsync(int displayIndex, int maxWidth, int quality, CancellationToken ct)
    {
        var req = new BridgeRequest("screen.capture", new Dictionary<string, object>
        {
            ["displayIndex"] = displayIndex,
            ["maxWidth"]     = maxWidth,
            ["quality"]      = quality,
        });
        var resp = await SendAsync(req, ct).ConfigureAwait(false);
        if (!resp.Ok)
            throw new InvalidOperationException(resp.Error ?? "Bridge capture failed.");

        var b64 = resp.Result?.GetString()
            ?? throw new InvalidOperationException("Bridge returned unexpected result type.");
        return Convert.FromBase64String(b64);
    }

    public async Task<string> LaunchApplicationAsync(string executable, string arguments, CancellationToken ct)
    {
        var req = new BridgeRequest("apps.launch", new Dictionary<string, object>
        {
            ["executable"] = executable,
            ["arguments"]  = arguments,
        });
        var resp = await SendAsync(req, ct).ConfigureAwait(false);
        if (!resp.Ok)
            throw new InvalidOperationException(resp.Error ?? "Bridge launch failed.");
        return resp.Result?.GetString() ?? "{}";
    }

    private static async Task<BridgeResponse> SendAsync(BridgeRequest request, CancellationToken ct)
    {
        using var pipe = new NamedPipeClientStream(
            ".", PipeName, PipeDirection.InOut,
            PipeOptions.Asynchronous, TokenImpersonationLevel.Identification);
        await pipe.ConnectAsync(ConnectTimeoutMs, ct).ConfigureAwait(false);

        using var writer = new StreamWriter(pipe, Encoding.UTF8, leaveOpen: true) { AutoFlush = true };
        using var reader = new StreamReader(pipe, Encoding.UTF8, leaveOpen: true);

        await writer.WriteLineAsync(JsonSerializer.Serialize(request)).ConfigureAwait(false);

        var line = await reader.ReadLineAsync(ct).ConfigureAwait(false);
        if (string.IsNullOrEmpty(line))
            throw new InvalidOperationException("Bridge returned empty response.");

        return JsonSerializer.Deserialize<BridgeResponse>(line)
            ?? throw new InvalidOperationException("Bridge returned unparseable response.");
    }

    private sealed record BridgeRequest(
        [property: JsonPropertyName("type")]   string Type,
        [property: JsonPropertyName("args")]   Dictionary<string, object> Args);

    private sealed record BridgeResponse(
        [property: JsonPropertyName("ok")]     bool Ok,
        [property: JsonPropertyName("result")] JsonElement? Result,
        [property: JsonPropertyName("error")]  string? Error);
}
