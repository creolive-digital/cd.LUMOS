using System.Text.Json.Serialization;
using Lumos.Contracts;

namespace Lumos.Brain;

/// <summary>Conversation roles; assistant maps to Gemini's model role, never to a system instruction.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<ConversationRole>))]
public enum ConversationRole
{
    /// <summary>Explicit owner-submitted untrusted text.</summary>
    User,
    /// <summary>Visible model answer, with flagged thoughts excluded by the adapter.</summary>
    Assistant
}

/// <summary>Allowlisted conversation outcomes without provider diagnostics or personal text.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<ConversationStatus>))]
public enum ConversationStatus
{
    /// <summary>Operation completed.</summary>
    Succeeded,
    /// <summary>Input or proposed update violates bounds.</summary>
    InvalidRequest,
    /// <summary>Session absent, expired, deleted or owned by another identity.</summary>
    NotFound,
    /// <summary>Bounded session registry is full.</summary>
    CapacityExceeded,
    /// <summary>Bounded session operation queue is full.</summary>
    Busy,
    /// <summary>Caller cancelled before commit.</summary>
    Cancelled,
    /// <summary>Conversation or provider deadline elapsed.</summary>
    DeadlineExceeded,
    /// <summary>Provider configuration is unavailable.</summary>
    ProviderUnavailable,
    /// <summary>Provider did not produce an acceptable visible answer.</summary>
    ProviderFailed,
    /// <summary>Application-level authenticated tool authorization was absent.</summary>
    Forbidden
}

/// <summary>Immutable visible conversation message; data is never executed.</summary>
/// <param name="MessageId">Unique server-generated message ID.</param>
/// <param name="Role">Server-selected user or assistant role.</param>
/// <param name="Content">Bounded untrusted visible text.</param>
/// <param name="CreatedAtUtc">Server UTC timestamp.</param>
public sealed record ConversationMessage(Guid MessageId, ConversationRole Role, string Content, DateTimeOffset CreatedAtUtc)
{
    /// <summary>Sanitized application evidence on assistant turns; no opaque protocol metadata.</summary>
    public IReadOnlyList<ToolExecutionMetadata> Executions { get; init; } = [];
    /// <summary>Omits content from diagnostic formatting.</summary>
    public override string ToString() => $"ConversationMessage: {MessageId} {Role}";
}

/// <summary>Bounded immutable history snapshot; owner mapping remains private to the store.</summary>
/// <param name="ConversationId">Unique server-generated session ID.</param>
/// <param name="CreatedAtUtc">Creation time.</param>
/// <param name="ExpiresAtUtc">Fixed absolute expiry, not extended by traffic.</param>
/// <param name="Messages">Read-only complete user/assistant turns.</param>
public sealed record ConversationSession(Guid ConversationId, DateTimeOffset CreatedAtUtc,
    DateTimeOffset ExpiresAtUtc, IReadOnlyList<ConversationMessage> Messages)
{
    /// <summary>Omits all message content from formatting.</summary>
    public override string ToString() => $"ConversationSession: {ConversationId}";
}

/// <summary>Metadata-only list item, without history or owner credentials.</summary>
/// <param name="ConversationId">Session identifier.</param>
/// <param name="CreatedAtUtc">UTC creation.</param>
/// <param name="ExpiresAtUtc">Absolute UTC expiry.</param>
/// <param name="MessageCount">Retained visible messages.</param>
public sealed record ConversationSummary(Guid ConversationId, DateTimeOffset CreatedAtUtc, DateTimeOffset ExpiresAtUtc, int MessageCount);

/// <summary>One explicit text turn; clients cannot submit roles, owners, tools or system instructions.</summary>
/// <param name="Text">Bounded user text, sent only on explicit submission.</param>
/// <param name="MaxOutputTokens">Output token cap,1–1024.</param>
/// <param name="AuthorizeTransientFailover">Per-request availability-only permission; target approval is still required.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ConversationMessageRequest(string Text, int MaxOutputTokens = 256, bool AuthorizeTransientFailover = false)
{
    /// <summary>Explicit opt-in to the two Owner-authorized read-only functions; false preserves text-only behavior.</summary>
    public bool EnableTools { get; init; }
    /// <summary>Separate opt-in to Codex metadata/proposal tools; never approval or source sharing.</summary>
    public bool EnableCodexTools { get; init; }
    /// <summary>Prevents accidental submitted-text disclosure.</summary>
    public override string ToString() => "ConversationMessageRequest [REDACTED]";
}

/// <summary>Typed safe service/API outcome; unsuccessful operations never include newly submitted content.</summary>
/// <param name="Status">Safe operation status.</param>
/// <param name="Session">Successful bounded history, otherwise null.</param>
/// <param name="Generation">Sanitized attempt/status/usage; text is omitted because it is already in successful history.</param>
public sealed record ConversationOutcome(ConversationStatus Status, ConversationSession? Session = null, GenerationResult? Generation = null)
{
    /// <summary>Actual invocation evidence, including failures after execution; model text is not proof.</summary>
    public IReadOnlyList<ToolExecutionMetadata> Executions { get; init; } = [];
    /// <summary>Logical model requests; availability retries are separately reflected in attempt/usage counters.</summary>
    public int ModelRounds { get; init; }
    /// <summary>Formats safe status only.</summary>
    public override string ToString() => $"ConversationOutcome: {Status}";
}
