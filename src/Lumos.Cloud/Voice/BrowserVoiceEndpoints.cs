using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using Lumos.Brain;
using Microsoft.AspNetCore.Authentication;

namespace Lumos.Cloud;

/// <summary>Browser voice WebSocket proxy; bridges browser audio to Gemini Live via authenticated session.</summary>
internal static class BrowserVoiceEndpoints
{
    // Max binary PCM audio chunk from browser (~1 s at 16kHz 16-bit mono)
    private const int MaxAudioChunkBytes = 32768;
    // Max JSON control message length
    private const int MaxControlMessageBytes = 1024;
    // Timeout for receiving the initial "start" control message after WebSocket is accepted
    private static readonly TimeSpan StartTimeout = TimeSpan.FromSeconds(15);
    // How often to poll BrowserSessionStore during an active voice session for logout/expiry detection.
    // Exposed as internal so tests can reduce it to a few milliseconds without slowing down the suite.
    internal static TimeSpan SessionRevocationCheckInterval = TimeSpan.FromSeconds(5);

    /// <summary>Maps the voice WebSocket endpoint when both browser auth and Live client are configured.</summary>
    internal static void Map(WebApplication app)
    {
        // Auth is handled inside the handler; WebSocket upgrade requests cannot carry Authorization headers
        // from browsers so we validate the session cookie manually.
        app.Map("/api/browser/voice/session", HandleVoiceSessionAsync).AllowAnonymous();
    }

    private static async Task HandleVoiceSessionAsync(HttpContext context)
    {
        context.Response.Headers.CacheControl = "no-store";
        var opts = context.RequestServices.GetRequiredService<BrowserGatewayOptions>();

        // Enforce HTTPS-only on the browser port.
        if (!opts.HasBrowserPort || !context.Request.IsHttps || context.Connection.LocalPort != opts.BrowserPort)
        {
            context.Response.StatusCode = 403;
            return;
        }

        // For WebSocket upgrade requests the browser always sends an Origin header.
        // A missing or mismatched Origin on a WebSocket upgrade indicates a non-browser client
        // attempting to bypass same-origin policy, so reject it explicitly.
        // Plain HTTP requests (which may omit Origin for same-origin navigations) fall through to
        // the standard IsValidOrigin check which allows an absent header.
        var isWebSocketUpgrade = context.Request.Headers.TryGetValue("Upgrade", out var upgradeHeader)
            && upgradeHeader.ToString().Contains("websocket", StringComparison.OrdinalIgnoreCase);
        if (isWebSocketUpgrade ? !opts.IsValidExplicitOrigin(context) : !opts.IsValidOrigin(context))
        {
            context.Response.StatusCode = 403;
            return;
        }

        // Manual cookie authentication (browser WebSocket upgrades cannot carry bearer tokens).
        var authResult = await context.AuthenticateAsync(BrowserAuthenticationHandler.SchemeName);
        if (!authResult.Succeeded || authResult.Principal?.IsInRole("BrowserOwner") != true)
        {
            context.Response.StatusCode = 401;
            return;
        }

        if (!context.WebSockets.IsWebSocketRequest)
        {
            context.Response.StatusCode = 400;
            return;
        }

        var coordinator = context.RequestServices.GetService<VoiceSessionCoordinator>();
        var liveFactory = context.RequestServices.GetService<IGeminiLiveClientFactory>();

        if (coordinator is null || liveFactory is null || !liveFactory.IsConfigured)
        {
            context.Response.StatusCode = 503;
            return;
        }

        if (!coordinator.TryStart(out var sessionId))
        {
            context.Response.StatusCode = 503;
            return;
        }

        // Extract the browser session ID so we can watch for logout or expiry during the voice session.
        var browserSessionId = authResult.Principal!.FindFirst("session-id")?.Value;
        var sessionStore = context.RequestServices.GetService<BrowserSessionStore>();

        using var browser = await context.WebSockets.AcceptWebSocketAsync();
        try
        {
            // Watch for browser session revocation (logout/expiry) independently of the WebSocket lifetime.
            // When the browser session is gone the voice proxy should stop even if the WebSocket is still open.
            using var sessionExpiryCts = new CancellationTokenSource();
            if (browserSessionId is not null && sessionStore is not null)
            {
                _ = WatchSessionAsync(sessionStore, browserSessionId, context.RequestAborted, sessionExpiryCts);
            }
            using var voiceCts = CancellationTokenSource.CreateLinkedTokenSource(
                context.RequestAborted, sessionExpiryCts.Token);
            await RunVoiceProxyAsync(browser, liveFactory, voiceCts.Token);
        }
        finally
        {
            coordinator.Release(sessionId);
        }
    }

