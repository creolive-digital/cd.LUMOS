using System.Text.Json.Serialization;

namespace Lumos.Mobile.Auth;

// DTOs for Phase 04: Profile, Memory, and Persistent Conversation API calls.

/// <summary>Owner profile as returned by /api/browser/profile.</summary>
public sealed record OwnerProfileDto(
    [property: JsonPropertyName("displayName")] string DisplayName,
    [property: JsonPropertyName("preferredLanguage")] string PreferredLanguage,
    [property: JsonPropertyName("responseStyle")] string ResponseStyle,
    [property: JsonPropertyName("preferredAvatar")] string? PreferredAvatar,
    [property: JsonPropertyName("timeZoneId")] string? TimeZoneId,
    [property: JsonPropertyName("explicitPreferences")] string? ExplicitPreferences,
    [property: JsonPropertyName("memoryEnabled")] bool MemoryEnabled,
    [property: JsonPropertyName("conversationRetentionDays")] int ConversationRetentionDays,
    [property: JsonPropertyName("updatedAtUtc")] DateTimeOffset? UpdatedAtUtc)
{
    /// <summary>Default constructor for JSON deserialization; uses safe defaults for all fields.</summary>
    public OwnerProfileDto() : this("Owner", "en", "conversational", null, null, null, true, 365, null) { }
}

/// <summary>Memory record as returned by /api/browser/memory.</summary>
public sealed record MemoryRecordDto(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("category")] string Category,
    [property: JsonPropertyName("content")] string Content,
    [property: JsonPropertyName("sourceType")] string SourceType,
    [property: JsonPropertyName("isOwnerConfirmed")] bool IsOwnerConfirmed,
    [property: JsonPropertyName("confidenceScore")] float ConfidenceScore,
    [property: JsonPropertyName("retentionPolicy")] string RetentionPolicy,
    [property: JsonPropertyName("createdAtUtc")] DateTimeOffset CreatedAtUtc,
    [property: JsonPropertyName("updatedAtUtc")] DateTimeOffset UpdatedAtUtc);

/// <summary>Paginated memory list from /api/browser/memory.</summary>
public sealed record MemoryListDto(
    [property: JsonPropertyName("items")] MemoryRecordDto[] Items,
    [property: JsonPropertyName("totalCount")] int TotalCount,
    [property: JsonPropertyName("offset")] int Offset,
    [property: JsonPropertyName("limit")] int Limit);

/// <summary>Request to create or update a memory record.</summary>
public sealed record CreateMemoryRequest(
    [property: JsonPropertyName("category")] string Category,
    [property: JsonPropertyName("content")] string Content,
    [property: JsonPropertyName("retentionPolicy")] string? RetentionPolicy = null);

/// <summary>Patch request for memory content or category.</summary>
public sealed record UpdateMemoryRequest(
    [property: JsonPropertyName("content")] string? Content = null,
    [property: JsonPropertyName("category")] string? Category = null);

/// <summary>Persistent conversation summary from /api/browser/history.</summary>
public sealed record PersistentConversationDto(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("messageCount")] int MessageCount,
    [property: JsonPropertyName("createdAtUtc")] DateTimeOffset CreatedAtUtc,
    [property: JsonPropertyName("updatedAtUtc")] DateTimeOffset UpdatedAtUtc);

/// <summary>Paginated persistent conversation list from /api/browser/history.</summary>
public sealed record PersistentConversationListDto(
    [property: JsonPropertyName("items")] PersistentConversationDto[] Items,
    [property: JsonPropertyName("totalCount")] int TotalCount,
    [property: JsonPropertyName("offset")] int Offset,
    [property: JsonPropertyName("limit")] int Limit);

/// <summary>Message from a persistent conversation.</summary>
public sealed record PersistentMessageDto(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("role")] string Role,
    [property: JsonPropertyName("content")] string Content,
    [property: JsonPropertyName("createdAtUtc")] DateTimeOffset CreatedAtUtc,
    [property: JsonPropertyName("isVisible")] bool IsVisible);
