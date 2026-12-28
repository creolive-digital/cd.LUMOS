using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;

namespace Lumos.Brain;

/// <summary>Outcomes from a Gemini Live session creation attempt.</summary>
public enum LiveSessionStatus
{
    /// <summary>Session connected and setup confirmed.</summary>
    Connected,
    /// <summary>API key missing or rejected by the provider.</summary>
    AuthenticationFailed,
    /// <summary>Provider unreachable or returned a server error.</summary>
    ProviderUnavailable,
    /// <summary>Setup message rejected or setup confirmation not received.</summary>
    InvalidSetup,
    /// <summary>Caller cancelled before connection completed.</summary>
    Cancelled
}

/// <summary>Server event categories received during an active Gemini Live session.</summary>
public enum LiveServerEventType
{
    /// <summary>Audio PCM data from the model (24kHz, 16-bit, little-endian, mono).</summary>
    AudioChunk,
    /// <summary>Model turn is complete; model finished speaking this turn.</summary>
    TurnComplete,
    /// <summary>Model was interrupted by new user audio input.</summary>
    Interrupted,
    /// <summary>Server closed the session cleanly.</summary>
    Closed
}

/// <summary>A single event from the Gemini Live server during an active session.</summary>
public sealed class LiveServerEvent
{
    /// <summary>Event category.</summary>
    public required LiveServerEventType Type { get; init; }
    /// <summary>Decoded 16-bit PCM audio at 24kHz (little-endian, mono); non-empty only for AudioChunk events.</summary>
    public ReadOnlyMemory<byte> AudioPcm { get; init; }
}

/// <summary>Interface for an active Gemini Live audio session; single-use, dispose when done.</summary>
public interface IGeminiLiveSession : IAsyncDisposable
{
    /// <summary>Streams a raw PCM audio chunk (16-bit, 16kHz, mono, little-endian) to the model.
    /// Recommended chunk size: 100–250ms of audio (3,200–8,000 bytes).</summary>
    /// <param name="pcm16k">Raw PCM audio bytes at 16kHz.</param>
    /// <param name="cancellationToken">Cancels the send.</param>
    Task SendAudioAsync(ReadOnlyMemory<byte> pcm16k, CancellationToken cancellationToken);

    /// <summary>Signals that the user has finished speaking for this turn.</summary>
    /// <param name="cancellationToken">Cancels the send.</param>
    Task SendEndOfTurnAsync(CancellationToken cancellationToken);

    /// <summary>Waits for the next server event (audio chunk, turn complete, interrupted, or closed).
    /// Returns null when the session is cleanly closed.</summary>
    /// <param name="cancellationToken">Cancels the wait.</param>
    ValueTask<LiveServerEvent?> ReceiveAsync(CancellationToken cancellationToken);

    /// <summary>Sends a graceful WebSocket close to the server.</summary>
    /// <param name="cancellationToken">Cancels the close handshake.</param>
    Task CloseAsync(CancellationToken cancellationToken);
}

/// <summary>Factory interface for Gemini Live sessions; allows synthetic substitution in tests.</summary>
public interface IGeminiLiveClientFactory
{
    /// <summary>Connects to Gemini Live, sends the setup message and awaits the setup confirmation.
    /// Never throws provider errors; returns a status code instead.</summary>
    Task<(LiveSessionStatus Status, IGeminiLiveSession? Session)> CreateSessionAsync(
        LiveSessionOptions options, CancellationToken cancellationToken);

    /// <summary>True when the factory is configured and not disposed.</summary>
    bool IsConfigured { get; }

    /// <summary>Maximum concurrent sessions enforced by the session coordinator.</summary>
    int MaxConcurrentSessions { get; }
}

/// <summary>Real Gemini Live API WebSocket factory; credentials are resolved at session creation time and never stored.</summary>
public sealed class GeminiLiveClientFactory : IGeminiLiveClientFactory, IDisposable
{
    // The Gemini Live API WebSocket endpoint; API key is appended as ?key=... at connection time.
    private const string LiveApiEndpoint =
        "wss://generativelanguage.googleapis.com/ws/google.ai.generativelanguage.v1beta.GenerativeService.BidiGenerateContent";

