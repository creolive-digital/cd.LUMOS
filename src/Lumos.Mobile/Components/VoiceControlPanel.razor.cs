using Lumos.Mobile.Preferences;
using Lumos.Mobile.Voice;
using Microsoft.AspNetCore.Components;

namespace Lumos.Mobile.Components;

/// <summary>Voice session controls: idle mic, active session states, error handling, and navigation shortcuts.</summary>
public partial class VoiceControlPanel : ComponentBase, IDisposable
{
    [Inject] private VoiceState Voice { get; set; } = default!;
    [Inject] private PreferenceStore Preferences { get; set; } = default!;

    /// <inheritdoc/>
    protected override async Task OnInitializedAsync()
    {
        await Preferences.InitializeAsync();
        Voice.Changed += OnVoiceChanged;
    }

    private async Task StartVoice()
    {
        var voice = Preferences.Current.Avatar == AvatarChoice.Male ? "Charon" : "Kore";
        var language = Preferences.Current.Language == DisplayLanguage.Sinhala ? "si" : "en-US";
        await Voice.StartSessionAsync(voice, language);
    }

    private async Task EndVoice() => await Voice.EndSessionAsync();
    private void DismissError() => Voice.DismissError();

    private bool IsSessionActive => Voice.Phase is VoicePhase.Ready or VoicePhase.Listening
        or VoicePhase.Thinking or VoicePhase.Speaking;

    private string StatusLabel => Voice.Phase switch
    {
        VoicePhase.Connecting => "Connecting…",
        VoicePhase.Ready => "Voice ready",
        VoicePhase.Listening => "Listening",
        VoicePhase.Thinking => "Processing…",
        VoicePhase.Speaking => "Speaking…",
        VoicePhase.Error => ErrorLabel,
        VoicePhase.Unavailable => "Voice unavailable",
        _ => "Voice"
    };

    private string ErrorLabel => Voice.ErrorCode switch
    {
        "not_authenticated" => "Sign in first",
        "mic_denied" or "NotAllowedError" => "Mic denied",
        "mic_unavailable" or "NotFoundError" => "No mic found",
        "service_unavailable" or "provider_unavailable" => "Unavailable",
        "auth_failed" => "Session expired",
        "setup_timeout" => "Timed out",
        "js_error" or "ws_error" or "ws_closed" => "Connection error",
        _ => "Voice error"
    };

    private void OnVoiceChanged() => InvokeAsync(StateHasChanged);

    /// <inheritdoc />
    public void Dispose() => Voice.Changed -= OnVoiceChanged;
}
