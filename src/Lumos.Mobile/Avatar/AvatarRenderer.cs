using Lumos.Mobile.Voice;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Lumos.Mobile.Avatar;

/// <summary>Reviewed 3D model identities available to the renderer. Additions require owner authorization.</summary>
public enum ReviewedAvatarModel
{
    /// <summary>No 3D model; component renders static PNG only.</summary>
    None,
    /// <summary>Reviewed rigged male avatar (lumos-human-male-v1.glb).</summary>
    LumosMaleV1,
    /// <summary>Reviewed rigged female avatar (lumos-human-female-v1.glb).</summary>
    LumosFemaleV1,
}

/// <summary>Visual playback mode resolved during initialization.</summary>
public enum AvatarRenderMode
{
    /// <summary>Rendering static PNG; Three.js or WebGL unavailable.</summary>
    Static,
    /// <summary>Three.js WebGL canvas active in the host element.</summary>
    WebGl,
}

/// <summary>A single timed viseme keyframe for audio-synchronized lip animation.</summary>
/// <param name="TimeSeconds">Position in the audio timeline in seconds.</param>
/// <param name="VisemeName">Mouth shape label (AA, EE, IH, OH, OU, FV, MBP, L, WQ, CH, TH).</param>
/// <param name="Weight">Blend weight in [0, 1].</param>
public sealed record AvatarViseme(double TimeSeconds, string VisemeName, double Weight);

/// <summary>
/// Maps VoicePhase to avatar animation states and delegates rendering to the reviewed
/// lumosAvatar JS module. Dispose releases WebGL resources. Never stores credentials or audio.
/// </summary>
public sealed class AvatarRenderer : IAsyncDisposable
{
    // Maps reviewed model enum values to the JS model IDs in avatar-engine.js MODEL_PATHS.
    // Null means no 3D model; the JS engine will render an empty scene or return -1.
    internal static readonly IReadOnlyDictionary<ReviewedAvatarModel, string?> ModelIds =
        new Dictionary<ReviewedAvatarModel, string?>
        {
            [ReviewedAvatarModel.None]          = null,
            [ReviewedAvatarModel.LumosMaleV1]   = "lumos-male-v1",
            [ReviewedAvatarModel.LumosFemaleV1] = "lumos-female-v1",
        };

    // Maps VoicePhase values to avatar state strings consumed by avatar-engine.js setState().
    internal static readonly IReadOnlyDictionary<VoicePhase, string> PhaseStates =
        new Dictionary<VoicePhase, string>
        {
            [VoicePhase.Idle]        = "idle",
            [VoicePhase.Connecting]  = "idle",
            [VoicePhase.Ready]       = "idle",
            [VoicePhase.Listening]   = "listening",
            [VoicePhase.Thinking]    = "thinking",
            [VoicePhase.Speaking]    = "speaking",
            [VoicePhase.Error]       = "idle",
            [VoicePhase.Unavailable] = "idle",
        };

    private IJSRuntime? _js;
    private int _handle = -1;
    private int _seq;

    /// <summary>Render mode resolved during <see cref="InitializeAsync"/>.</summary>
    public AvatarRenderMode Mode { get; private set; } = AvatarRenderMode.Static;

    /// <summary>True after a successful <see cref="InitializeAsync"/> call.</summary>
    public bool IsInitialized { get; private set; }

    /// <summary>
    /// Initializes the avatar renderer in the given host element.
    /// Falls back to static mode when Three.js or WebGL is unavailable.
    /// </summary>
    /// <param name="js">Blazor JS runtime for the current component.</param>
    /// <param name="host">Host element that will contain the WebGL canvas.</param>
    /// <param name="model">Reviewed 3D model identity; None keeps static PNG rendering.</param>
    /// <param name="reducedMotion">Suppress animated transitions; respects system prefers-reduced-motion.</param>
    /// <param name="cancellationToken">Cancels the initialization call.</param>
    public async Task InitializeAsync(IJSRuntime js, ElementReference host, ReviewedAvatarModel model,
        bool reducedMotion, CancellationToken cancellationToken = default)
    {
        if (IsInitialized) return;
        _js = js;
        var modelId = ModelIds.TryGetValue(model, out var id) ? id : null;
        try
        {
            var handle = await js.InvokeAsync<int>("lumosAvatar.initialize", cancellationToken,
                host, modelId, reducedMotion, (object?)null);
            // Check if DisposeAsync ran concurrently during the await above.
            if (_js is null)
            {
                if (handle >= 0) try { await js.InvokeVoidAsync("lumosAvatar.dispose", handle); } catch { }
                return;
            }
            _handle = handle;
            IsInitialized = handle >= 0;
            Mode = IsInitialized ? AvatarRenderMode.WebGl : AvatarRenderMode.Static;
        }
        catch
        {
            IsInitialized = false;
            Mode = AvatarRenderMode.Static;
        }
    }

    /// <summary>Transitions the avatar to the visual state matching the given voice phase.</summary>
    public async Task SetVoicePhaseAsync(VoicePhase phase, CancellationToken cancellationToken = default)
    {
        if (!IsInitialized || _js is null) return;
        var state = PhaseStates.TryGetValue(phase, out var s) ? s : "idle";
        try { await _js.InvokeVoidAsync("lumosAvatar.setState", cancellationToken, _handle, state); }
        catch { }
    }

    /// <summary>Supplies a bounded viseme timeline for the current audio turn.</summary>
    public async Task SetAudioTimelineAsync(IReadOnlyList<AvatarViseme> visemes,
        CancellationToken cancellationToken = default)
    {
        if (!IsInitialized || _js is null) return;
        Interlocked.Increment(ref _seq);
        var payload = visemes.Select(v => new { v.TimeSeconds, v.VisemeName, v.Weight }).ToArray();
        try { await _js.InvokeVoidAsync("lumosAvatar.setAudioTimeline", cancellationToken, _handle, payload); }
        catch { }
    }

    /// <summary>Interrupts the current animation and clears the viseme timeline immediately.</summary>
    public async Task InterruptAsync(CancellationToken cancellationToken = default)
    {
        if (!IsInitialized || _js is null) return;
        var seq = Interlocked.Increment(ref _seq);
        try { await _js.InvokeVoidAsync("lumosAvatar.interrupt", cancellationToken, _handle, seq); }
        catch { }
    }

    /// <summary>Notifies the renderer of a viewport resize.</summary>
    public async Task ResizeAsync(int width, int height, CancellationToken cancellationToken = default)
    {
        if (!IsInitialized || _js is null) return;
        try { await _js.InvokeVoidAsync("lumosAvatar.resize", cancellationToken, _handle, new { width, height }); }
        catch { }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (_js is null) return;
        IsInitialized = false;
        var js = _js;
        _js = null;
        // Only call JS dispose if we have a valid handle (handle >= 0 means JS-side renderer exists).
        if (_handle >= 0) try { await js.InvokeVoidAsync("lumosAvatar.dispose", _handle); } catch { }
    }
}
