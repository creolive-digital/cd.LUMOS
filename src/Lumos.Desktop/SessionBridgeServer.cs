using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using ImagingEncoder = System.Drawing.Imaging.Encoder;

namespace Lumos.Desktop;

/// <summary>
/// Named pipe server that serves desktop-session operations (screen capture, application launch)
/// to the Lumos.Agent Windows Service which runs as NetworkService with no interactive desktop.
///
/// Pipe name: \\.\pipe\LUMOS.SessionBridge
/// Protocol:  one UTF-8 JSON request line, one UTF-8 JSON response line per connection.
/// Security:  Windows default named pipe DACL (Authenticated Users read+write).
///            After accept, identity is verified via RunAsClient: only NetworkService,
///            SYSTEM, and Administrators are permitted to issue requests.
///            All other connections are silently dropped before any operation executes.
/// </summary>
internal sealed class SessionBridgeServer : IDisposable
{
    internal const string PipeName = "LUMOS.SessionBridge";

    private readonly CancellationTokenSource _cts = new();

    public void Start()
        => Task.Run(() => AcceptLoopAsync(_cts.Token));

    public void Dispose()
    {
        _cts.Cancel();
        _cts.Dispose();
    }

    private async Task AcceptLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            NamedPipeServerStream? pipe = null;
            try
            {
                // NamedPipeServerStream with no PipeSecurity → Windows default DACL, which
                // grants Authenticated Users (including NetworkService) read+write access.
                pipe = new NamedPipeServerStream(
                    PipeName,
                    PipeDirection.InOut,
                    NamedPipeServerStream.MaxAllowedServerInstances,
                    PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous);
                await pipe.WaitForConnectionAsync(ct);
                // Dispatch each connection; immediately recreate the listener.
                var connectedPipe = pipe;
                pipe = null;
                _ = Task.Run(() => HandleConnectionAsync(connectedPipe, ct), ct);
            }
            catch (OperationCanceledException) { break; }
            catch { /* log and continue */ }
            finally { pipe?.Dispose(); }
        }
    }

    private static async Task HandleConnectionAsync(NamedPipeServerStream pipe, CancellationToken ct)
    {
        await using (pipe)
        {
            // Verify caller identity before processing any request.
            if (!IsAuthorizedClient(pipe)) return;

            try
            {
                using var reader = new StreamReader(pipe, Encoding.UTF8, leaveOpen: true);
                using var writer = new StreamWriter(pipe, Encoding.UTF8, leaveOpen: true) { AutoFlush = true };

                var line = await reader.ReadLineAsync(ct);
                if (string.IsNullOrEmpty(line)) return;

                var req = JsonSerializer.Deserialize<BridgeRequest>(line);
                if (req is null) { await WriteErrorAsync(writer, "Invalid request", ct); return; }

                var result = await DispatchAsync(req, ct);
                await writer.WriteLineAsync(JsonSerializer.Serialize(new BridgeResponse(true, result, null)));
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                try
                {
                    using var w = new StreamWriter(pipe, Encoding.UTF8, leaveOpen: true) { AutoFlush = true };
                    await WriteErrorAsync(w, ex.Message, ct);
                }
                catch { }
            }
        }
    }

    // Allowed SIDs: NetworkService (S-1-5-20), SYSTEM (S-1-5-18).
    // Administrators are also permitted so the Desktop owner can test with admin tooling.
    private static readonly SecurityIdentifier[] _allowedSids =
    [
        new("S-1-5-20"),  // NT AUTHORITY\NetworkService
        new("S-1-5-18"),  // NT AUTHORITY\SYSTEM
    ];

    private static bool IsAuthorizedClient(NamedPipeServerStream pipe)
    {
        try
        {
            bool allowed = false;
            pipe.RunAsClient(() =>
            {
                using var identity = WindowsIdentity.GetCurrent();
                var user = identity.User;
                if (user is not null && Array.Exists(_allowedSids, s => s.Equals(user)))
                {
                    allowed = true;
                    return;
                }
                // Also allow Administrators for local testing.
                allowed = new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
            });
            return allowed;
        }
        catch { return false; }
    }

    private static Task WriteErrorAsync(StreamWriter writer, string message, CancellationToken ct)
        => writer.WriteLineAsync(
               JsonSerializer.Serialize(new BridgeResponse(false, null, message)).AsMemory(), ct);

    private static async Task<object?> DispatchAsync(BridgeRequest req, CancellationToken ct) =>
        req.Type switch
        {
            "screen.capture" => await CaptureScreenAsync(req, ct),
            "apps.launch"    => await LaunchApplicationAsync(req, ct),
            _ => throw new NotSupportedException($"Unknown bridge request type: {req.Type}")
        };

    // --- screen.capture ---

    private static Task<string> CaptureScreenAsync(BridgeRequest req, CancellationToken ct)
    {
        req.Args.TryGetValue("displayIndex", out var diObj);
        req.Args.TryGetValue("maxWidth",     out var mwObj);
        req.Args.TryGetValue("quality",      out var qObj);

        static int Parse(object? v, int def) =>
            v is JsonElement je && je.TryGetInt32(out var i) ? i : def;

        var displayIndex = Parse(diObj, 0);
        var maxWidth     = Math.Clamp(Parse(mwObj, 1920), 100, 2560);
        var quality      = Math.Clamp(Parse(qObj,   70),  20,   95);

        return Task.Run(() =>
        {
            var screens = System.Windows.Forms.Screen.AllScreens
                .Select(s => new Rectangle(s.Bounds.X, s.Bounds.Y, s.Bounds.Width, s.Bounds.Height))
                .ToList();
            if (screens.Count == 0) screens.Add(new Rectangle(0, 0, 1920, 1080));
            if (displayIndex >= screens.Count)
                throw new InvalidOperationException($"Display {displayIndex} not found ({screens.Count} available).");

            var bounds = screens[displayIndex];
            using var bmp = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
                g.CopyFromScreen(bounds.Location, System.Drawing.Point.Empty, bounds.Size);

            Bitmap output = bmp;
            bool scaled = false;
            if (bounds.Width > maxWidth)
            {
                var ratio = (double)maxWidth / bounds.Width;
                output = new Bitmap(bmp, new System.Drawing.Size(maxWidth, (int)(bounds.Height * ratio)));
                scaled = true;
            }
            try
            {
                using var ms = new MemoryStream();
                var ep = new EncoderParameters(1);
                ep.Param[0] = new EncoderParameter(ImagingEncoder.Quality, (long)quality);
                var codec = ImageCodecInfo.GetImageEncoders().First(e => e.FormatID == ImageFormat.Jpeg.Guid);
                output.Save(ms, codec, ep);
                return Convert.ToBase64String(ms.ToArray());
            }
            finally { if (scaled) output.Dispose(); }
        }, ct);
    }

    // --- apps.launch ---

    private static Task<string> LaunchApplicationAsync(BridgeRequest req, CancellationToken ct)
    {
        req.Args.TryGetValue("executable", out var exeObj);
        req.Args.TryGetValue("arguments",  out var argsObj);
        var exe  = (exeObj  as JsonElement?)?.GetString() ?? string.Empty;
        var args = (argsObj as JsonElement?)?.GetString() ?? string.Empty;
        if (string.IsNullOrEmpty(exe)) throw new ArgumentException("executable is required.");

        return Task.Run<string>(() =>
        {
            var psi = new System.Diagnostics.ProcessStartInfo(exe)
            { UseShellExecute = true, CreateNoWindow = false };
            if (!string.IsNullOrWhiteSpace(args)) psi.Arguments = args;
            var proc = System.Diagnostics.Process.Start(psi);
            return JsonSerializer.Serialize(new { launched = proc is not null, pid = proc?.Id });
        }, ct);
    }

    // --- protocol records ---

    private sealed record BridgeRequest(
        [property: JsonPropertyName("type")] string Type,
        [property: JsonPropertyName("args")] Dictionary<string, object> Args);

    private sealed record BridgeResponse(
        [property: JsonPropertyName("ok")]     bool    Ok,
        [property: JsonPropertyName("result")] object? Result,
        [property: JsonPropertyName("error")]  string? Error);
}
