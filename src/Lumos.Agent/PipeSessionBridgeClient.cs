using System.IO.Pipes;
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
    /// Probe the pipe server to confirm the Desktop app is reachable.
    /// Called once at startup from the Agent; failures are non-fatal.
    /// </summary>
    public async Task ProbeAsync(CancellationToken ct)
    {
        try
        {
            using var pipe = new NamedPipeClientStream(".", PipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
            await pipe.ConnectAsync(ConnectTimeoutMs, ct);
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
        var resp = await SendAsync(req, ct);
        if (!resp.Ok)
            throw new InvalidOperationException(resp.Error ?? "Bridge capture failed.");

        var b64 = resp.Result as string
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
        var resp = await SendAsync(req, ct);
        if (!resp.Ok)
            throw new InvalidOperationException(resp.Error ?? "Bridge launch failed.");
        return resp.Result as string ?? "{}";
    }

    private static async Task<BridgeResponse> SendAsync(BridgeRequest request, CancellationToken ct)
    {
        using var pipe = new NamedPipeClientStream(".", PipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
        await pipe.ConnectAsync(ConnectTimeoutMs, ct);

        using var writer = new StreamWriter(pipe, Encoding.UTF8, leaveOpen: true) { AutoFlush = true };
        using var reader = new StreamReader(pipe, Encoding.UTF8, leaveOpen: true);

        var json = JsonSerializer.Serialize(request);
        await writer.WriteLineAsync(json);

        var line = await reader.ReadLineAsync(ct);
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
        [property: JsonPropertyName("result")] object? Result,
        [property: JsonPropertyName("error")]  string? Error);
}
