namespace Lumos.Persistence.Entities;

/// <summary>Owner-defined workflow: an ordered sequence of capability steps.</summary>
public sealed class WorkflowDefinition
{
    /// <summary>Primary key.</summary>
    public Guid Id { get; set; }

    /// <summary>Display name shown to the owner.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Optional description.</summary>
    public string? Description { get; set; }

    /// <summary>Target device for all steps unless overridden per step.</summary>
    public string DefaultTargetDeviceId { get; set; } = string.Empty;

    /// <summary>JSON array of WorkflowStepDefinition objects. Validated before storage.</summary>
    public string StepsJson { get; set; } = "[]";

    /// <summary>Maximum total execution duration in seconds (60–3600).</summary>
    public int MaxDurationSeconds { get; set; } = 300;

    /// <summary>Whether to stop on first step failure.</summary>
    public bool StopOnFailure { get; set; } = true;

    /// <summary>Whether the workflow is active (can be executed).</summary>
    public bool IsActive { get; set; } = true;

    /// <summary>UTC creation timestamp.</summary>
    public DateTimeOffset CreatedAtUtc { get; set; }

    /// <summary>UTC last-modified timestamp.</summary>
    public DateTimeOffset UpdatedAtUtc { get; set; }

    /// <summary>Soft delete flag.</summary>
    public bool IsDeleted { get; set; }

    /// <summary>Execution history (navigation).</summary>
    public List<WorkflowExecution> Executions { get; set; } = [];
}
