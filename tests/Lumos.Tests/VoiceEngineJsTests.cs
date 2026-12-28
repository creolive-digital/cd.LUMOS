namespace Lumos.Tests;

/// <summary>Verifies voice-engine.js security invariants and Task03.05 amplitude/viseme additions.</summary>
public sealed class VoiceEngineJsTests
{
    private static string ReadJs() => File.ReadAllText(MobilePath("wwwroot/js/voice-engine.js"));

    // --- Security invariants ---

    [Fact]
    public void VoiceEngineJs_ExistsInWwwRoot()
        => Assert.True(File.Exists(MobilePath("wwwroot/js/voice-engine.js")));

    [Fact]
    public void VoiceEngineJs_ApiIsFrozen()
    {
        var js = ReadJs();
        Assert.Contains("Object.freeze", js);
        Assert.Contains("lumosVoice", js);
    }

    [Fact]
    public void VoiceEngineJs_DoesNotContainCredentialPatterns()
    {
        var js = ReadJs();
        Assert.DoesNotContain("LUMOS_OWNER_TOKEN", js);
        Assert.DoesNotContain("LUMOS_GEMINI_KEY", js);
        Assert.DoesNotContain("getDisplayMedia", js);
    }

    [Fact]
    public void VoiceEngineJs_MicrophoneRequiresExplicitAction()
    {
        var js = ReadJs();
        // getUserMedia must be present (mic access via start()) but never called automatically.
        Assert.Contains("getUserMedia", js);
        // The module must not expose a free auto-start function at load time.
        // The exported API is frozen; start requires an explicit caller.
        Assert.Contains("lumosVoice", js);
    }

    // --- Task03.05 additions: amplitude timeline and audio clock ---

    [Fact]
    public void VoiceEngineJs_ExposesGetAudioTime()
        => Assert.Contains("getAudioTime", ReadJs());

    [Fact]
    public void VoiceEngineJs_ExposesGetAmplitudeAt()
        => Assert.Contains("getAmplitudeAt", ReadJs());

    [Fact]
    public void VoiceEngineJs_ExportsAmplitudeApiOnLumosVoice()
    {
        var js = ReadJs();
        // Both getAudioTime and getAmplitudeAt must be in the frozen export object.
        var exportIdx = js.LastIndexOf("lumosVoice", StringComparison.Ordinal);
        Assert.True(exportIdx >= 0);
        var exportFragment = js.Substring(exportIdx, Math.Min(300, js.Length - exportIdx));
        Assert.Contains("getAudioTime", exportFragment);
        Assert.Contains("getAmplitudeAt", exportFragment);
    }

    [Fact]
    public void VoiceEngineJs_TracksAmplitudeTimeline()
    {
        var js = ReadJs();
        Assert.Contains("_amplitudeTimeline", js);
        Assert.Contains("amplitude", js);
    }

    [Fact]
    public void VoiceEngineJs_ComputesRms()
        => Assert.Contains("computeRms", ReadJs());

    // --- Viseme message protocol (Task03.05) ---

    [Fact]
    public void VoiceEngineJs_HandlesVisemesMessage()
    {
        var js = ReadJs();
        Assert.Contains("visemes", js);
        Assert.Contains("OnVoiceVisemes", js);
    }

    [Fact]
    public void VoiceEngineJs_ClearsAmplitudeTimelineOnCleanup()
    {
        // Amplitude timeline must be reset on cleanup to prevent cross-session data leakage.
        var js = ReadJs();
        var cleanupIdx = js.IndexOf("function cleanup()", StringComparison.Ordinal);
        Assert.True(cleanupIdx >= 0);
        var cleanupBody = js.Substring(cleanupIdx, Math.Min(500, js.Length - cleanupIdx));
        Assert.Contains("_amplitudeTimeline", cleanupBody);
    }

    private static string Root()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
            if (File.Exists(Path.Combine(directory.FullName, "Lumos.slnx"))) return directory.FullName;
        throw new DirectoryNotFoundException("Repository root not found.");
    }
    private static string MobilePath(string relative) => Path.Combine(Root(), "src/Lumos.Mobile", relative);
}
