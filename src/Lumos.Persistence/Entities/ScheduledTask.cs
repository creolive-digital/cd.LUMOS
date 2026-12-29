namespace Lumos.Persistence.Entities;

/// <summary>Durable scheduled task record. Tracks one-time or recurring capability executions.</summary>
public sealed class ScheduledTask
{
    /// <summary>Primary key.</summary>
    public Guid Id { get; set; }

    /// <summary>Display title for owner visibility.</summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>Capability identifier to execute (references registered capability).</summary>
    public string CapabilityId { get; set; } = string.Empty;

    /// <summary>Target device identity.</summary>
    public string TargetDeviceId { get; set; } = string.Empty;

    /// <summary>JSON-serialized bounded argument dictionary. Never contains executable content.</summary>
    public string ArgumentsJson { get; set; } = "{}";

    /// <summary>UTC time of the next scheduled fire.</summary>
    public DateTimeOffset NextFireAtUtc { get; set; }

    /// <summary>Recurrence rule (null = one-time). Format: "daily", "weekly:MON,WED", "hourly:4".</summary>
    public string? RecurrenceRule { get; set; }

    /// <summary>Owner-specified time zone ID (IANA or Windows). Used for display only; UTC is authoritative.</summary>
    public string TimeZoneId { get; set; } = "UTC";

    /// <summary>Whether the schedule is active. Paused tasks do not fire.</summary>
    public bool IsActive { get; set; } = true;

    /// <summary>Whether this task requires L3 owner approval at execution time.</summary>
    public bool RequiresApproval { get; set; }

    /// <summary>Maximum number of execution retries on failure (0 = no retry).</summary>
    public int MaxRetries { get; set; }

    /// <summary>Missed-run policy: "skip" (default) or "run-once".</summary>
    public string MissedRunPolicy { get; set; } = "skip";

    /// <summary>UTC time when this task was created.</summary>
    public DateTimeOffset CreatedAtUtc { get; set; }

    /// <summary>UTC time of last modification.</summary>
    public DateTimeOffset UpdatedAtUtc { get; set; }

    /// <summary>Soft delete flag.</summary>
    public bool IsDeleted { get; set; }

    /// <summary>
    /// UTC time when this task was claimed for execution by the scheduler.
    /// Null when the task is unclaimed. Set atomically before dispatching to prevent duplicate execution
    /// on restart. Cleared after successful schedule advance. Claims older than 10 minutes are ignored.
    /// </summary>
    public DateTimeOffset? ClaimedAtUtc { get; set; }

    /// <summary>
    /// UTC time when this task was suspended due to an uncertain prior execution outcome.
    /// Set during Cloud startup when a stale claim is detected (dispatch happened but schedule
    /// was never advanced — typically a process crash mid-dispatch). The task is set inactive
    /// and must be explicitly reviewed and re-enabled by the owner. Null when not suspended.
    /// </summary>
    public DateTimeOffset? SuspendedForReviewSince { get; set; }

    /// <summary>Execution history (navigation).</summary>
    public List<CapabilityExecution> Executions { get; set; } = [];
}
