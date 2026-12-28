using Lumos.Contracts;

namespace Lumos.Persistence.Entities;

/// <summary>Execution record for a single step within a workflow run.</summary>
public sealed class WorkflowStepExecution
{
    /// <summary>Primary key.</summary>
    public Guid Id { get; set; }

    /// <summary>Parent workflow execution.</summary>
    public Guid WorkflowExecutionId { get; set; }

    /// <summary>Zero-based step index within the workflow definition.</summary>
    public int StepIndex { get; set; }

    /// <summary>Step capability identifier.</summary>
    public string CapabilityId { get; set; } = string.Empty;

    /// <summary>Execution status for this step.</summary>
    public CapabilityStatus Status { get; set; }

    /// <summary>Bounded JSON result payload (null on failure or skipped).</summary>
    public string? ResultPayload { get; set; }

    /// <summary>Error code if this step failed.</summary>
    public CapabilityErrorCode ErrorCode { get; set; }

    /// <summary>Whether this step was skipped due to a conditional check.</summary>
    public bool WasSkipped { get; set; }

    /// <summary>UTC step start time.</summary>
    public DateTimeOffset StartedAtUtc { get; set; }

    /// <summary>UTC step completion time.</summary>
    public DateTimeOffset? CompletedAtUtc { get; set; }

    /// <summary>Elapsed milliseconds.</summary>
    public long? ElapsedMs { get; set; }

    // Navigation
    /// <summary>Parent workflow execution.</summary>
    public WorkflowExecution? WorkflowExecution { get; set; }
}