    /// <summary>Polls the session store and cancels <paramref name="resultCts"/> when the session is no longer active.</summary>
    private static async Task WatchSessionAsync(
        BrowserSessionStore sessions, string browserSessionId,
        CancellationToken requestAborted, CancellationTokenSource resultCts)
    {
        try
        {
            while (!requestAborted.IsCancellationRequested)
            {
                await Task.Delay(SessionRevocationCheckInterval, requestAborted);
                if (!sessions.IsActive(browserSessionId))
                {
                    // Guard against ObjectDisposedException if the proxy finished and disposed
                    // the CTS before this watcher ran — a benign race when both fire at once.
                    try { resultCts.Cancel(); } catch (ObjectDisposedException) { }
                    return;
                }
            }
        }
        catch (OperationCanceledException) { }
    }

    private static async Task RunVoiceProxyAsync(
        WebSocket browser, IGeminiLiveClientFactory factory, CancellationToken cancellation)
    {
        // Wait for the start message from the browser.
        var startConfig = await ReceiveStartMessageAsync(browser, cancellation);
        if (startConfig is null)
        {
            await SafeCloseAsync(browser, WebSocketCloseStatus.InvalidPayloadData,
                "Expected start message.", CancellationToken.None);
            return;
        }

        // Validate voice and language (simple length/char check; model validation is in GeminiLiveClientFactory).
        var voice = SafeShortString(startConfig.Voice) ?? "Kore";
        var language = SafeShortString(startConfig.Language) ?? "en-US";
        var options = new LiveSessionOptions { Voice = voice, LanguageCode = language };

        // Create Gemini Live session.
        var (status, session) = await factory.CreateSessionAsync(options, cancellation);

        if (status != LiveSessionStatus.Connected || session is null)
        {
            var code = status switch
            {
                LiveSessionStatus.AuthenticationFailed => "auth_failed",
                LiveSessionStatus.ProviderUnavailable => "provider_unavailable",
                LiveSessionStatus.Cancelled => "cancelled",
                _ => "session_error"
            };
            await SafeSendTextAsync(browser, $"{{\"type\":\"error\",\"code\":\"{code}\"}}", CancellationToken.None);
            await SafeCloseAsync(browser, WebSocketCloseStatus.InternalServerError,
                "Session setup failed.", CancellationToken.None);
            return;
        }

        await SafeSendTextAsync(browser, "{\"type\":\"ready\"}", cancellation);

        await using (session)
        {
            using var proxy = new VoiceProxy(browser, session);
            await proxy.RunAsync(cancellation);
        }

        await SafeSendTextAsync(browser, "{\"type\":\"ended\",\"reason\":\"session_complete\"}", CancellationToken.None);
        await SafeCloseAsync(browser, WebSocketCloseStatus.NormalClosure, "Session complete.", CancellationToken.None);
    }

    private static async Task<VoiceStartConfig?> ReceiveStartMessageAsync(WebSocket ws, CancellationToken cancellation)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        timeout.CancelAfter(StartTimeout);
        var buffer = new byte[MaxControlMessageBytes];
        try
        {
            var result = await ws.ReceiveAsync(buffer, timeout.Token);
            if (result.MessageType != WebSocketMessageType.Text
                || !result.EndOfMessage || result.Count > MaxControlMessageBytes) return null;

            using var doc = JsonDocument.Parse(buffer.AsMemory(0, result.Count));
            var root = doc.RootElement;
            if (!root.TryGetProperty("type", out var t) || t.GetString() != "start") return null;

            var config = new VoiceStartConfig();
            if (root.TryGetProperty("voice", out var v)) config = config with { Voice = v.GetString() };
            if (root.TryGetProperty("language", out var l)) config = config with { Language = l.GetString() };
            return config;
        }
        catch (Exception) { return null; }
    }

    private static string? SafeShortString(string? value)
    {
        if (value is null || value.Length > 64) return null;
        return value.All(c => char.IsAsciiLetterOrDigit(c) || c is '-') ? value : null;
    }

    private static ValueTask SafeSendTextAsync(WebSocket ws, string json, CancellationToken cancellation)
    {
        if (ws.State != WebSocketState.Open) return ValueTask.CompletedTask;
        var bytes = Encoding.UTF8.GetBytes(json);
        return ws.SendAsync(bytes.AsMemory(), WebSocketMessageType.Text, endOfMessage: true, cancellation);
    }

    private static async Task SafeCloseAsync(WebSocket ws, WebSocketCloseStatus status,
        string description, CancellationToken cancellation)
    {
        try
        {
            if (ws.State is WebSocketState.Open or WebSocketState.CloseReceived)
                await ws.CloseAsync(status, description, cancellation);
        }
        catch (Exception) { }
    }

    private sealed record VoiceStartConfig
    {
        internal string? Voice { get; init; }
        internal string? Language { get; init; }
    }
}

