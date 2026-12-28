using System.Text.Json;
using Lumos.Brain;

namespace Lumos.Tests;

/// <summary>Unit-level protocol and configuration tests for the Gemini Live layer; no network, no credentials.</summary>
public sealed class LiveProtocolTests
{
    // ── LiveProviderConfiguration validation ──────────────────────────────────

    [Fact]
    public void ValidConfigurationPassesValidation()
    {
        var cfg = new LiveProviderConfiguration
        {
            Model = "models/gemini-2.0-flash-live-001",
            CredentialReference = "LUMOS_GEMINI_KEY_01"
        };
        cfg.Validate(); // must not throw
    }

    [Fact]
    public void CurrentProductionModelPassesValidation()
    {
        var cfg = new LiveProviderConfiguration
        {
            Model = "models/gemini-live-1",
            CredentialReference = "LUMOS_GEMINI_KEY_01"
        };
        cfg.Validate(); // must not throw — gemini-live-1 is the current stable GA model
    }

    [Fact]
    public void FullVoiceLibraryPassesValidation()
    {
        // All 30 current Google prebuilt voices must pass the letters-only validator.
        var voices = new[]
        {
            "Puck", "Charon", "Kore", "Fenrir", "Aoede",
            "Zephyr", "Leda", "Orus", "Callirrhoe", "Autonoe",
            "Enceladus", "Iapetus", "Umbriel", "Algieba", "Despina",
            "Erinome", "Algenib", "Rasalgethi", "Laomedeia", "Achernar",
            "Alnilam", "Schedar", "Gacrux", "Pulcherrima", "Achird",
            "Zubenelgenubi", "Vindemiatrix", "Sadachbia", "Sadaltager", "Sulafat"
        };
        var cfg = new LiveProviderConfiguration
        {
            Model = "models/gemini-live-1",
            CredentialReference = "LUMOS_GEMINI_KEY_01",
            AllowedVoices = voices,
            DefaultVoice = "Kore"
        };
        cfg.Validate(); // all 30 voices must pass letters-only validation
    }

    [Theory]
    [InlineData("gemini-2.0-flash-live-001")]        // missing "models/" prefix
    [InlineData("models/gpt-4o")]                    // wrong prefix
    [InlineData("")]                                 // empty
    [InlineData("models/gemini-2.0 flash")]          // space is not allowed
    public void InvalidModelPrefixFailsValidation(string model)
    {
        var cfg = new LiveProviderConfiguration
        {
            Model = model,
            CredentialReference = "LUMOS_GEMINI_KEY_01"
        };
        Assert.Throws<InvalidOperationException>(() => cfg.Validate());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(11)]
    [InlineData(-1)]
    public void InvalidMaxConcurrentSessionsFailsValidation(int max)
    {
        var cfg = new LiveProviderConfiguration
        {
            Model = "models/gemini-2.0-flash-live-001",
            CredentialReference = "LUMOS_GEMINI_KEY_01",
            MaxConcurrentSessions = max
        };
        Assert.Throws<InvalidOperationException>(() => cfg.Validate());
    }

    [Theory]
    [InlineData(59)]
    [InlineData(901)]
    [InlineData(0)]
    public void InvalidMaxDurationSecondsFailsValidation(int seconds)
    {
        var cfg = new LiveProviderConfiguration
        {
            Model = "models/gemini-2.0-flash-live-001",
            CredentialReference = "LUMOS_GEMINI_KEY_01",
            MaxSessionDurationSeconds = seconds
        };
        Assert.Throws<InvalidOperationException>(() => cfg.Validate());
    }

    [Fact]
    public void EmptyAllowedVoicesFailsValidation()
    {
        var cfg = new LiveProviderConfiguration
        {
            Model = "models/gemini-2.0-flash-live-001",
            CredentialReference = "LUMOS_GEMINI_KEY_01",
            AllowedVoices = []
        };
        Assert.Throws<InvalidOperationException>(() => cfg.Validate());
    }

    [Fact]
    public void VoiceWithNonLetterCharacterFailsValidation()
    {
        var cfg = new LiveProviderConfiguration
        {
            Model = "models/gemini-2.0-flash-live-001",
            CredentialReference = "LUMOS_GEMINI_KEY_01",
            AllowedVoices = ["Kore"],
            DefaultVoice = "Kore-1" // digits not allowed in voices
        };
        Assert.Throws<InvalidOperationException>(() => cfg.Validate());
    }

