namespace Lumos.Persistence.Entities;

/// <summary>Bounded audit log entry for a capability execution lifecycle event.</summary>
public sealed class ExecutionAuditLog
{
    /// <summary>Primary key.</summary>
    public Guid Id { get; set; }

    /// <summary>Capability execution this entry describes.</summary>
    public Guid CapabilityExecutionId { get; set; }

    /// <summary>Lifecycle event: "requested", "dispatched", "running", "succeeded", "failed", "cancelled", "expired".</summary>
    public string Event { get; set; } = string.Empty;

    /// <summary>Actor type: "owner", "scheduler", "workflow", "agent".</summary>
    public string ActorType { get; set; } = string.Empty;

    /// <summary>Capability identifier (denormalised for fast audit queries).</summary>
    public string CapabilityId { get; set; } = string.Empty;

    /// <summary>Target device (denormalised).</summary>
    public string TargetDeviceId { get; set; } = string.Empty;

    /// <summary>Safe, non-sensitive detail string. Never includes file content, screenshots, credentials, or arguments.</summary>
    public string? SafeDetail { get; set; }

    /// <summary>UTC event timestamp.</summary>
    public DateTimeOffset Timestamp { get; set; }

    // Navigation
    /// <summary>Parent capability execution.</summary>
    public CapabilityExecution? CapabilityExecution { get; set; }
}