    private readonly LiveProviderConfiguration _config;
    private readonly ISecretStore _secrets;
    private readonly TimeProvider _clock;
    private bool _disposed;

    /// <inheritdoc />
    public bool IsConfigured => !_disposed;

    /// <inheritdoc />
    public int MaxConcurrentSessions => _config.MaxConcurrentSessions;

    /// <summary>Creates a factory from a validated configuration; never reads secrets or connects at construction.</summary>
    /// <param name="config">Validated nonsecret Live provider configuration.</param>
    /// <param name="secrets">Lazy secret resolver; must not be called before <see cref="CreateSessionAsync"/>.</param>
    /// <param name="clock">Optional clock for deterministic testing.</param>
    public GeminiLiveClientFactory(LiveProviderConfiguration config, ISecretStore secrets, TimeProvider? clock = null)
    {
        config.Validate();
        _config = config;
        _secrets = secrets ?? throw new ArgumentNullException(nameof(secrets));
        _clock = clock ?? TimeProvider.System;
    }

    /// <inheritdoc />
    public async Task<(LiveSessionStatus Status, IGeminiLiveSession? Session)> CreateSessionAsync(
        LiveSessionOptions options, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(options);

        var secret = await _secrets.ResolveAsync(_config.CredentialReference, cancellationToken);
        if (secret is null) return (LiveSessionStatus.AuthenticationFailed, null);

        // Validate voice against allowed list; fall back to default.
        var voice = _config.AllowedVoices.Any(v => v.Equals(options.Voice, StringComparison.OrdinalIgnoreCase))
            ? options.Voice : _config.DefaultVoice;
        var resolvedInstruction = options.SystemInstruction ?? _config.SystemInstruction;

        var ws = new ClientWebSocket();
        ws.Options.KeepAliveInterval = TimeSpan.FromSeconds(30);

        try
        {
            // API key goes in query string; this URI is never logged (Microsoft framework logs are filtered to None).
            var connectUri = secret.BuildWebSocketUri(new Uri(LiveApiEndpoint));
            secret.Dispose();
            secret = null;

            await ws.ConnectAsync(connectUri, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            secret?.Dispose();
            ws.Dispose();
            return (LiveSessionStatus.Cancelled, null);
        }
        catch (Exception)
        {
            secret?.Dispose();
            ws.Dispose();
            return (LiveSessionStatus.ProviderUnavailable, null);
        }

        var session = new GeminiLiveSession(ws, _config.MaxSessionDurationSeconds);
        try
        {
            var setupStatus = await session.SetupAsync(
                _config.Model, voice, options.LanguageCode, resolvedInstruction, cancellationToken);
            if (setupStatus != LiveSessionStatus.Connected)
            {
                await session.DisposeAsync();
                return (setupStatus, null);
            }
            return (LiveSessionStatus.Connected, session);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            await session.DisposeAsync();
            return (LiveSessionStatus.Cancelled, null);
        }
        catch (Exception)
        {
            await session.DisposeAsync();
            return (LiveSessionStatus.ProviderUnavailable, null);
        }
    }

    /// <summary>Marks the factory as disposed; in-flight sessions remain valid until they are disposed.</summary>
    public void Dispose() => _disposed = true;
}

/// <summary>Active Gemini Live session; not thread-safe for concurrent sends, but receive/send may run concurrently.</summary>
internal sealed class GeminiLiveSession : IGeminiLiveSession
{
    private static readonly JsonSerializerOptions JsonOpts = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    // 64 KiB per WebSocket message (Gemini sends audio in small chunks)
    private const int MaxReceiveBuffer = 65536;
    // 32 KiB max PCM per send (~1s of 16kHz 16-bit mono)
    private const int MaxAudioChunkBytes = 32768;
    // 32-event back-pressure buffer
    private const int EventBufferCapacity = 32;

    private readonly ClientWebSocket _ws;
    private readonly Channel<LiveServerEvent> _events;
    private readonly CancellationTokenSource _sessionLifetime;
    private readonly Task _receiveLoop;
    private bool _disposed;

