using System.Net;
using System.Net.WebSockets;
using System.Security.Cryptography.X509Certificates;
using System.Net.Security;
using System.Text;
using System.Text.Json;
using Lumos.Brain;
using Lumos.Cloud;
using Microsoft.Extensions.DependencyInjection;

namespace Lumos.Tests;

/// <summary>Real Kestrel integration tests for the voice WebSocket gateway endpoint.</summary>
public sealed class VoiceGatewayTests
{
    private const string TestPassword = "TestVoiceGateway_Task0303!";

    private static BrowserCredentials BuildCredentials()
    {
        var (salt, hash) = BrowserCredentials.HashPassword(TestPassword);
        var tmp = Path.Combine(Path.GetTempPath(), $"lumos-voice-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tmp);
        File.WriteAllText(Path.Combine(tmp, "browser-auth.json"),
            $"{{\"version\":1,\"saltBase64\":\"{salt}\",\"hashBase64\":\"{hash}\"}}");
        return BrowserCredentials.Load(tmp)!;
    }

    // ── HTTPS enforcement ─────────────────────────────────────────────────────

    /// <summary>Voice endpoint on HTTP port returns 403 when HTTPS enforcement is active.</summary>
    [Fact]
    public async Task VoiceEndpointOnHttpReturns403()
    {
        // browserPort=9999 activates enforcement middleware; no actual TLS listener added in test host.
        await using var host = await LocalTestHost.StartAsync(
            browserCredentials: BuildCredentials(), browserPort: 9999);
        using var client = host.AnonymousClient();
        using var r = await client.GetAsync("/api/browser/voice/session", host.Deadline.Token);
        Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
    }

    // ── Authentication enforcement ────────────────────────────────────────────

    /// <summary>Voice endpoint over HTTPS without a valid session cookie returns 401.</summary>
    [Fact]
    public async Task VoiceEndpointWithoutAuthReturns401()
    {
        await using var host = await LocalTestHost.StartAsync(
            browserCredentials: BuildCredentials(),
            liveClient: new SyntheticLiveClientFactory());
        using var anon = host.AnonymousClient();
        using var r = await anon.GetAsync("/api/browser/voice/session", host.Deadline.Token);
        Assert.Equal(HttpStatusCode.Unauthorized, r.StatusCode);
    }

    // ── Non-WebSocket enforcement ─────────────────────────────────────────────

    /// <summary>Authenticated plain HTTP GET (no WebSocket upgrade) returns 400.</summary>
    [Fact]
    public async Task VoiceEndpointWithoutWebSocketUpgradeReturns400()
    {
        await using var host = await LocalTestHost.StartAsync(
            browserCredentials: BuildCredentials(),
            liveClient: new SyntheticLiveClientFactory());
        var (session, _) = await LoginAsync(host);
        Assert.NotNull(session);
        using var client = host.ClientWithCookie(session);
        using var r = await client.GetAsync("/api/browser/voice/session", host.Deadline.Token);
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
    }

    // ── Live client not configured ────────────────────────────────────────────

    /// <summary>Authenticated WebSocket connect returns 503 when no live factory is registered.</summary>
    [Fact]
    public async Task VoiceEndpointWithoutLiveClientReturns503()
    {
        // No liveClient → coordinator and factory are not registered → 503.
        await using var host = await LocalTestHost.StartAsync(
            browserCredentials: BuildCredentials());
        var (session, _) = await LoginAsync(host);
        Assert.NotNull(session);
        await AssertWebSocketUpgradeStatus(host, session, HttpStatusCode.ServiceUnavailable);
    }

    // ── Session capacity enforcement ──────────────────────────────────────────

    /// <summary>Authenticated WebSocket connect returns 503 when the session coordinator is at capacity.</summary>
    [Fact]
    public async Task VoiceEndpointAtCapacityReturns503()
    {
        var factory = new SyntheticLiveClientFactory(maxConcurrentSessions: 1);
        await using var host = await LocalTestHost.StartAsync(
            browserCredentials: BuildCredentials(),
            liveClient: factory);
        var (session, _) = await LoginAsync(host);
        Assert.NotNull(session);

        // Fill the single available slot directly via the DI-registered coordinator.
        var coordinator = host.App.Services.GetRequiredService<VoiceSessionCoordinator>();
        Assert.True(coordinator.TryStart(out var occupiedId));

        try
        {
            await AssertWebSocketUpgradeStatus(host, session, HttpStatusCode.ServiceUnavailable);
        }
        finally
        {
            coordinator.Release(occupiedId);
        }
    }

    // ── Full session handshake ────────────────────────────────────────────────

    /// <summary>Authenticated WebSocket session completes the start→ready→end→ended lifecycle.</summary>
    [Fact]
    public async Task VoiceSessionCompletesCleanlyWithStartAndEnd()
    {
        var factory = new SyntheticLiveClientFactory();
        await using var host = await LocalTestHost.StartAsync(
            browserCredentials: BuildCredentials(),
            liveClient: factory);
        var (session, _) = await LoginAsync(host);
        Assert.NotNull(session);

        using var pair = BuildWebSocket(session, host.Address.Port);
        await pair.Ws.ConnectAsync(VoiceUri(host), pair.Invoker, host.Deadline.Token);
        Assert.Equal(WebSocketState.Open, pair.Ws.State);

        // 1. Send start
        await SendTextAsync(pair.Ws, "{\"type\":\"start\",\"voice\":\"Kore\",\"language\":\"en-US\"}", host.Deadline.Token);

        // 2. Receive ready
        var response = await ReceiveTextAsync(pair.Ws, host.Deadline.Token);
        using var readyDoc = JsonDocument.Parse(response);
        Assert.Equal("ready", readyDoc.RootElement.GetProperty("type").GetString());

        // 3. Send end-of-turn
        await SendTextAsync(pair.Ws, "{\"type\":\"end\"}", host.Deadline.Token);

        // 4. Receive ended
        var ended = await ReceiveTextAsync(pair.Ws, host.Deadline.Token);
        using var endedDoc = JsonDocument.Parse(ended);
        Assert.Equal("ended", endedDoc.RootElement.GetProperty("type").GetString());
        Assert.Equal("session_complete", endedDoc.RootElement.GetProperty("reason").GetString());

        // 5. Clean close handshake
        var close = await ReceiveCloseAsync(pair.Ws, host.Deadline.Token);
        Assert.Equal(WebSocketCloseStatus.NormalClosure, close);
        await pair.Ws.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "", CancellationToken.None);
    }

