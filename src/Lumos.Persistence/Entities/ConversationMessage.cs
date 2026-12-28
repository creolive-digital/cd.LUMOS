namespace Lumos.Persistence.Entities;

/// <summary>A single visible or hidden message within a persisted conversation.</summary>
public sealed class ConversationMessage
{
    /// <summary>Stable message GUID.</summary>
    public Guid Id { get; set; }
    /// <summary>FK → Conversation; cascade delete.</summary>
    public Guid ConversationId { get; set; }
    /// <summary>"user" or "assistant".</summary>
    public string Role { get; set; } = "user";
    /// <summary>Visible text content (max 32000). No raw provider payloads, reasoning or thought signatures.</summary>
    public string Content { get; set; } = string.Empty;
    /// <summary>UTC creation timestamp.</summary>
    public DateTimeOffset CreatedAtUtc { get; set; }
    /// <summary>Whether the message is shown in the UI (false for hidden system messages).</summary>
    public bool IsVisible { get; set; } = true;
    /// <summary>Navigation property to parent conversation.</summary>
    public Conversation? Conversation { get; set; }
}