/// <summary>Bidirectional audio proxy between a browser WebSocket and a Gemini Live session.</summary>
internal sealed class VoiceProxy : IDisposable
{
    private const int MaxAudioChunkBytes = 32768;
    private const int MaxControlMessageBytes = 1024;

    private readonly WebSocket _browser;
    private readonly IGeminiLiveSession _session;
    private readonly CancellationTokenSource _lifetime = new();

    internal VoiceProxy(WebSocket browser, IGeminiLiveSession session)
    {
        _browser = browser;
        _session = session;
    }

    /// <summary>Runs both proxy directions concurrently; stops both when either finishes.</summary>
    internal async Task RunAsync(CancellationToken cancellation)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellation, _lifetime.Token);
        var browserToGemini = Task.Run(() => ForwardBrowserToGeminiAsync(linked.Token));
        var geminiToBrowser = Task.Run(() => ForwardGeminiToBrowserAsync(linked.Token));
        try
        {
            await Task.WhenAny(browserToGemini, geminiToBrowser);
        }
        finally
        {
            _lifetime.Cancel();
            // For forced cancellation (session revocation, request abort): abort the browser
            // WebSocket immediately and use a short cleanup window so the handler exits promptly.
            // The 5 s window is reserved for graceful shutdown where the proxy stops naturally.
            TimeSpan cleanupTimeout;
            if (cancellation.IsCancellationRequested)
            {
                try { _browser.Abort(); } catch (Exception) { }
                cleanupTimeout = TimeSpan.FromMilliseconds(500);
            }
            else
            {
                cleanupTimeout = TimeSpan.FromSeconds(5);
            }
            try
            {
                await Task.WhenAll(browserToGemini, geminiToBrowser)
                    .WaitAsync(cleanupTimeout);
            }
            catch (Exception) { }
        }
    }

    private async Task ForwardBrowserToGeminiAsync(CancellationToken cancellation)
    {
        var buffer = new byte[MaxAudioChunkBytes];
        while (!cancellation.IsCancellationRequested && _browser.State == WebSocketState.Open)
        {
            WebSocketReceiveResult result;
            try { result = await _browser.ReceiveAsync(buffer, cancellation); }
            catch (OperationCanceledException) { break; }
            catch (WebSocketException) { break; }

            if (result.MessageType == WebSocketMessageType.Close) break;

            if (result.MessageType == WebSocketMessageType.Binary)
            {
                // Binary frames carry raw 16kHz PCM audio input.
                if (result.Count == 0 || result.Count > MaxAudioChunkBytes) continue;
                try { await _session.SendAudioAsync(buffer.AsMemory(0, result.Count), cancellation); }
                catch (OperationCanceledException) { break; }
                catch (Exception) { break; }
            }
            else if (result.MessageType == WebSocketMessageType.Text
                && result.EndOfMessage && result.Count <= MaxControlMessageBytes)
            {
                // Text frames carry control messages; "end" signals end of user audio turn.
                try
                {
                    using var doc = JsonDocument.Parse(buffer.AsMemory(0, result.Count));
                    if (doc.RootElement.TryGetProperty("type", out var t) && t.GetString() == "end")
                    {
                        await _session.SendEndOfTurnAsync(cancellation);
                        break;
                    }
                }
                catch (JsonException) { }
            }
        }
    }

    private async Task ForwardGeminiToBrowserAsync(CancellationToken cancellation)
    {
        while (!cancellation.IsCancellationRequested)
        {
            LiveServerEvent? evt;
            try { evt = await _session.ReceiveAsync(cancellation); }
            catch (OperationCanceledException) { break; }
            if (evt is null) break;

            try
            {
                switch (evt.Type)
                {
                    case LiveServerEventType.AudioChunk when !evt.AudioPcm.IsEmpty:
                        // Send AI audio as binary frame (raw PCM 24kHz).
                        await _browser.SendAsync(evt.AudioPcm, WebSocketMessageType.Binary, true, cancellation);
                        break;
                    case LiveServerEventType.TurnComplete:
                        await SafeSendTextAsync("{\"type\":\"turn_complete\"}", cancellation);
                        break;
                    case LiveServerEventType.Interrupted:
                        await SafeSendTextAsync("{\"type\":\"interrupted\"}", cancellation);
                        break;
                    case LiveServerEventType.Closed:
                        return;
                }
            }
            catch (OperationCanceledException) { break; }
            catch (WebSocketException) { break; }
        }
    }

    private ValueTask SafeSendTextAsync(string json, CancellationToken cancellation)
    {
        if (_browser.State != WebSocketState.Open) return ValueTask.CompletedTask;
        var bytes = Encoding.UTF8.GetBytes(json);
        return _browser.SendAsync(bytes.AsMemory(), WebSocketMessageType.Text, true, cancellation);
    }

    /// <inheritdoc />
    public void Dispose() => _lifetime.Dispose();
}
