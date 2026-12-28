using Microsoft.JSInterop;

namespace Lumos.Mobile.Voice;

/// <summary>
/// Opt-in foreground wake-word detection via browser SpeechRecognition (Task03.07).
/// Chrome/Edge only; never starts automatically; requires explicit user opt-in in Settings.
/// Audio is processed by the browser's speech service, not by LUMOS servers.
/// Background listening on a locked screen or closed PWA is not supported.
/// </summary>
public sealed class WakeDetectorState(IJSRuntime js) : IAsyncDisposable
{
    private DotNetObjectReference<WakeDetectorState>? _jsRef;

    /// <summary>True when wake-word detection is active (opt-in; foreground only).</summary>
    public bool IsActive { get; private set; }

    /// <summary>True when the browser supports the SpeechRecognition API (Chrome/Edge only).</summary>
    public bool IsSupported { get; private set; }

    /// <summary>Fires when the wake phrase is detected. Payload is the raw (truncated) transcript.</summary>
    public event Action<string>? WakeWordDetected;

    /// <summary>Fires when IsActive or IsSupported changes.</summary>
    public event Action? Changed;

    /// <summary>Checks browser SpeechRecognition support. Call once after component mount.</summary>
    public async Task CheckSupportAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            IsSupported = await js.InvokeAsync<bool>("lumosWake.isSupported", cancellationToken);
        }
        catch { IsSupported = false; }
        Changed?.Invoke();
    }

    /// <summary>Starts wake-word detection. Must be called from an explicit user action.</summary>
    public async Task StartDetectionAsync(CancellationToken cancellationToken = default)
    {
        if (IsActive || !IsSupported) return;
        _jsRef ??= DotNetObjectReference.Create(this);
        try
        {
            await js.InvokeVoidAsync("lumosWake.start", cancellationToken, _jsRef);
            IsActive = true;
            Changed?.Invoke();
        }
        catch { }
    }

    /// <summary>Stops wake-word detection.</summary>
    public async Task StopDetectionAsync(CancellationToken cancellationToken = default)
    {
        if (!IsActive) return;
        try { await js.InvokeVoidAsync("lumosWake.stop", cancellationToken); } catch { }
        IsActive = false;
        Changed?.Invoke();
    }

    /// <summary>Called by JS when the wake phrase is detected.</summary>
    [JSInvokable]
    public void OnWakeWord(string phrase)
    {
        WakeWordDetected?.Invoke(phrase);
        Changed?.Invoke();
    }

    /// <summary>Called by JS when detection fails (not 'no-speech').</summary>
    [JSInvokable]
    public void OnWakeDetectorError(string code)
    {
        _ = code;
        IsActive = false;
        Changed?.Invoke();
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (IsActive) try { await js.InvokeVoidAsync("lumosWake.stop"); } catch { }
        IsActive = false;
        var r = _jsRef;
        _jsRef = null;
        r?.Dispose();
    }
}