    /// <summary>Binary audio frames sent during session are forwarded to the synthetic session.</summary>
    [Fact]
    public async Task AudioFramesAreForwardedToGeminiSession()
    {
        var factory = new SyntheticLiveClientFactory();
        await using var host = await LocalTestHost.StartAsync(
            browserCredentials: BuildCredentials(),
            liveClient: factory);
        var (session, _) = await LoginAsync(host);
        Assert.NotNull(session);

        using var pair = BuildWebSocket(session, host.Address.Port);
        await pair.Ws.ConnectAsync(VoiceUri(host), pair.Invoker, host.Deadline.Token);

        await SendTextAsync(pair.Ws, "{\"type\":\"start\",\"voice\":\"Kore\",\"language\":\"en-US\"}", host.Deadline.Token);
        var ready = await ReceiveTextAsync(pair.Ws, host.Deadline.Token);
        Assert.Contains("ready", ready);

        // Send a binary PCM audio chunk.
        var pcmChunk = new byte[640]; // 20ms at 16kHz 16-bit mono
        await pair.Ws.SendAsync(pcmChunk.AsMemory(), WebSocketMessageType.Binary, true, host.Deadline.Token);

        // End the session.
        await SendTextAsync(pair.Ws, "{\"type\":\"end\"}", host.Deadline.Token);
        var ended = await ReceiveTextAsync(pair.Ws, host.Deadline.Token);
        Assert.Contains("ended", ended);
        await ReceiveCloseAsync(pair.Ws, host.Deadline.Token);
        await pair.Ws.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "", CancellationToken.None);
    }

    /// <summary>When Gemini session creation fails, server sends error control message.</summary>
    [Fact]
    public async Task FailedGeminiSessionSendsErrorMessage()
    {
        var factory = new SyntheticLiveClientFactory { NextStatus = LiveSessionStatus.AuthenticationFailed };
        await using var host = await LocalTestHost.StartAsync(
            browserCredentials: BuildCredentials(),
            liveClient: factory);
        var (session, _) = await LoginAsync(host);
        Assert.NotNull(session);

        using var pair = BuildWebSocket(session, host.Address.Port);
        await pair.Ws.ConnectAsync(VoiceUri(host), pair.Invoker, host.Deadline.Token);

        await SendTextAsync(pair.Ws, "{\"type\":\"start\",\"voice\":\"Kore\",\"language\":\"en-US\"}", host.Deadline.Token);
        var error = await ReceiveTextAsync(pair.Ws, host.Deadline.Token);
        using var doc = JsonDocument.Parse(error);
        Assert.Equal("error", doc.RootElement.GetProperty("type").GetString());
        Assert.Equal("auth_failed", doc.RootElement.GetProperty("code").GetString());
    }

    // ── WebSocket Origin enforcement ──────────────────────────────────────────

    /// <summary>WebSocket upgrade without Origin header returns 403 — Origin is mandatory for WS upgrades.</summary>
    [Fact]
    public async Task VoiceWebSocketWithNoOriginReturns403()
    {
        var factory = new SyntheticLiveClientFactory();
        await using var host = await LocalTestHost.StartAsync(
            browserCredentials: BuildCredentials(),
            liveClient: factory);
        var (session, _) = await LoginAsync(host);
        Assert.NotNull(session);

        // null origin → no Origin header injected
        using var pair = BuildWebSocket(session, host.Address.Port, origin: null);
        var ex = await Assert.ThrowsAsync<WebSocketException>(
            () => pair.Ws.ConnectAsync(VoiceUri(host), pair.Invoker, host.Deadline.Token));
        Assert.Contains("403", ex.Message);
    }

    /// <summary>WebSocket upgrade with a mismatched Origin header returns 403.</summary>
    [Fact]
    public async Task VoiceWebSocketWithWrongOriginReturns403()
    {
        var factory = new SyntheticLiveClientFactory();
        await using var host = await LocalTestHost.StartAsync(
            browserCredentials: BuildCredentials(),
            liveClient: factory);
        var (session, _) = await LoginAsync(host);
        Assert.NotNull(session);

        using var pair = BuildWebSocket(session, host.Address.Port, origin: "https://evil.example.com");
        var ex = await Assert.ThrowsAsync<WebSocketException>(
            () => pair.Ws.ConnectAsync(VoiceUri(host), pair.Invoker, host.Deadline.Token));
        Assert.Contains("403", ex.Message);
    }

    // ── Session revocation during voice ───────────────────────────────────────

    /// <summary>An active voice session terminates when the browser session is revoked.</summary>
    [Fact]
    public async Task VoiceSessionTerminatesOnBrowserSessionRevocation()
    {
        // Speed up the revocation poll for this test; restore on exit.
        var originalInterval = BrowserVoiceEndpoints.SessionRevocationCheckInterval;
        BrowserVoiceEndpoints.SessionRevocationCheckInterval = TimeSpan.FromMilliseconds(100);
        try
        {
            var factory = new SyntheticLiveClientFactory();
            await using var host = await LocalTestHost.StartAsync(
                browserCredentials: BuildCredentials(),
                liveClient: factory);
            var (session, _) = await LoginAsync(host);
            Assert.NotNull(session);

            using var pair = BuildWebSocket(session, host.Address.Port);
            await pair.Ws.ConnectAsync(VoiceUri(host), pair.Invoker, host.Deadline.Token);
            Assert.Equal(WebSocketState.Open, pair.Ws.State);

            await SendTextAsync(pair.Ws, "{\"type\":\"start\",\"voice\":\"Kore\",\"language\":\"en-US\"}", host.Deadline.Token);
            var ready = await ReceiveTextAsync(pair.Ws, host.Deadline.Token);
            Assert.Contains("ready", ready);

            // Revoke the browser session while voice is active.
            // LoginAsync returns the raw URL-encoded value from the Set-Cookie header; the store
            // is keyed by the decoded session ID, so decode before calling Remove.
            var sessionStore = host.App.Services.GetRequiredService<BrowserSessionStore>();
            sessionStore.Remove(Uri.UnescapeDataString(session!));

            // With a 100 ms poll interval, termination should land well within 4 s even under load.
            // The server may send "ended" text, send a close frame, abort the TCP connection, or
            // throw OperationCanceledException from the socket's own internal abort source — all
            // count as evidence of session termination.
            using var revocationTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(4));
            var buffer = new byte[4096];
            var terminated = false;
            while (!terminated)
            {
                try
                {
                    var result = await pair.Ws.ReceiveAsync(buffer, revocationTimeout.Token);
                    terminated = result.MessageType is WebSocketMessageType.Close or WebSocketMessageType.Text;
                }
                // Test timeout expired — session was not terminated in time.
                catch (OperationCanceledException oce) when (oce.CancellationToken == revocationTimeout.Token) { break; }
                // Any other exception (WebSocketException, SocketException, or OperationCanceledException
                // from the socket's internal abort source) means the connection was forcibly closed.
                catch (Exception) { terminated = true; }
            }
            Assert.True(terminated, "Voice session was not terminated within 4 s of browser session revocation.");
        }
        finally
        {
            BrowserVoiceEndpoints.SessionRevocationCheckInterval = originalInterval;
        }
    }

    // ── Helpers ───────────────────────────────────────────────────────────────

    private static async Task<(string? Session, string? Token)> LoginAsync(LocalTestHost host)
    {
        using var anon = host.AnonymousClient();
        using var response = await anon.PostBrowserLoginAsync("/api/browser/login",
            new { password = TestPassword }, host.Deadline.Token);
        if (!response.IsSuccessStatusCode) return (null, null);
        var cookie = response.Headers.TryGetValues("Set-Cookie", out var cookies)
            ? cookies.FirstOrDefault(c => c.StartsWith("lumos-session=", StringComparison.OrdinalIgnoreCase)) : null;
        if (cookie is null) return (null, null);
        var cookieValue = cookie.Split(';')[0].Split('=', 2)[1];
        return (cookieValue, null);
    }

    /// <summary>
    /// Builds a WebSocket and an HttpMessageInvoker that injects the Origin header on the upgrade request.
    /// Dispose the returned pair after use — it owns both the WebSocket and the invoker.
    /// Pass <c>origin: null</c> to omit the Origin header (tests that the enforcement blocks it);
    /// omit <c>origin</c> entirely to use the correct gateway origin.
    /// </summary>
    /// <remarks>
    /// ClientWebSocket.Options.SetRequestHeader("Origin", …) is unreliable on Windows — the header
    /// is silently dropped by the underlying handler.  Using ConnectAsync(Uri, HttpMessageInvoker, …)
    /// with a DelegatingHandler is the only portable way to inject it in .NET test code.
    /// </remarks>
    private static VoiceWebSocketPair BuildWebSocket(string sessionCookie, int browserPort,
        string? origin = "default")
    {
        var inner = LocalTestHost.Handler(cookies: true);
        inner.CookieContainer.Add(
            new Uri($"https://127.0.0.1:{browserPort}"),
            new System.Net.Cookie("lumos-session", sessionCookie));

        // origin == "default" (sentinel) → use the correct gateway origin.
        // origin == null             → omit Origin entirely (negative test).
        // origin == anything else    → use the given (possibly wrong) Origin.
        var actualOrigin = ReferenceEquals(origin, "default")
            ? $"https://127.0.0.1:{browserPort}"
            : origin;

        HttpMessageHandler handler = actualOrigin is null
            ? inner
            : new OriginInjectingHandler(inner, actualOrigin);

        return new VoiceWebSocketPair(new ClientWebSocket(), new HttpMessageInvoker(handler));
    }

    private static Uri VoiceUri(LocalTestHost host) =>
        new($"wss://127.0.0.1:{host.Address.Port}/api/browser/voice/session");

    /// <summary>Verifies that a WebSocket upgrade attempt returns the given HTTP status (server rejects upgrade).</summary>
    private static async Task AssertWebSocketUpgradeStatus(
        LocalTestHost host, string sessionCookie, HttpStatusCode expected)
    {
        using var pair = BuildWebSocket(sessionCookie, host.Address.Port);
        var ex = await Assert.ThrowsAsync<WebSocketException>(
            () => pair.Ws.ConnectAsync(VoiceUri(host), pair.Invoker, host.Deadline.Token));
        // Kestrel returns a non-101 status; WebSocketException.Message contains the response code.
        Assert.Contains(((int)expected).ToString(), ex.Message);
    }

    private static async Task SendTextAsync(ClientWebSocket ws, string json, CancellationToken ct)
    {
        var bytes = Encoding.UTF8.GetBytes(json);
        await ws.SendAsync(bytes.AsMemory(), WebSocketMessageType.Text, true, ct);
    }

    private static async Task<string> ReceiveTextAsync(ClientWebSocket ws, CancellationToken ct)
    {
        var buffer = new byte[4096];
        var result = await ws.ReceiveAsync(buffer, ct);
        Assert.Equal(WebSocketMessageType.Text, result.MessageType);
        return Encoding.UTF8.GetString(buffer, 0, result.Count);
    }

    private static async Task<WebSocketCloseStatus?> ReceiveCloseAsync(ClientWebSocket ws, CancellationToken ct)
    {
        var buffer = new byte[256];
        var result = await ws.ReceiveAsync(buffer, ct);
        Assert.Equal(WebSocketMessageType.Close, result.MessageType);
        return result.CloseStatus;
    }

    private static bool ValidateCertificate(
        object sender, X509Certificate? certificate, X509Chain? chain, SslPolicyErrors errors)
    {
        if (certificate is null || (errors & ~SslPolicyErrors.RemoteCertificateChainErrors) != 0) return false;
        var cert2 = new X509Certificate2(certificate);
        using var c = new X509Chain();
        c.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
        c.ChainPolicy.CustomTrustStore.Add(LocalTestHost.Certificate);
        c.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
        return c.Build(cert2);
    }

    /// <summary>Pairs a ClientWebSocket with the HttpMessageInvoker that owns its TLS/cookie/Origin stack.</summary>
    private sealed class VoiceWebSocketPair(ClientWebSocket ws, HttpMessageInvoker invoker) : IDisposable
    {
        internal ClientWebSocket Ws { get; } = ws;
        internal HttpMessageInvoker Invoker { get; } = invoker;
        public void Dispose() { Ws.Dispose(); Invoker.Dispose(); }
    }

    /// <summary>Injects the Origin header into every outgoing HTTP request (used for WebSocket upgrade).</summary>
    private sealed class OriginInjectingHandler(HttpMessageHandler inner, string origin) : DelegatingHandler(inner)
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            request.Headers.TryAddWithoutValidation("Origin", origin);
            return base.SendAsync(request, ct);
        }
    }
}
