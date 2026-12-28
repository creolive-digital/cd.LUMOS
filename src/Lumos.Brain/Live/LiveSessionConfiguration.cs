using System.Text.Json;
using System.Text.Json.Serialization;

namespace Lumos.Brain;

/// <summary>Nonsecret configuration for the Gemini Live API voice provider.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record LiveProviderConfiguration
{
    /// <summary>Fully qualified Gemini Live model identifier (must start with "models/gemini-").</summary>
    public required string Model { get; init; }

    /// <summary>Environment variable reference for the API key (same format as ProviderConfiguration).</summary>
    public required string CredentialReference { get; init; }

    /// <summary>Maximum concurrent live sessions on this instance (1–10).</summary>
    public int MaxConcurrentSessions { get; init; } = 2;

    /// <summary>Local hard limit on session duration in seconds; Gemini audio-only hard limit is 900 s.</summary>
    public int MaxSessionDurationSeconds { get; init; } = 900;

    /// <summary>Allowed prebuilt voice names; restricts caller voice selection.</summary>
    public string[] AllowedVoices { get; init; } = ["Puck", "Charon", "Kore", "Fenrir", "Aoede"];

    /// <summary>Default voice when the caller supplies none or a voice not in AllowedVoices.</summary>
    public string DefaultVoice { get; init; } = "Kore";

    /// <summary>Optional system instruction for all live sessions on this provider (max 4096 chars).</summary>
    public string? SystemInstruction { get; init; }

    /// <summary>Loads nonsecret configuration from a JSON file and validates it.</summary>
    /// <param name="path">Owner-selected path to the JSON file.</param>
    /// <param name="cancellationToken">Cancels file I/O.</param>
    /// <returns>Validated configuration.</returns>
    /// <exception cref="InvalidOperationException">Missing, malformed or invalid configuration.</exception>
    public static async Task<LiveProviderConfiguration> LoadAsync(string path, CancellationToken cancellationToken)
    {
        try
        {
            await using var stream = File.OpenRead(path);
            if (stream.Length > 65536) throw new InvalidOperationException("Invalid Live configuration.");
            var config = await JsonSerializer.DeserializeAsync<LiveProviderConfiguration>(stream,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true }, cancellationToken);
            if (config is null) throw new InvalidOperationException("Invalid Live configuration.");
            config.Validate();
            return config;
        }
        catch (Exception ex) when (ex is not InvalidOperationException
            && ex is JsonException or IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            throw new InvalidOperationException("Live provider configuration is unavailable or invalid.");
        }
    }

    /// <summary>Validates all fields without resolving secrets.</summary>
    /// <exception cref="InvalidOperationException">Configuration is invalid; no values are returned in the message.</exception>
    public void Validate()
    {
        if (!SafeModel(Model) || !ProviderConfiguration.SafeReference(CredentialReference)
            || MaxConcurrentSessions is < 1 or > 10 || MaxSessionDurationSeconds is < 60 or > 900
            || AllowedVoices is not { Length: > 0 and <= 50 } || AllowedVoices.Any(v => !SafeVoice(v))
            || !SafeVoice(DefaultVoice) || SystemInstruction is { Length: > 4096 })
            throw new InvalidOperationException("Invalid Live provider configuration.");
    }

    internal static bool SafeModel(string? value) => value is { Length: > 0 and <= 128 }
        && value.StartsWith("models/gemini-", StringComparison.Ordinal)
        && value.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.' or '/');

    internal static bool SafeVoice(string? value) => value is { Length: > 0 and <= 64 }
        && value.All(char.IsAsciiLetter);
}

/// <summary>Per-session voice options resolved from caller preferences and allowed configuration.</summary>
public sealed record LiveSessionOptions
{
    /// <summary>Voice name validated against AllowedVoices.</summary>
    public required string Voice { get; init; }
    /// <summary>BCP-47 language code (e.g. "en-US", "si").</summary>
    public required string LanguageCode { get; init; }
    /// <summary>Session system instruction; null uses the provider default.</summary>
    public string? SystemInstruction { get; init; }
}
