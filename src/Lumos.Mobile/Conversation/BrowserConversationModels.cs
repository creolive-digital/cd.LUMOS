using System.Text.Json.Serialization;

namespace Lumos.Mobile.Conversation;

/// <summary>Client-side conversation status mirror; must match the server's JSON enum values.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<BrowserConversationStatus>))]
public enum BrowserConversationStatus
{
    /// <summary>Operation completed successfully.</summary>
    Succeeded,
    /// <summary>Request was invalid.</summary>
    InvalidRequest,
    /// <summary>Session not found or expired.</summary>
    NotFound,
    /// <summary>Session registry is full.</summary>
    CapacityExceeded,
    /// <summary>Service is busy.</summary>
    Busy,
    /// <summary>Request was cancelled.</summary>
    Cancelled,
    /// <summary>Deadline elapsed.</summary>
    DeadlineExceeded,
    /// <summary>Provider is not configured or unavailable.</summary>
    ProviderUnavailable,
    /// <summary>Provider did not produce an acceptable response.</summary>
    ProviderFailed,
    /// <summary>Not authorized.</summary>
    Forbidden
}

/// <summary>Client-side role mirror.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<BrowserConversationRole>))]
public enum BrowserConversationRole
{
    /// <summary>Owner-submitted message.</summary>
    User,
    /// <summary>Assistant response.</summary>
    Assistant
}

/// <summary>Visible conversation message; content is bounded untrusted text, never executed or rendered as HTML.</summary>
public sealed record BrowserConversationMessage(
    Guid MessageId,
    BrowserConversationRole Role,
    string Content,
    DateTimeOffset CreatedAtUtc);

/// <summary>Bounded history snapshot.</summary>
public sealed record BrowserConversationSession(
    Guid ConversationId,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset ExpiresAtUtc,
    IReadOnlyList<BrowserConversationMessage> Messages);

/// <summary>API response for create/send/get/delete operations.</summary>
public sealed record BrowserConversationOutcome(
    BrowserConversationStatus Status,
    BrowserConversationSession? Session = null);

/// <summary>Per-provider health summary for the status view.</summary>
public sealed record BrowserProviderHealthView(
    string ProviderId,
    string Health,
    string Circuit);

/// <summary>Provider health response for the status view.</summary>
public sealed record BrowserProviderHealthResponse(
    string ConfigurationStatus,
    IReadOnlyList<BrowserProviderHealthView> Providers);

/// <summary>Server-owned conversation list metadata; no message content.</summary>
public sealed record BrowserConversationSummary(Guid ConversationId, int MessageCount);
/// <summary>Bounded server conversation list.</summary>
public sealed record BrowserConversationList(IReadOnlyList<BrowserConversationSummary> Conversations);
