using Lumos.Contracts;

namespace Lumos.Persistence.Entities;

/// <summary>Persistent record of a single capability execution attempt.</summary>
public sealed class CapabilityExecution
{
    /// <summary>Primary key.</summary>
    public Guid Id { get; set; }

    /// <summary>Capability identifier (matches registered capability).</summary>
    public string CapabilityId { get; set; } = string.Empty;

    /// <summary>Target device identity.</summary>
    public string TargetDeviceId { get; set; } = string.Empty;

    /// <summary>JSON-serialized argument dictionary (no credentials or sensitive paths).</summary>
    public string ArgumentsJson { get; set; } = "{}";

    /// <summary>Execution status.</summary>
    public CapabilityStatus Status { get; set; }

    /// <summary>Bounded JSON result payload (null on failure or pending).</summary>
    public string? ResultPayload { get; set; }

    /// <summary>Error code on failure.</summary>
    public CapabilityErrorCode ErrorCode { get; set; }

    /// <summary>Approval token hash used for L3 executions (never the token itself).</summary>
    public string? ApprovalTokenHash { get; set; }

    /// <summary>Initiator type: "owner", "scheduler", "workflow".</summary>
    public string InitiatorType { get; set; } = "owner";

    /// <summary>Workflow execution ID if this execution was part of a workflow.</summary>
    public Guid? WorkflowExecutionId { get; set; }

    /// <summary>Scheduled task ID if this execution was triggered by the scheduler.</summary>
    public Guid? ScheduledTaskId { get; set; }

    /// <summary>UTC time the execution was requested.</summary>
    public DateTimeOffset RequestedAtUtc { get; set; }

    /// <summary>UTC time the execution completed (null while running).</summary>
    public DateTimeOffset? CompletedAtUtc { get; set; }

    /// <summary>Elapsed milliseconds (null while running).</summary>
    public long? ElapsedMs { get; set; }

    // Navigation
    /// <summary>Parent workflow execution (optional).</summary>
    public WorkflowExecution? WorkflowExecution { get; set; }

    /// <summary>Parent scheduled task (optional).</summary>
    public ScheduledTask? ScheduledTask { get; set; }

    /// <summary>Audit log entries for this execution.</summary>
    public List<ExecutionAuditLog> AuditLogs { get; set; } = [];
}