    internal GeminiLiveSession(ClientWebSocket ws, int maxDurationSeconds)
    {
        _ws = ws;
        _events = Channel.CreateBounded<LiveServerEvent>(new BoundedChannelOptions(EventBufferCapacity)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = true,
            SingleWriter = false
        });
        _sessionLifetime = new CancellationTokenSource(TimeSpan.FromSeconds(maxDurationSeconds));
        _receiveLoop = Task.Run(() => RunReceiveLoopAsync(_sessionLifetime.Token));
    }

    /// <summary>Sends the setup message and waits for setupComplete (up to 30 seconds).</summary>
    internal async Task<LiveSessionStatus> SetupAsync(string model, string voice, string languageCode,
        string? systemInstruction, CancellationToken cancellationToken)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _sessionLifetime.Token);

        var speechConfig = new Dictionary<string, object>
        {
            ["voiceConfig"] = new { prebuiltVoiceConfig = new { voiceName = voice } },
            ["languageCode"] = languageCode
        };
        var generationConfig = new Dictionary<string, object>
        {
            ["responseModalities"] = new[] { "AUDIO" },
            ["speechConfig"] = speechConfig
        };
        var setup = new Dictionary<string, object>
        {
            ["model"] = model,
            ["generationConfig"] = generationConfig,
            ["realtimeInputConfig"] = new { automaticActivityDetection = new { disabled = false } }
        };
        if (systemInstruction is not null)
            setup["systemInstruction"] = new { parts = new[] { new { text = systemInstruction } } };

        await SendTextAsync(JsonSerializer.Serialize(new Dictionary<string, object> { ["setup"] = setup }, JsonOpts),
            linked.Token);

        // Wait for setupComplete up to 30 s.
        using var setupTimeout = CancellationTokenSource.CreateLinkedTokenSource(linked.Token);
        setupTimeout.CancelAfter(TimeSpan.FromSeconds(30));
        var buffer = new byte[MaxReceiveBuffer];
        while (!setupTimeout.IsCancellationRequested)
        {
            WebSocketReceiveResult result;
            try { result = await _ws.ReceiveAsync(buffer, setupTimeout.Token); }
            catch (Exception) { return LiveSessionStatus.ProviderUnavailable; }
            if (result.MessageType == WebSocketMessageType.Close) return LiveSessionStatus.ProviderUnavailable;
            if (result.MessageType != WebSocketMessageType.Text || !result.EndOfMessage) continue;
            if (IsSetupComplete(buffer.AsMemory(0, result.Count))) return LiveSessionStatus.Connected;
        }
        return LiveSessionStatus.InvalidSetup;
    }

    private static bool IsSetupComplete(ReadOnlyMemory<byte> utf8)
    {
        try
        {
            using var doc = JsonDocument.Parse(utf8);
            return doc.RootElement.TryGetProperty("setupComplete", out _);
        }
        catch (JsonException) { return false; }
    }

    /// <inheritdoc />
    public async Task SendAudioAsync(ReadOnlyMemory<byte> pcm16k, CancellationToken cancellationToken)
    {
        ThrowIfDisposed();
        if (pcm16k.Length == 0 || pcm16k.Length > MaxAudioChunkBytes)
            throw new ArgumentException("Audio chunk size must be 1–32768 bytes.", nameof(pcm16k));

        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _sessionLifetime.Token);
        var base64 = Convert.ToBase64String(pcm16k.Span);
        var payload = new Dictionary<string, object>
        {
            ["realtimeInput"] = new { audio = new { data = base64, mimeType = "audio/pcm;rate=16000" } }
        };
        await SendTextAsync(JsonSerializer.Serialize(payload, JsonOpts), linked.Token);
    }

    /// <inheritdoc />
    public async Task SendEndOfTurnAsync(CancellationToken cancellationToken)
    {
        ThrowIfDisposed();
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _sessionLifetime.Token);
        var payload = new Dictionary<string, object>
        {
            ["realtimeInput"] = new { audioStreamEnd = true }
        };
        await SendTextAsync(JsonSerializer.Serialize(payload, JsonOpts), linked.Token);
    }

    /// <inheritdoc />
    public async ValueTask<LiveServerEvent?> ReceiveAsync(CancellationToken cancellationToken)
    {
        ThrowIfDisposed();
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _sessionLifetime.Token);
        try
        {
            return await _events.Reader.ReadAsync(linked.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // Session timed out or server closed; return Closed.
            return new LiveServerEvent { Type = LiveServerEventType.Closed };
        }
    }

    /// <inheritdoc />
    public async Task CloseAsync(CancellationToken cancellationToken)
    {
        ThrowIfDisposed();
        try
        {
            if (_ws.State == WebSocketState.Open)
                await _ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "Session ended by client.", cancellationToken);
        }
        catch (Exception) { }
    }

    private async Task RunReceiveLoopAsync(CancellationToken cancellationToken)
    {
        var buffer = new byte[MaxReceiveBuffer];
        // Accumulates a multi-frame message.
        var messageData = new List<byte>(MaxReceiveBuffer);
        try
        {
            while (!cancellationToken.IsCancellationRequested && _ws.State == WebSocketState.Open)
            {
                WebSocketReceiveResult result;
                try { result = await _ws.ReceiveAsync(buffer, cancellationToken); }
                catch (OperationCanceledException) { break; }
                catch (WebSocketException) { break; }

                if (result.MessageType == WebSocketMessageType.Close)
                {
                    _events.Writer.TryWrite(new LiveServerEvent { Type = LiveServerEventType.Closed });
                    break;
                }
                if (result.MessageType != WebSocketMessageType.Text) continue;

                messageData.AddRange(buffer.AsSpan(0, result.Count));
                if (!result.EndOfMessage) continue;

                ParseAndEnqueueEvent(messageData.ToArray());
                messageData.Clear();
            }
        }
        finally
        {
            _events.Writer.TryComplete();
        }
    }

    private void ParseAndEnqueueEvent(byte[] utf8)
    {
        try
        {
            using var doc = JsonDocument.Parse(utf8);
            var root = doc.RootElement;
            if (!root.TryGetProperty("serverContent", out var content)) return;

            // Extract audio chunks from modelTurn.parts[].inlineData.
            if (content.TryGetProperty("modelTurn", out var modelTurn)
                && modelTurn.TryGetProperty("parts", out var parts)
                && parts.ValueKind == JsonValueKind.Array)
            {
                foreach (var part in parts.EnumerateArray())
                {
                    if (!part.TryGetProperty("inlineData", out var inlineData)) continue;
                    if (!inlineData.TryGetProperty("mimeType", out var mimeEl)
                        || !inlineData.TryGetProperty("data", out var dataEl)) continue;
                    var mime = mimeEl.GetString();
                    var data = dataEl.GetString();
                    if (mime is null || data is null) continue;
                    if (!mime.StartsWith("audio/pcm", StringComparison.OrdinalIgnoreCase)) continue;
                    byte[] pcm;
                    try { pcm = Convert.FromBase64String(data); }
                    catch (FormatException) { continue; }
                    _events.Writer.TryWrite(new LiveServerEvent
                    {
                        Type = LiveServerEventType.AudioChunk,
                        AudioPcm = pcm
                    });
                }
            }

            if (content.TryGetProperty("interrupted", out var inter) && inter.ValueKind == JsonValueKind.True)
                _events.Writer.TryWrite(new LiveServerEvent { Type = LiveServerEventType.Interrupted });

            if (content.TryGetProperty("turnComplete", out var tc) && tc.ValueKind == JsonValueKind.True)
                _events.Writer.TryWrite(new LiveServerEvent { Type = LiveServerEventType.TurnComplete });
        }
        catch (JsonException) { }
    }

    private async Task SendTextAsync(string json, CancellationToken cancellationToken)
    {
        var bytes = Encoding.UTF8.GetBytes(json);
        await _ws.SendAsync(bytes.AsMemory(), WebSocketMessageType.Text, endOfMessage: true, cancellationToken);
    }

    private void ThrowIfDisposed()
    {
        if (_disposed) throw new ObjectDisposedException(nameof(GeminiLiveSession));
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;
        _sessionLifetime.Cancel();
        try { await _receiveLoop.WaitAsync(TimeSpan.FromSeconds(5)); }
        catch (Exception) { }
        _sessionLifetime.Dispose();
        _ws.Dispose();
    }
}
