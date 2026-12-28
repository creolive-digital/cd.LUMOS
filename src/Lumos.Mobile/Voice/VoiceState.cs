using Lumos.Mobile.Auth;
using Microsoft.JSInterop;

namespace Lumos.Mobile.Voice;

/// <summary>Scoped voice session lifecycle. Never stores audio, credentials, or private data.</summary>
public sealed class VoiceState(BrowserApiClient api, IJSRuntime js, HttpClient http) : IAsyncDisposable
{
    private DotNetObjectReference<VoiceState>? _jsRef;

    /// <summary>Current voice session phase.</summary>
    public VoicePhase Phase { get; private set; } = VoicePhase.Idle;

    /// <summary>Short error code from the last failure, or null when not in Error phase.</summary>
    public string? ErrorCode { get; private set; }

    /// <summary>Fires when Phase or ErrorCode changes. Components must unsubscribe on disposal.</summary>
    public event Action? Changed;

    /// <summary>Starts a voice session. Must be called from an explicit user action; never called automatically.</summary>
    /// <param name="voice">Prebuilt voice name validated server-side against AllowedVoices.</param>
    /// <param name="language">BCP-47 language code (e.g. "en-US", "si").</param>
    /// <param name="cancellationToken">Cancels the setup phase only; active session uses its own timeout.</param>
    public async Task StartSessionAsync(string voice, string language, CancellationToken cancellationToken = default)
    {
        if (Phase != VoicePhase.Idle) return;
        Phase = VoicePhase.Connecting;
        ErrorCode = null;
        Changed?.Invoke();

        // Auth check before passing any URL to JS; server also enforces auth independently.
        var session = await api.GetSessionAsync(cancellationToken);
        if (session?.IsAuthenticated != true)
        {
            Phase = VoicePhase.Error;
            ErrorCode = "not_authenticated";
            Changed?.Invoke();
            return;
        }

        // Derive WebSocket URL from same-origin base address (never hardcoded, respects dev/prod port).
        var baseUri = http.BaseAddress!;
        var wsScheme = baseUri.Scheme == "https" ? "wss" : "ws";
        var wsUrl = $"{wsScheme}://{baseUri.Host}:{baseUri.Port}/api/browser/voice/session";

        _jsRef ??= DotNetObjectReference.Create(this);
        try
        {
            // Awaits until voice is set up and listening, or fails. State callbacks update Phase during this await.
            await js.InvokeVoidAsync("lumosVoice.start", cancellationToken, wsUrl, voice, language, _jsRef);
        }
        catch (OperationCanceledException)
        {
            if (Phase == VoicePhase.Connecting) { Phase = VoicePhase.Idle; ErrorCode = null; Changed?.Invoke(); }
        }
        catch (Exception)
        {
            // JS error not reported via callback (e.g. function not found); only override if still Connecting.
            if (Phase == VoicePhase.Connecting) { Phase = VoicePhase.Error; ErrorCode = "js_error"; Changed?.Invoke(); }
        }
    }

    /// <summary>Ends the active voice session cleanly. Safe to call in any phase.</summary>
    public async Task EndSessionAsync()
    {
        try { await js.InvokeVoidAsync("lumosVoice.stop"); } catch { }
        Phase = VoicePhase.Idle;
        ErrorCode = null;
        Changed?.Invoke();
    }

    /// <summary>Silences microphone input without ending the session.</summary>
    public async Task MuteAsync()
    {
        try { await js.InvokeVoidAsync("lumosVoice.mute"); } catch { }
    }

    /// <summary>Resumes microphone input after a mute.</summary>
    public async Task UnmuteAsync()
    {
        try { await js.InvokeVoidAsync("lumosVoice.unmute"); } catch { }
    }

    /// <summary>Resets the Error phase to Idle so the user can retry.</summary>
    public void DismissError()
    {
        if (Phase == VoicePhase.Error) { Phase = VoicePhase.Idle; ErrorCode = null; Changed?.Invoke(); }
    }

    // --- JS-invokable state callbacks ---

    /// <summary>Server acknowledged session setup; mic permission will be requested next.</summary>
    [JSInvokable] public void OnVoiceReady() { Phase = VoicePhase.Ready; Changed?.Invoke(); }

    /// <summary>Microphone is active and streaming audio.</summary>
    [JSInvokable] public void OnVoiceListening() { Phase = VoicePhase.Listening; Changed?.Invoke(); }

    /// <summary>Model audio is playing back.</summary>
    [JSInvokable] public void OnVoiceSpeaking() { Phase = VoicePhase.Speaking; Changed?.Invoke(); }

    /// <summary>An error occurred (mic denied, WebSocket failure, server error).</summary>
    [JSInvokable] public void OnVoiceError(string code) { Phase = VoicePhase.Error; ErrorCode = code; Changed?.Invoke(); }

    /// <summary>Session ended cleanly (user stopped, server timeout, or server closed).</summary>
    [JSInvokable] public void OnVoiceSessionEnd(string reason) { Phase = VoicePhase.Idle; ErrorCode = null; Changed?.Invoke(); }

    /// <summary>Receives a JSON array of timestamped viseme frames from the voice gateway.</summary>
    /// <remarks>
    /// Not yet verified against a real Gemini Live session. Actual phoneme support
    /// depends on Gemini Live API availability. Silently drops malformed data.
    /// </remarks>
    [JSInvokable]
    public void OnVoiceVisemes(string json)
    {
        if (string.IsNullOrEmpty(json)) return;
        try
        {
            var frames = System.Text.Json.JsonSerializer.Deserialize<VoiceVisemeFrame[]>(json);
            if (frames is { Length: > 0 }) VisemesReceived?.Invoke(frames);
        }
        catch { }
    }

    /// <summary>Fires when phoneme viseme data arrives for the current audio turn. Not yet verified against real API.</summary>
    public event Action<IReadOnlyList<VoiceVisemeFrame>>? VisemesReceived;

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        try { await js.InvokeVoidAsync("lumosVoice.stop"); } catch { }
        var r = _jsRef;
        _jsRef = null;
        r?.Dispose();
    }
}
