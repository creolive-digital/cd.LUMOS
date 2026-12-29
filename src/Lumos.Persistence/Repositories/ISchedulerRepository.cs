using Lumos.Persistence.Entities;

namespace Lumos.Persistence.Repositories;

/// <summary>Persistent storage for scheduled tasks and reminders.</summary>
public interface ISchedulerRepository
{
    // ---- Scheduled tasks ----
    /// <summary>Returns the scheduled task by primary key, or null if not found.</summary>
    Task<ScheduledTask?> GetScheduledTaskAsync(Guid id, CancellationToken cancellationToken = default);
    /// <summary>Returns all scheduled tasks, optionally filtered by active state.</summary>
    Task<IReadOnlyList<ScheduledTask>> ListScheduledTasksAsync(bool? activeOnly = null, CancellationToken cancellationToken = default);
    /// <summary>
    /// Returns active tasks whose NextFireAtUtc is on or before <paramref name="now"/> and
    /// whose ClaimedAtUtc is null or stale (older than the claim timeout, default 10 minutes).
    /// </summary>
    Task<IReadOnlyList<ScheduledTask>> GetDueTasksAsync(DateTimeOffset now, int limit = 50, CancellationToken cancellationToken = default);

    /// <summary>
    /// Atomically marks a task as claimed by setting ClaimedAtUtc. Only claims unclaimed tasks.
    /// Returns true if the task was claimed by this call; false if already claimed (duplicate protection).
    /// </summary>
    Task<bool> ClaimTaskAsync(Guid id, DateTimeOffset claimedAtUtc, CancellationToken cancellationToken = default);
    /// <summary>
    /// Finds all active tasks with stale claims (ClaimedAtUtc older than the claim timeout) and
    /// suspends them: sets IsActive=false, SuspendedForReviewSince=now, clears ClaimedAtUtc.
    /// Returns the count of tasks suspended. Called once at Cloud startup to prevent automatic
    /// replay of tasks whose prior dispatch outcome is uncertain.
    /// </summary>
    Task<int> SuspendStaleClaimedTasksAsync(DateTimeOffset now, CancellationToken cancellationToken = default);

    /// <summary>Persists a new scheduled task. Assigns a new ID if the record has an empty one.</summary>
    Task<ScheduledTask> CreateScheduledTaskAsync(ScheduledTask task, CancellationToken cancellationToken = default);
    /// <summary>Saves changes to an existing scheduled task.</summary>
    Task UpdateScheduledTaskAsync(ScheduledTask task, CancellationToken cancellationToken = default);
    /// <summary>Soft-deletes the scheduled task. Returns false if the task was not found.</summary>
    Task<bool> DeleteScheduledTaskAsync(Guid id, CancellationToken cancellationToken = default);

    // ---- Reminders ----
    /// <summary>Returns the reminder by primary key, or null if not found.</summary>
    Task<Reminder?> GetReminderAsync(Guid id, CancellationToken cancellationToken = default);
    /// <summary>Returns all reminders, optionally filtered by active state.</summary>
    Task<IReadOnlyList<Reminder>> ListRemindersAsync(bool? activeOnly = null, CancellationToken cancellationToken = default);
    /// <summary>Returns active reminders whose NextFireAtUtc is on or before <paramref name="now"/>.</summary>
    Task<IReadOnlyList<Reminder>> GetDueRemindersAsync(DateTimeOffset now, int limit = 50, CancellationToken cancellationToken = default);
    /// <summary>Persists a new reminder. Assigns a new ID if the record has an empty one.</summary>
    Task<Reminder> CreateReminderAsync(Reminder reminder, CancellationToken cancellationToken = default);
    /// <summary>Saves changes to an existing reminder.</summary>
    Task UpdateReminderAsync(Reminder reminder, CancellationToken cancellationToken = default);
    /// <summary>Soft-deletes the reminder. Returns false if the reminder was not found.</summary>
    Task<bool> DeleteReminderAsync(Guid id, CancellationToken cancellationToken = default);
}
