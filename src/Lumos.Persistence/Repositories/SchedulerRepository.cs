using Lumos.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace Lumos.Persistence.Repositories;

/// <inheritdoc />
public sealed class SchedulerRepository(LumosDbContext db) : ISchedulerRepository
{
    /// <inheritdoc/>
    public async Task<ScheduledTask?> GetScheduledTaskAsync(Guid id, CancellationToken cancellationToken = default)
        => await db.ScheduledTasks.FirstOrDefaultAsync(t => t.Id == id && !t.IsDeleted, cancellationToken);

    /// <inheritdoc/>
    public async Task<IReadOnlyList<ScheduledTask>> ListScheduledTasksAsync(bool? activeOnly = null, CancellationToken cancellationToken = default)
    {
        var query = db.ScheduledTasks.Where(t => !t.IsDeleted);
        if (activeOnly == true) query = query.Where(t => t.IsActive);
        else if (activeOnly == false) query = query.Where(t => !t.IsActive);
        return await query.OrderBy(t => t.NextFireAtUtc).ToListAsync(cancellationToken);
    }

    // Claims older than this are considered stale (e.g. from a crashed process) and ignored.
    private static readonly TimeSpan ClaimTimeout = TimeSpan.FromMinutes(10);

    /// <inheritdoc/>
    public async Task<IReadOnlyList<ScheduledTask>> GetDueTasksAsync(DateTimeOffset now, int limit = 50, CancellationToken cancellationToken = default)
    {
        var claimCutoff = now - ClaimTimeout;
        return await db.ScheduledTasks
            .Where(t => !t.IsDeleted && t.IsActive && t.NextFireAtUtc <= now
                        && (t.ClaimedAtUtc == null || t.ClaimedAtUtc < claimCutoff))
            .OrderBy(t => t.NextFireAtUtc)
            .Take(Math.Clamp(limit, 1, 200))
            .ToListAsync(cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<bool> ClaimTaskAsync(Guid id, DateTimeOffset claimedAtUtc, CancellationToken cancellationToken = default)
    {
        var claimCutoff = claimedAtUtc - ClaimTimeout;
        var updated = await db.ScheduledTasks
            .Where(t => t.Id == id && t.IsActive && !t.IsDeleted
                        && (t.ClaimedAtUtc == null || t.ClaimedAtUtc < claimCutoff))
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.ClaimedAtUtc, claimedAtUtc), cancellationToken);
        return updated > 0;
    }

    /// <inheritdoc/>
    public async Task<int> SuspendStaleClaimedTasksAsync(DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        var claimCutoff = now - ClaimTimeout;
        return await db.ScheduledTasks
            .Where(t => t.IsActive && !t.IsDeleted
                        && t.ClaimedAtUtc != null && t.ClaimedAtUtc < claimCutoff)
            .ExecuteUpdateAsync(s => s
                .SetProperty(t => t.IsActive, false)
                .SetProperty(t => t.SuspendedForReviewSince, now)
                .SetProperty(t => t.ClaimedAtUtc, (DateTimeOffset?)null),
                cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<ScheduledTask> CreateScheduledTaskAsync(ScheduledTask task, CancellationToken cancellationToken = default)
    {
        task.Id = task.Id == Guid.Empty ? Guid.NewGuid() : task.Id;
        task.CreatedAtUtc = task.UpdatedAtUtc = DateTimeOffset.UtcNow;
        db.ScheduledTasks.Add(task);
        await db.SaveChangesAsync(cancellationToken);
        return task;
    }

    /// <inheritdoc/>
    public async Task UpdateScheduledTaskAsync(ScheduledTask task, CancellationToken cancellationToken = default)
    {
        task.UpdatedAtUtc = DateTimeOffset.UtcNow;
        db.ScheduledTasks.Update(task);
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<bool> DeleteScheduledTaskAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var updated = await db.ScheduledTasks
            .Where(t => t.Id == id && !t.IsDeleted)
            .ExecuteUpdateAsync(s => s
                .SetProperty(t => t.IsDeleted, true)
                .SetProperty(t => t.UpdatedAtUtc, DateTimeOffset.UtcNow),
                cancellationToken);
        return updated > 0;
    }

    /// <inheritdoc/>
    public async Task<Reminder?> GetReminderAsync(Guid id, CancellationToken cancellationToken = default)
        => await db.Reminders.FirstOrDefaultAsync(r => r.Id == id && !r.IsDeleted, cancellationToken);

    /// <inheritdoc/>
    public async Task<IReadOnlyList<Reminder>> ListRemindersAsync(bool? activeOnly = null, CancellationToken cancellationToken = default)
    {
        var query = db.Reminders.Where(r => !r.IsDeleted);
        if (activeOnly == true) query = query.Where(r => r.IsActive);
        else if (activeOnly == false) query = query.Where(r => !r.IsActive);
        return await query.OrderBy(r => r.FireAtUtc).ToListAsync(cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<Reminder>> GetDueRemindersAsync(DateTimeOffset now, int limit = 50, CancellationToken cancellationToken = default)
        => await db.Reminders
            .Where(r => !r.IsDeleted && r.IsActive && r.NextFireAtUtc <= now)
            .OrderBy(r => r.NextFireAtUtc)
            .Take(Math.Clamp(limit, 1, 200))
            .ToListAsync(cancellationToken);

    /// <inheritdoc/>
    public async Task<Reminder> CreateReminderAsync(Reminder reminder, CancellationToken cancellationToken = default)
    {
        reminder.Id = reminder.Id == Guid.Empty ? Guid.NewGuid() : reminder.Id;
        reminder.CreatedAtUtc = reminder.UpdatedAtUtc = DateTimeOffset.UtcNow;
        db.Reminders.Add(reminder);
        await db.SaveChangesAsync(cancellationToken);
        return reminder;
    }

    /// <inheritdoc/>
    public async Task UpdateReminderAsync(Reminder reminder, CancellationToken cancellationToken = default)
    {
        reminder.UpdatedAtUtc = DateTimeOffset.UtcNow;
        db.Reminders.Update(reminder);
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<bool> DeleteReminderAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var updated = await db.Reminders
            .Where(r => r.Id == id && !r.IsDeleted)
            .ExecuteUpdateAsync(s => s
                .SetProperty(r => r.IsDeleted, true)
                .SetProperty(r => r.UpdatedAtUtc, DateTimeOffset.UtcNow),
                cancellationToken);
        return updated > 0;
    }
}
