namespace Lumos.Persistence.Entities;

/// <summary>Persisted conversation session. Only non-private conversations are stored.</summary>
public sealed class Conversation
{
    /// <summary>Stable conversation GUID.</summary>
    public Guid Id { get; set; }
    /// <summary>Display title (max 200).</summary>
    public string Title { get; set; } = "New conversation";
    /// <summary>UTC creation timestamp.</summary>
    public DateTimeOffset CreatedAtUtc { get; set; }
    /// <summary>UTC last-modified timestamp (updated when messages are added).</summary>
    public DateTimeOffset UpdatedAtUtc { get; set; }
    /// <summary>Cached message count; updated on each message insert.</summary>
    public int MessageCount { get; set; }
    /// <summary>Navigation property for messages.</summary>
    public ICollection<ConversationMessage> Messages { get; set; } = [];
    /// <summary>Navigation property for memory records sourced from this conversation.</summary>
    public ICollection<MemoryRecord> MemoryRecords { get; set; } = [];

    /// <summary>User account this conversation belongs to. Null for conversations created before accounts.</summary>
    public Guid? UserId { get; set; }

    /// <summary>Navigation property to the owning user.</summary>
    public UserAccount? User { get; set; }
}
