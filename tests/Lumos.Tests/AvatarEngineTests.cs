using Lumos.Mobile.Avatar;
using Lumos.Mobile.Voice;

namespace Lumos.Tests;

/// <summary>Verifies avatar engine security invariants, model/phase mappings and static asset layout.</summary>
public sealed class AvatarEngineTests
{
    // --- Model ID mapping ---

    [Theory]
    [InlineData(ReviewedAvatarModel.LumosMaleV1,   "lumos-male-v1")]
    [InlineData(ReviewedAvatarModel.LumosFemaleV1, "lumos-female-v1")]
    public void AvatarRenderer_ModelId_MapsToReviewedJsId(ReviewedAvatarModel model, string expectedId)
        => Assert.Equal(expectedId, AvatarRenderer.ModelIds[model]);

    [Fact]
    public void AvatarRenderer_NoneModel_MapsToNullId()
        => Assert.Null(AvatarRenderer.ModelIds[ReviewedAvatarModel.None]);

    [Fact]
    public void AvatarRenderer_AllReviewedModels_HaveEntry()
    {
        foreach (var model in Enum.GetValues<ReviewedAvatarModel>())
            Assert.True(AvatarRenderer.ModelIds.ContainsKey(model),
                $"ReviewedAvatarModel.{model} has no model ID entry.");
    }

    // --- VoicePhase → avatar state mapping ---

    [Theory]
    [InlineData(VoicePhase.Listening,   "listening")]
    [InlineData(VoicePhase.Speaking,    "speaking")]
    [InlineData(VoicePhase.Thinking,    "thinking")]
    [InlineData(VoicePhase.Idle,        "idle")]
    [InlineData(VoicePhase.Connecting,  "idle")]
    [InlineData(VoicePhase.Ready,       "idle")]
    [InlineData(VoicePhase.Error,       "idle")]
    [InlineData(VoicePhase.Unavailable, "idle")]
    public void AvatarRenderer_VoicePhase_MapsToExpectedState(VoicePhase phase, string expectedState)
        => Assert.Equal(expectedState, AvatarRenderer.PhaseStates[phase]);

    [Fact]
    public void AvatarRenderer_AllVoicePhases_HaveStateMapping()
    {
        foreach (var phase in Enum.GetValues<VoicePhase>())
            Assert.True(AvatarRenderer.PhaseStates.ContainsKey(phase),
                $"VoicePhase.{phase} has no avatar state mapping.");
    }

    [Fact]
    public void AvatarRenderer_PhaseStateMappings_UseOnlyKnownStates()
    {
        string[] knownStates = ["idle", "listening", "thinking", "speaking", "executing"];
        foreach (var (phase, state) in AvatarRenderer.PhaseStates)
            Assert.Contains(state, knownStates);
    }

    // --- JS security invariants ---

    [Fact]
    public void AvatarEngineJs_ExistsInWwwRoot()
        => Assert.True(File.Exists(MobilePath("wwwroot/js/avatar-engine.js")));

    [Fact]
    public void AvatarEngineJs_ExposesReviewedApi()
    {
        var js = ReadMobile("wwwroot/js/avatar-engine.js");
        Assert.Contains("lumosAvatar", js);
        Assert.Contains("Object.freeze", js);
        Assert.Contains("initialize", js);
        Assert.Contains("setState", js);
        Assert.Contains("setAudioTimeline", js);
        Assert.Contains("interrupt", js);
        Assert.Contains("dispose", js);
    }

    [Fact]
    public void AvatarEngineJs_ModelPaths_AreOnlyReviewedLocalPaths()
    {
        var js = ReadMobile("wwwroot/js/avatar-engine.js");
        // Both reviewed model paths must map to local /models/avatars/ paths — no CDN or external URLs.
        Assert.Contains("MODEL_PATHS", js);
        Assert.Contains("/models/avatars/lumos-human-male-v1.glb", js);
        Assert.Contains("/models/avatars/lumos-human-female-v1.glb", js);
        Assert.DoesNotContain("http://", js);
        Assert.DoesNotContain("https://", js);
    }

    [Fact]
    public void AvatarEngineJs_ReviewedModelIds_MatchCSharpAdapter()
    {
        var js = ReadMobile("wwwroot/js/avatar-engine.js");
        // Every non-null model ID in the C# adapter must appear in the JS MODEL_PATHS whitelist.
        foreach (var id in AvatarRenderer.ModelIds.Values.Where(v => v is not null))
            Assert.Contains(id!, js);
    }

    [Fact]
    public void AvatarEngineJs_DoesNotContainCredentialPatterns()
    {
        var js = ReadMobile("wwwroot/js/avatar-engine.js");
        Assert.DoesNotContain("getUserMedia", js);
        Assert.DoesNotContain("getDisplayMedia", js);
        Assert.DoesNotContain("LUMOS_OWNER_TOKEN", js);
        Assert.DoesNotContain("LUMOS_GEMINI_KEY", js);
    }

    [Fact]
    public void AvatarEngineJs_ModelPathsMap_IsFrozen()
    {
        // Object.freeze on MODEL_PATHS prevents runtime additions — a core security invariant.
        var js = ReadMobile("wwwroot/js/avatar-engine.js");
        var freezeIdx = js.IndexOf("Object.freeze", StringComparison.Ordinal);
        var pathsIdx = js.IndexOf("MODEL_PATHS", StringComparison.Ordinal);
        Assert.True(freezeIdx >= 0 && pathsIdx >= 0 && Math.Abs(freezeIdx - pathsIdx) < 300,
            "MODEL_PATHS should be frozen immediately after declaration.");
    }

    // --- Static asset layout ---

    [Fact]
    public void AvatarModelsDirectory_ExistsInWwwRoot()
        => Assert.True(Directory.Exists(MobilePath("wwwroot/models/avatars")));

    // --- AvatarPortrait razor preserves test-required strings ---

    [Fact]
    public void AvatarPortraitRazor_PreservesStaticImageFallbackCondition()
        => Assert.Contains("IsAvailable(Choice) && !_imageFailed", ReadMobile("Components/AvatarPortrait.razor"));

    [Fact]
    public void AvatarPortraitRazor_PreservesOnerrorHandler()
        => Assert.Contains("@onerror=\"ImageFailed\"", ReadMobile("Components/AvatarPortrait.razor"));

    [Fact]
    public void AvatarPortraitRazor_ExposesWebGlDataRenderer()
        => Assert.Contains("webgl", ReadMobile("Components/AvatarPortrait.razor"));

    private static string Root()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
            if (File.Exists(Path.Combine(directory.FullName, "Lumos.slnx"))) return directory.FullName;
        throw new DirectoryNotFoundException("Repository root not found.");
    }
    private static string MobilePath(string relative) => Path.Combine(Root(), "src/Lumos.Mobile", relative);
    private static string ReadMobile(string relative) => File.ReadAllText(MobilePath(relative));
}
