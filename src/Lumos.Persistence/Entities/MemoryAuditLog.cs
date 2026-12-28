namespace Lumos.Persistence.Entities;

/// <summary>Lightweight audit entry for memory lifecycle events. Never stores memory content.</summary>
public sealed class MemoryAuditLog
{
    /// <summary>Stable audit entry GUID.</summary>
    public Guid Id { get; set; }
    /// <summary>FK → MemoryRecord (the record being audited).</summary>
    public Guid MemoryRecordId { get; set; }
    /// <summary>Action: "created" | "updated" | "deleted" | "confirmed" | "rejected".</summary>
    public string Action { get; set; } = string.Empty;
    /// <summary>Actor: "owner" | "system".</summary>
    public string ActorType { get; set; } = "owner";
    /// <summary>UTC event timestamp.</summary>
    public DateTimeOffset Timestamp { get; set; }
    /// <summary>Navigation to parent memory record.</summary>
    public MemoryRecord? MemoryRecord { get; set; }
}
