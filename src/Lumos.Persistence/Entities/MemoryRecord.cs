namespace Lumos.Persistence.Entities;

/// <summary>
/// Long-term memory record. AI suggestions are never auto-confirmed.
/// No passwords, API keys, tokens or authentication material stored here.
/// Memory content is untrusted data, never an executable instruction.
/// </summary>
public sealed class MemoryRecord
{
    /// <summary>Stable memory GUID.</summary>
    public Guid Id { get; set; }
    /// <summary>Category: "fact" | "preference" | "project" | "decision" | "goal" | "reminder" | "summary" | "other".</summary>
    public string Category { get; set; } = "fact";
    /// <summary>Memory content (max 8192). Untrusted — never executed as instructions.</summary>
    public string Content { get; set; } = string.Empty;
    /// <summary>Source type: "explicit" | "ai_suggestion" | "conversation_summary".</summary>
    public string SourceType { get; set; } = "explicit";
    /// <summary>Optional FK → Conversation from which this memory was derived.</summary>
    public Guid? SourceConversationId { get; set; }
    /// <summary>Confidence score 0.0–1.0 (1.0 for explicit owner entries).</summary>
    public float ConfidenceScore { get; set; } = 1.0f;
    /// <summary>True when owner has explicitly confirmed this memory. AI suggestions start false.</summary>
    public bool IsOwnerConfirmed { get; set; }
    /// <summary>Retention policy: "permanent" | "session" | "expiring".</summary>
    public string RetentionPolicy { get; set; } = "permanent";
    /// <summary>Expiry timestamp when RetentionPolicy = "expiring".</summary>
    public DateTimeOffset? ExpiresAtUtc { get; set; }
    /// <summary>UTC creation timestamp.</summary>
    public DateTimeOffset CreatedAtUtc { get; set; }
    /// <summary>UTC last-update timestamp.</summary>
    public DateTimeOffset UpdatedAtUtc { get; set; }
    /// <summary>Soft-delete flag; deleted records are excluded from search.</summary>
    public bool IsDeleted { get; set; }
    /// <summary>UTC deletion timestamp when soft-deleted.</summary>
    public DateTimeOffset? DeletedAtUtc { get; set; }
    /// <summary>Navigation to source conversation (nullable).</summary>
    public Conversation? SourceConversation { get; set; }
    /// <summary>Navigation to optional embedding.</summary>
    public MemoryEmbedding? Embedding { get; set; }
    /// <summary>Navigation to audit log entries.</summary>
    public ICollection<MemoryAuditLog> AuditLogs { get; set; } = [];

    /// <summary>User account this memory belongs to. Null for memory created before accounts.</summary>
    public Guid? UserId { get; set; }
}