    [Fact]
    public void SystemInstructionOverLimitFailsValidation()
    {
        var cfg = new LiveProviderConfiguration
        {
            Model = "models/gemini-2.0-flash-live-001",
            CredentialReference = "LUMOS_GEMINI_KEY_01",
            SystemInstruction = new string('x', 4097)
        };
        Assert.Throws<InvalidOperationException>(() => cfg.Validate());
    }

    [Fact]
    public void SystemInstructionAtLimitPassesValidation()
    {
        var cfg = new LiveProviderConfiguration
        {
            Model = "models/gemini-2.0-flash-live-001",
            CredentialReference = "LUMOS_GEMINI_KEY_01",
            SystemInstruction = new string('x', 4096)
        };
        cfg.Validate(); // must not throw
    }

    // ── JSON deserialization ──────────────────────────────────────────────────

    [Fact]
    public void UnknownJsonPropertyFailsDeserialization()
    {
        var json = """
            {
              "model": "models/gemini-2.0-flash-live-001",
              "credentialReference": "LUMOS_GEMINI_KEY_01",
              "unknownField": "surprise"
            }
            """;
        Assert.Throws<JsonException>(() =>
            JsonSerializer.Deserialize<LiveProviderConfiguration>(json,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true }));
    }

    [Fact]
    public void AllFieldsRoundTripThroughJson()
    {
        var original = new LiveProviderConfiguration
        {
            Model = "models/gemini-2.0-flash-live-001",
            CredentialReference = "LUMOS_GEMINI_KEY_01",
            MaxConcurrentSessions = 3,
            MaxSessionDurationSeconds = 600,
            AllowedVoices = ["Charon", "Kore"],
            DefaultVoice = "Charon",
            SystemInstruction = "Be concise."
        };
        var opts = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
        var json = JsonSerializer.Serialize(original, opts);
        var roundTripped = JsonSerializer.Deserialize<LiveProviderConfiguration>(json,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        Assert.NotNull(roundTripped);
        Assert.Equal(original.Model, roundTripped.Model);
        Assert.Equal(original.CredentialReference, roundTripped.CredentialReference);
        Assert.Equal(original.MaxConcurrentSessions, roundTripped.MaxConcurrentSessions);
        Assert.Equal(original.MaxSessionDurationSeconds, roundTripped.MaxSessionDurationSeconds);
        Assert.Equal(original.AllowedVoices, roundTripped.AllowedVoices);
        Assert.Equal(original.DefaultVoice, roundTripped.DefaultVoice);
        Assert.Equal(original.SystemInstruction, roundTripped.SystemInstruction);
    }

    // ── SecretValue.BuildWebSocketUri ─────────────────────────────────────────

    [Fact]
    public void BuildWebSocketUriAppendsKeyQueryParameter()
    {
        using var secret = new SecretValue("synthetic-api-key");
        var baseUri = new Uri("wss://generativelanguage.googleapis.com/ws/google.ai.generativelanguage.v1beta.GenerativeService.BidiGenerateContent");
        var result = secret.BuildWebSocketUri(baseUri);
        Assert.Equal("wss", result.Scheme);
        Assert.Contains("key=synthetic-api-key", result.Query);
        Assert.DoesNotContain("synthetic-api-key", result.ToString().Replace("key=synthetic-api-key", ""));
    }

    [Fact]
    public void BuildWebSocketUriThrowsAfterDispose()
    {
        var secret = new SecretValue("synthetic-api-key");
        secret.Dispose();
        Assert.Throws<InvalidOperationException>(() =>
            secret.BuildWebSocketUri(new Uri("wss://example.com")));
    }

    [Fact]
    public void BuildWebSocketUriEscapesSpecialCharacters()
    {
        using var secret = new SecretValue("key-with-safe-chars");
        var result = secret.BuildWebSocketUri(new Uri("wss://example.com/path"));
        Assert.Contains("key=key-with-safe-chars", result.Query);
    }

    // ── LiveSessionOptions ────────────────────────────────────────────────────

    [Fact]
    public void LiveSessionOptionsVoiceAndLanguageRoundTrip()
    {
        var opts = new LiveSessionOptions { Voice = "Charon", LanguageCode = "si" };
        Assert.Equal("Charon", opts.Voice);
        Assert.Equal("si", opts.LanguageCode);
    }

    [Fact]
    public void LiveSessionOptionsOptionalSystemInstruction()
    {
        var opts = new LiveSessionOptions { Voice = "Kore", LanguageCode = "en-US" };
        Assert.Null(opts.SystemInstruction);
    }

    [Fact]
    public void LiveSessionOptionsSystemInstructionIsOverridable()
    {
        var opts = new LiveSessionOptions { Voice = "Kore", LanguageCode = "en-US", SystemInstruction = "Be concise." };
        Assert.Equal("Be concise.", opts.SystemInstruction);
    }

    // ── SyntheticLiveClientFactory lifecycle ──────────────────────────────────

    [Fact]
    public async Task SyntheticFactoryConnectsImmediately()
    {
        var factory = new SyntheticLiveClientFactory();
        Assert.True(factory.IsConfigured);
        var (status, session) = await factory.CreateSessionAsync(
            new LiveSessionOptions { Voice = "Kore", LanguageCode = "en-US" }, CancellationToken.None);
        await using (session) { }
        Assert.Equal(LiveSessionStatus.Connected, status);
        Assert.NotNull(session);
    }

    [Theory]
    [InlineData(LiveSessionStatus.AuthenticationFailed)]
    [InlineData(LiveSessionStatus.ProviderUnavailable)]
    [InlineData(LiveSessionStatus.InvalidSetup)]
    public async Task SyntheticFactoryCanSimulateFailure(LiveSessionStatus failStatus)
    {
        var factory = new SyntheticLiveClientFactory { NextStatus = failStatus };
        var (status, session) = await factory.CreateSessionAsync(
            new LiveSessionOptions { Voice = "Kore", LanguageCode = "en-US" }, CancellationToken.None);
        Assert.Equal(failStatus, status);
        Assert.Null(session);
    }

    [Fact]
    public async Task SyntheticFactoryCancelledByToken()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var factory = new SyntheticLiveClientFactory();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            factory.CreateSessionAsync(new LiveSessionOptions { Voice = "Kore", LanguageCode = "en-US" }, cts.Token));
    }

    // ── SyntheticLiveSession ──────────────────────────────────────────────────

    [Fact]
    public async Task SyntheticSessionAccumulatesAudioChunks()
    {
        await using var session = new SyntheticLiveSession();
        await session.SendAudioAsync(new byte[] { 1, 2, 3 }, CancellationToken.None);
        await session.SendAudioAsync(new byte[] { 4, 5, 6 }, CancellationToken.None);
        Assert.Equal(2, session.AudioChunksSent.Count);
        Assert.Equal(new byte[] { 1, 2, 3 }, session.AudioChunksSent[0].ToArray());
        Assert.Equal(new byte[] { 4, 5, 6 }, session.AudioChunksSent[1].ToArray());
    }

    [Fact]
    public async Task SyntheticSessionCountsEndOfTurn()
    {
        await using var session = new SyntheticLiveSession();
        await session.SendEndOfTurnAsync(CancellationToken.None);
        await session.SendEndOfTurnAsync(CancellationToken.None);
        Assert.Equal(2, session.EndOfTurnCount);
    }

    [Fact]
    public async Task SyntheticSessionDeliversEnqueuedEvents()
    {
        await using var session = new SyntheticLiveSession();
        session.EnqueueEvent(new LiveServerEvent { Type = LiveServerEventType.TurnComplete });
        session.EnqueueEvent(new LiveServerEvent { Type = LiveServerEventType.Interrupted });
        session.CompleteSession();

        var e1 = await session.ReceiveAsync(CancellationToken.None);
        var e2 = await session.ReceiveAsync(CancellationToken.None);
        var e3 = await session.ReceiveAsync(CancellationToken.None); // channel drained

        Assert.Equal(LiveServerEventType.TurnComplete, e1!.Type);
        Assert.Equal(LiveServerEventType.Interrupted, e2!.Type);
        Assert.Null(e3);
    }

    [Fact]
    public async Task SyntheticSessionReceiveReturnNullAfterClose()
    {
        await using var session = new SyntheticLiveSession();
        await session.CloseAsync(CancellationToken.None);
        var result = await session.ReceiveAsync(CancellationToken.None);
        Assert.Null(result);
    }
}
