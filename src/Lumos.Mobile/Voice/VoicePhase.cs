namespace Lumos.Mobile.Voice;

/// <summary>Voice session lifecycle phases; Idle is the only stable rest state.</summary>
public enum VoicePhase
{
    /// <summary>No session; mic button available to start.</summary>
    Idle,
    /// <summary>WebSocket connecting and server setup in progress.</summary>
    Connecting,
    /// <summary>Server ready; awaiting microphone permission.</summary>
    Ready,
    /// <summary>Microphone active and streaming audio to the server.</summary>
    Listening,
    /// <summary>User audio sent; model is generating a response.</summary>
    Thinking,
    /// <summary>Model audio is playing back.</summary>
    Speaking,
    /// <summary>An error occurred; ErrorCode on VoiceState describes the cause.</summary>
    Error,
    /// <summary>Service not configured or not reachable; shown when IsConfigured is false.</summary>
    Unavailable
}
