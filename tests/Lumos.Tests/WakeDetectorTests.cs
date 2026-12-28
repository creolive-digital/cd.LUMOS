using Lumos.Mobile.Voice;

namespace Lumos.Tests;

/// <summary>Verifies wake-detector.js security invariants and WakeDetectorState callbacks (Task03.07).</summary>
public sealed class WakeDetectorTests
{
    private static string ReadJs() => File.ReadAllText(MobilePath("wwwroot/js/wake-detector.js"));

    // --- JS file security invariants ---

    [Fact]
    public void WakeDetectorJs_ExistsInWwwRoot()
        => Assert.True(File.Exists(MobilePath("wwwroot/js/wake-detector.js")));

    [Fact]
    public void WakeDetectorJs_ApiIsFrozen()
    {
        var js = ReadJs();
        Assert.Contains("Object.freeze", js);
        Assert.Contains("lumosWake", js);
    }

    [Fact]
    public void WakeDetectorJs_ExposesExpectedApi()
    {
        var js = ReadJs();
        Assert.Contains("isSupported", js);
        Assert.Contains("start", js);
        Assert.Contains("stop", js);
    }

    [Fact]
    public void WakeDetectorJs_DoesNotContainCredentialPatterns()
    {
        var js = ReadJs();
        Assert.DoesNotContain("LUMOS_OWNER_TOKEN", js);
        Assert.DoesNotContain("LUMOS_GEMINI_KEY", js);
        Assert.DoesNotContain("getUserMedia", js);
        Assert.DoesNotContain("getDisplayMedia", js);
    }

    [Fact]
    public void WakeDetectorJs_PrivacyConstraintsDocumented()
    {
        // Privacy: audio goes to browser speech service (not LUMOS). Must be documented in the file.
        var js = ReadJs();
        Assert.True(
            js.Contains("browser's", StringComparison.OrdinalIgnoreCase) ||
            js.Contains("SpeechRecognition", StringComparison.OrdinalIgnoreCase),
            "wake-detector.js must document the browser speech service privacy constraint.");
    }

    [Fact]
    public void WakeDetectorJs_ExportedApiIsNotAutoInvoked()
    {
        // The module must export start but never invoke lumosWake.start() automatically.
        var js = ReadJs();
        Assert.Contains("lumosWake", js);
        // The module must not call its own exported start method on initialization.
        Assert.DoesNotContain("lumosWake.start(", js);
    }

    [Fact]
    public void WakeDetectorJs_ContainsWakePattern()
    {
        var js = ReadJs();
        Assert.Contains("WAKE_PATTERNS", js);
        Assert.Contains("hey", js);
        Assert.Contains("lumos", js);
    }

    [Fact]
    public void WakeDetectorJs_NeverCallsOnWakeWordAutomatically()
    {
        // OnWakeWord must only be called in the SpeechRecognition onresult handler.
        var js = ReadJs();
        Assert.Contains("OnWakeWord", js);
        // Must not call it outside of a speech event.
        Assert.DoesNotContain("notifyWakeWord(\"", js);
    }

    // --- VoiceVisemeFrame record ---

    [Fact]
    public void VoiceVisemeFrame_RecordPropertiesPreserved()
    {
        var frame = new VoiceVisemeFrame(1.5, "AA", 0.8);
        Assert.Equal(1.5, frame.TimeSeconds);
        Assert.Equal("AA", frame.VisemeName);
        Assert.Equal(0.8, frame.Weight);
    }

    [Fact]
    public void VoiceVisemeFrame_EqualityByValue()
    {
        var a = new VoiceVisemeFrame(0.0, "EE", 1.0);
        var b = new VoiceVisemeFrame(0.0, "EE", 1.0);
        Assert.Equal(a, b);
    }

    [Fact]
    public void VoiceVisemeFrame_NonEqualWhenDifferent()
    {
        var a = new VoiceVisemeFrame(0.0, "AA", 0.5);
        var b = new VoiceVisemeFrame(0.1, "AA", 0.5);
        Assert.NotEqual(a, b);
    }

    // --- Index.html: script tags and importmap ---

    [Fact]
    public void IndexHtml_AvatarEngineJsScriptTagPresent()
        => Assert.Contains("avatar-engine.js", ReadMobile("wwwroot/index.html"));

    [Fact]
    public void IndexHtml_WakeDetectorJsScriptTagPresent()
        => Assert.Contains("wake-detector.js", ReadMobile("wwwroot/index.html"));

    [Fact]
    public void IndexHtml_ImportmapPopulatedWithThree()
    {
        var html = ReadMobile("wwwroot/index.html");
        Assert.Contains("importmap", html);
        Assert.Contains("three", html);
        Assert.Contains("three.module.min.js", html);
    }

    private static string Root()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
            if (File.Exists(Path.Combine(directory.FullName, "Lumos.slnx"))) return directory.FullName;
        throw new DirectoryNotFoundException("Repository root not found.");
    }
    private static string MobilePath(string relative) => Path.Combine(Root(), "src/Lumos.Mobile", relative);
    private static string ReadMobile(string relative) => File.ReadAllText(MobilePath(relative));
}
