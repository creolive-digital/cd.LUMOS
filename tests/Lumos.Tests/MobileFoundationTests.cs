using System.Buffers.Binary;
using System.Text.Json;
using Lumos.Mobile.Components;
using Lumos.Mobile.Preferences;
using Microsoft.JSInterop;

namespace Lumos.Tests;

/// <summary>Exercises actual browser-safe preference logic and public-shell security boundaries without credentials.</summary>
public sealed class MobileFoundationTests
{
    /// <summary>Validates both avatar choices and each supported language survive the exact closed schema.</summary>
    [Theory]
    [InlineData(AvatarChoice.Male, DisplayLanguage.English, false)]
    [InlineData(AvatarChoice.Female, DisplayLanguage.English, true)]
    [InlineData(AvatarChoice.Male, DisplayLanguage.Sinhala, true)]
    [InlineData(AvatarChoice.Female, DisplayLanguage.Sinhala, false)]
    [InlineData(AvatarChoice.Male, DisplayLanguage.Mixed, false)]
    [InlineData(AvatarChoice.Female, DisplayLanguage.Mixed, true)]
    public void PreferencesRoundTrip(AvatarChoice avatar, DisplayLanguage language, bool reducedMotion)
    {
        var value = new UiPreferences(avatar, language, reducedMotion);
        var encoded = PreferenceCodec.Encode(value);
        Assert.True(encoded.Length <= PreferenceCodec.MaximumLength);
        Assert.Equal(value, PreferenceCodec.Decode(encoded));
        using var document = JsonDocument.Parse(encoded);
        Assert.Equal(["avatar", "language", "reducedMotion", "version"], document.RootElement.EnumerateObject().Select(p => p.Name).Order());
    }

    /// <summary>Corrupted, ambiguous, excessive and extra-field inputs safely reset rather than becoming UI state.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-json")]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("{\"version\":2,\"avatar\":\"Male\",\"language\":\"English\",\"reducedMotion\":false}")]
    [InlineData("{\"version\":1,\"avatar\":\"male\",\"language\":\"English\",\"reducedMotion\":false}")]
    [InlineData("{\"version\":1,\"avatar\":\"0\",\"language\":\"English\",\"reducedMotion\":false}")]
    [InlineData("{\"version\":1,\"avatar\":\"Male\",\"language\":\"Unknown\",\"reducedMotion\":false}")]
    [InlineData("{\"version\":1,\"avatar\":\"Male\",\"language\":\"English\",\"reducedMotion\":\"false\"}")]
    [InlineData("{\"version\":1,\"avatar\":\"Male\",\"language\":\"English\",\"reducedMotion\":false,\"token\":\"synthetic\"}")]
    [InlineData("{\"version\":1,\"avatar\":\"Male\",\"avatar\":\"Female\",\"reducedMotion\":false}")]
    [InlineData("{\"version\":\"1\",\"avatar\":\"Male\",\"language\":\"English\",\"reducedMotion\":false}")]
    [InlineData("{\"version\":{},\"avatar\":\"Male\",\"language\":\"English\",\"reducedMotion\":false}")]
    [InlineData("{\"version\":1,\"avatar\":{\"nested\":{\"invalid\":true}},\"language\":\"English\",\"reducedMotion\":false}")]
    public void CorruptedPreferencesRecover(string? json) => Assert.Equal(UiPreferences.Default, PreferenceCodec.Decode(json));

    /// <summary>Bounds memory and rejects undefined enum values before serialization or state changes.</summary>
    [Fact]
    public void OversizeAndInvalidEnumsAreRejected()
    {
        Assert.Equal(UiPreferences.Default, PreferenceCodec.Decode(new string('x', 257)));
        Assert.Throws<ArgumentException>(() => PreferenceCodec.Encode(new((AvatarChoice)999, DisplayLanguage.English, false)));
        Assert.Throws<ArgumentException>(() => PreferenceCodec.Encode(new(AvatarChoice.Male, (DisplayLanguage)999, false)));
    }

    /// <summary>Loads only once and verifies avatar switching persists actual validated state without other data.</summary>
    [Fact]
    public async Task SelectionSwitchesPersistsAndNotifies()
    {
        var browser = new PreferenceBrowser();
        var store = new PreferenceStore(browser);
        var notifications = 0;
        store.Changed += () => notifications++;
        await store.InitializeAsync(CancellationToken.None);
        await store.InitializeAsync(CancellationToken.None);
        await store.UpdateAsync(new(AvatarChoice.Male, DisplayLanguage.Mixed, true), CancellationToken.None);
        Assert.Equal(1, browser.Reads);
        Assert.Equal(2, notifications);
        Assert.True(store.IsReady);
        Assert.True(store.StorageAvailable);
        Assert.Equal(store.Current, PreferenceCodec.Decode(browser.Stored));
        var reloaded = new PreferenceStore(browser);
        await reloaded.InitializeAsync(CancellationToken.None);
        Assert.Equal(store.Current, reloaded.Current);
        await store.UpdateAsync(store.Current with { Avatar = AvatarChoice.Female }, CancellationToken.None);
        Assert.Equal(AvatarChoice.Female, PreferenceCodec.Decode(browser.Stored).Avatar);
    }

