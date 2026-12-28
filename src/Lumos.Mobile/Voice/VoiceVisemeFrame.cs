namespace Lumos.Mobile.Voice;

/// <summary>
/// A single timed viseme keyframe from a server phoneme timeline (Task03.05).
/// Timestamps are relative to the start of the current audio turn, in seconds.
/// </summary>
/// <param name="TimeSeconds">Position in the audio turn timeline, in seconds from turn start.</param>
/// <param name="VisemeName">Mouth shape label (AA, EE, IH, OH, OU, FV, MBP, L, WQ, CH, TH).</param>
/// <param name="Weight">Blend weight in [0, 1].</param>
/// <remarks>
/// Not yet verified against a real Gemini Live session.
/// Actual phoneme/viseme support depends on Gemini Live API availability and model capability.
/// </remarks>
public sealed record VoiceVisemeFrame(double TimeSeconds, string VisemeName, double Weight);
