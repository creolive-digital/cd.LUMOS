namespace Lumos.Persistence.Entities;

/// <summary>Owner reminder. Delivers an in-app notification at a specified time.</summary>
public sealed class Reminder
{
    /// <summary>Primary key.</summary>
    public Guid Id { get; set; }

    /// <summary>Reminder title shown to the owner.</summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>Optional descriptive body. Max 2000 characters.</summary>
    public string? Body { get; set; }

    /// <summary>UTC time the reminder fires.</summary>
    public DateTimeOffset FireAtUtc { get; set; }

    /// <summary>Owner-specified time zone ID for display. UTC is authoritative.</summary>
    public string TimeZoneId { get; set; } = "UTC";

    /// <summary>Recurrence rule (null = one-time). E.g. "daily", "weekly:MON".</summary>
    public string? RecurrenceRule { get; set; }

    /// <summary>UTC time of the next fire (updated after each delivery for recurring reminders).</summary>
    public DateTimeOffset? NextFireAtUtc { get; set; }

    /// <summary>Whether the reminder is active. Completed one-time reminders are deactivated.</summary>
    public bool IsActive { get; set; } = true;

    /// <summary>UTC time the reminder was last delivered.</summary>
    public DateTimeOffset? LastDeliveredAtUtc { get; set; }

    /// <summary>Delivery count (idempotency and missed-run tracking).</summary>
    public int DeliveryCount { get; set; }

    /// <summary>UTC creation timestamp.</summary>
    public DateTimeOffset CreatedAtUtc { get; set; }

    /// <summary>UTC last-modified timestamp.</summary>
    public DateTimeOffset UpdatedAtUtc { get; set; }

    /// <summary>Soft delete flag.</summary>
    public bool IsDeleted { get; set; }
}