    /// <summary>Malformed existing storage recovers without clearing unrelated browser data.</summary>
    [Fact]
    public async Task CorruptedStorageRecovers()
    {
        var browser = new PreferenceBrowser { Stored = "{broken" };
        var store = new PreferenceStore(browser);
        await store.InitializeAsync(CancellationToken.None);
        Assert.Equal(UiPreferences.Default, store.Current);
        Assert.Equal("{broken", browser.Stored);
    }

    /// <summary>Denied read/write storage preserves a usable local UI and explicit nonpersistent status.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UnavailableStorageUsesTabMemory(bool throws)
    {
        var browser = new PreferenceBrowser { Available = false, Throws = throws };
        var store = new PreferenceStore(browser);
        await store.InitializeAsync(CancellationToken.None);
        await store.UpdateAsync(UiPreferences.Default with { Avatar = AvatarChoice.Male }, CancellationToken.None);
        Assert.True(store.IsReady);
        Assert.False(store.StorageAvailable);
        Assert.Equal(AvatarChoice.Male, store.Current.Avatar);
        Assert.Null(browser.Stored);
    }

    /// <summary>Cancellation before initialization cannot perform browser I/O or fabricate ready state.</summary>
    [Fact]
    public async Task PreferenceCancellationPropagates()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var browser = new PreferenceBrowser();
        var store = new PreferenceStore(browser);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => store.InitializeAsync(cancellation.Token));
        Assert.Equal(0, browser.Reads);
        Assert.False(store.IsReady);
    }

    /// <summary>Concurrent updates serialize through the real store and leave persisted/current values consistent.</summary>
    [Fact]
    public async Task PreferenceUpdatesAreSerialized()
    {
        var browser = new PreferenceBrowser();
        var store = new PreferenceStore(browser);
        await Task.WhenAll(Enumerable.Range(0, 20).Select(index => store.UpdateAsync(new(index % 2 == 0 ? AvatarChoice.Male : AvatarChoice.Female, DisplayLanguage.English, index % 2 == 0), CancellationToken.None)));
        Assert.Equal(20, browser.Writes);
        Assert.Equal(store.Current, PreferenceCodec.Decode(browser.Stored));
    }

    /// <summary>Exact image paths never derive from remote input; import flags match the supplied approved portraits.</summary>
    [Theory]
    [InlineData(AvatarChoice.Male, "images/avatars/lumos-avatar-male.png")]
    [InlineData(AvatarChoice.Female, "images/avatars/lumos-avatar-female.png")]
    public void ApprovedAssetPathsAndImportFlagsAgree(AvatarChoice avatar, string path)
    {
        Assert.Equal(path, AvatarAssets.Path(avatar));
        Assert.Equal(File.Exists(Path.Combine(Root(), "src/Lumos.Mobile/wwwroot", path)), AvatarAssets.IsAvailable(avatar));
        Assert.False(AvatarAssets.IsAvailable((AvatarChoice)999));
    }

    /// <summary>Guards the supplied PNG bytes, dimensions and aspect ratio against accidental image modification.</summary>
    /// <param name="filename">Fixed approved portrait filename from theory data.</param>
    /// <param name="expectedSha256">Original owner-supplied asset SHA256.</param>
    [Theory]
    [InlineData("lumos-avatar-male.png", "153190E4D2185D397673B53BDD8B17448769842E1C79142699A43879927867B3")]
    [InlineData("lumos-avatar-female.png", "161299F1FF62FD88091EC8475B4A4689A3DE7202E85EF00CBF0524639311EF66")]
    public void ApprovedPortraitBytesArePreserved(string filename, string expectedSha256)
    {
        var image = File.ReadAllBytes(Path.Combine(Root(), "src/Lumos.Mobile/wwwroot/images/avatars", filename));
        Assert.Equal(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }, image[..8]);
        Assert.Equal(1086, BinaryPrimitives.ReadInt32BigEndian(image.AsSpan(16, 4)));
        Assert.Equal(1448, BinaryPrimitives.ReadInt32BigEndian(image.AsSpan(20, 4)));
        Assert.Equal(expectedSha256, Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(image)));
    }

    /// <summary>Manifest references the exact original square approved image and uses root-scoped standalone dark mode.</summary>
    [Fact]
    public void ManifestAndBrandingAreConsistent()
    {
        using var document = JsonDocument.Parse(Read("wwwroot/manifest.webmanifest"));
        var manifest = document.RootElement;
        Assert.Equal("LUMOS Personal AI", manifest.GetProperty("name").GetString());
        Assert.Equal("standalone", manifest.GetProperty("display").GetString());
        Assert.Equal("/", manifest.GetProperty("scope").GetString());
        Assert.Equal("/", manifest.GetProperty("start_url").GetString());
        Assert.Equal("#070D18", manifest.GetProperty("theme_color").GetString());
        Assert.Equal("#070D18", manifest.GetProperty("background_color").GetString());
        var image = File.ReadAllBytes(Path.Combine(Root(), "LUMOS-logo.png"));
        Assert.Equal(image, File.ReadAllBytes(Path.Combine(Root(), "src/Lumos.Mobile/wwwroot/images/lumos-logo.png")));
        var size = $"{BinaryPrimitives.ReadInt32BigEndian(image.AsSpan(16, 4))}x{BinaryPrimitives.ReadInt32BigEndian(image.AsSpan(20, 4))}";
        var icon = Assert.Single(manifest.GetProperty("icons").EnumerateArray());
        Assert.Equal(size, icon.GetProperty("sizes").GetString());
        Assert.Equal("images/lumos-logo.png", icon.GetProperty("src").GetString());
        Assert.Equal("12615704580A917C67F92F817F6F70ACC16B8B9EAFAC5C88982F065C2CEE220F", Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(image)));
    }

    /// <summary>Each advertised page has an explicit route and no template sample behavior.</summary>
    [Theory]
    [InlineData("Home", "/")]
    [InlineData("Onboarding", "/onboarding")]
    [InlineData("Avatars", "/avatars")]
    [InlineData("Chat", "/chat")]
    [InlineData("Devices", "/devices")]
    [InlineData("Tasks", "/tasks")]
    [InlineData("Approvals", "/approvals")]
    [InlineData("Settings", "/settings")]
    [InlineData("Login", "/login")]
    public void RequiredRouteExists(string page, string route) => Assert.Contains($"@page \"{route}\"", Read($"Pages/{page}.razor"));

    /// <summary>Browser source has no credential resolvers, backend clients, execution tools or unauthorised media capture.
    /// getUserMedia is authorised only in voice-engine.js (explicit user action, secure context, no credentials).</summary>
    [Fact]
    public void BrowserSourceCannotAccessBackendSecretsOrTools()
    {
        var folder = Path.Combine(Root(), "src/Lumos.Mobile");
        var sourceFiles = Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .Where(path => new[] { ".cs", ".razor", ".js", ".json", ".html", ".csproj" }.Contains(Path.GetExtension(path)))
            .ToList();
        // Hard prohibitions: never present in any Mobile source file.
        foreach (var path in sourceFiles)
        {
            var text = File.ReadAllText(path);
            foreach (var prohibited in new[] { "LUMOS_OWNER_TOKEN", "LUMOS_DEVICE_TOKEN", "LUMOS_GEMINI_KEY", "GetEnvironmentVariable", "Process.Start", "getDisplayMedia", "AddHttpClient", "ProjectReference Include", "AddAuthentication" })
                Assert.DoesNotContain(prohibited, text);
            // getUserMedia is authorized only in voice-engine.js with explicit user consent.
            if (!path.EndsWith("voice-engine.js"))
                Assert.DoesNotContain("getUserMedia", text);
        }
        // voice-engine.js must include the explicit-user-action security gate comment.
        var voiceEngine = Read("wwwroot/js/voice-engine.js");
        Assert.Contains("explicit user action", voiceEngine);
        Assert.Contains("getUserMedia", voiceEngine);
        Assert.Contains("disabled", Read("Components/VoiceControlPanel.razor"));
        Assert.Contains("disabled", Read("Pages/Login.razor"));
        // Real owner password form is present; type must be "password" (not text/email).
        Assert.Contains("type=\"password\"", Read("Pages/Login.razor"));
        Assert.Contains("IsAvailable(Choice) && !_imageFailed", Read("Components/AvatarPortrait.razor"));
        Assert.Contains("@onerror=\"ImageFailed\"", Read("Components/AvatarPortrait.razor"));
    }

    private static string Root()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
            if (File.Exists(Path.Combine(directory.FullName, "Lumos.slnx"))) return directory.FullName;
        throw new DirectoryNotFoundException("Repository metadata required.");
    }
    private static string Read(string path) => File.ReadAllText(Path.Combine(Root(), "src/Lumos.Mobile", path));

    private sealed class PreferenceBrowser : IJSRuntime
    {
        public string? Stored;
        public bool Available = true;
        public bool Throws;
        public int Reads;
        public int Writes;
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) => InvokeAsync<TValue>(identifier, CancellationToken.None, args);
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (Throws) throw new JSException("Synthetic storage denial");
            if (identifier == "lumosPreferences.read") { Reads++; return ValueTask.FromResult((TValue)(object)new StorageSnapshot(Stored, Available)); }
            Assert.Equal("lumosPreferences.write", identifier);
            Writes++;
            if (Available) Stored = Assert.IsType<string>(Assert.Single(args!));
            return ValueTask.FromResult((TValue)(object)Available);
        }
    }
}
