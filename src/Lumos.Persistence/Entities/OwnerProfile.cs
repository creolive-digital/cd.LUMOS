namespace Lumos.Persistence.Entities;

/// <summary>Persistent owner profile and preferences. No authentication credentials stored here.</summary>
public sealed class OwnerProfile
{
    /// <summary>Singleton profile ID; always the same well-known GUID for single-owner mode.</summary>
    public Guid Id { get; set; }
    /// <summary>Display name shown in the UI (max 100).</summary>
    public string DisplayName { get; set; } = "Owner";
    /// <summary>Preferred display language code (max 20), e.g. "en", "si".</summary>
    public string PreferredLanguage { get; set; } = "en";
    /// <summary>Preferred Gemini response style (max 50).</summary>
    public string ResponseStyle { get; set; } = "conversational";
    /// <summary>Preferred avatar model key (max 50); nullable until set.</summary>
    public string? PreferredAvatar { get; set; }
    /// <summary>Preferred voice name (max 50); nullable until set.</summary>
    public string? PreferredVoice { get; set; }
    /// <summary>IANA time-zone identifier (max 100); nullable until set.</summary>
    public string? TimeZoneId { get; set; }
    /// <summary>Free-form JSON blob for owner-defined preferences (max 4096).</summary>
    public string? ExplicitPreferences { get; set; }
    /// <summary>Whether the memory engine is enabled for this owner.</summary>
    public bool MemoryEnabled { get; set; } = true;
    /// <summary>Conversation retention in days; 0 = keep forever.</summary>
    public int ConversationRetentionDays { get; set; } = 365;
    /// <summary>UTC creation timestamp.</summary>
    public DateTimeOffset CreatedAtUtc { get; set; }
    /// <summary>UTC last-update timestamp.</summary>
    public DateTimeOffset UpdatedAtUtc { get; set; }
}
