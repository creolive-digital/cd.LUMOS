using System.Text.Json;

namespace Lumos.Mobile.Preferences;

/// <summary>Approved static portrait identities; neither value implies a loaded human asset.</summary>
public enum AvatarChoice
{
    /// <summary>Owner-approved male concept.</summary>
    Male,
    /// <summary>Owner-approved female concept.</summary>
    Female
}

/// <summary>Display-language preference only; full UI translation is deferred.</summary>
public enum DisplayLanguage
{
    /// <summary>English preference.</summary>
    English,
    /// <summary>Sinhala preference.</summary>
    Sinhala,
    /// <summary>Mixed Sinhala/English preference.</summary>
    Mixed
}

/// <summary>Immutable nonsecret appearance preferences. Never carries identity, messages or credentials.</summary>
/// <param name="Avatar">Approved portrait selection.</param>
/// <param name="Language">Preferred future conversation/display language.</param>
/// <param name="ReducedMotion">User request to suppress optional motion, in addition to OS preference.</param>
public sealed record UiPreferences(AvatarChoice Avatar, DisplayLanguage Language, bool ReducedMotion)
{
    /// <summary>Safe defaults when storage is missing, invalid or unavailable.</summary>
    public static UiPreferences Default { get; } = new(AvatarChoice.Female, DisplayLanguage.English, false);
}

/// <summary>Closed, versioned and bounded storage format; unknown fields and enum values reset safely.</summary>
public static class PreferenceCodec
{
    /// <summary>Maximum accepted storage string length, in UTF-16 characters.</summary>
    public const int MaximumLength = 256;

    /// <summary>Checks enum membership; null or undefined values return false.</summary>
    /// <param name="value">Nonsecret preferences.</param>
    /// <returns>True for known avatar and language values.</returns>
    public static bool IsValid(UiPreferences value) => value is not null
        && Enum.IsDefined(value.Avatar) && Enum.IsDefined(value.Language);

    /// <summary>Reads only the exact version/avatar/language/reducedMotion schema; invalid input yields defaults.</summary>
    /// <param name="json">Untrusted browser string, null or at most 256 characters.</param>
    /// <returns>Validated preferences; no exceptions for malformed JSON.</returns>
    public static UiPreferences Decode(string? json)
    {
        if (string.IsNullOrWhiteSpace(json) || json.Length > MaximumLength) return UiPreferences.Default;
        try
        {
            using var document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 2 });
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return UiPreferences.Default;
            var properties = root.EnumerateObject().ToArray();
            if (properties.Length != 4 || properties.Select(p => p.Name).Distinct(StringComparer.Ordinal).Count() != 4
                || properties.Any(p => p.Name is not ("version" or "avatar" or "language" or "reducedMotion"))) return UiPreferences.Default;
            if (!root.GetProperty("version").TryGetInt32(out var version) || version != 1
                || root.GetProperty("avatar").ValueKind != JsonValueKind.String
                || root.GetProperty("language").ValueKind != JsonValueKind.String
                || root.GetProperty("reducedMotion").ValueKind is not (JsonValueKind.True or JsonValueKind.False)) return UiPreferences.Default;
            var avatarText = root.GetProperty("avatar").GetString();
            var languageText = root.GetProperty("language").GetString();
            if (avatarText is not ("Male" or "Female") || languageText is not ("English" or "Sinhala" or "Mixed")) return UiPreferences.Default;
            return new(Enum.Parse<AvatarChoice>(avatarText), Enum.Parse<DisplayLanguage>(languageText), root.GetProperty("reducedMotion").GetBoolean());
        }
        catch (JsonException) { return UiPreferences.Default; }
        catch (InvalidOperationException) { return UiPreferences.Default; }
    }

    /// <summary>Serializes only the three allowlisted appearance values plus format version.</summary>
    /// <param name="value">Valid appearance values.</param>
    /// <returns>Small JSON string without secrets or other application state.</returns>
    /// <exception cref="ArgumentException">Unknown enum or null preferences.</exception>
    public static string Encode(UiPreferences value)
    {
        if (!IsValid(value)) throw new ArgumentException("Invalid UI preference.", nameof(value));
        return JsonSerializer.Serialize(new { version = 1, avatar = value.Avatar.ToString(), language = value.Language.ToString(), reducedMotion = value.ReducedMotion });
    }
}
