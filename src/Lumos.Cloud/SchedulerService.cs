using Lumos.Contracts;
using Lumos.Persistence.Entities;
using Lumos.Persistence.Repositories;
using Microsoft.Extensions.DependencyInjection;

namespace Lumos.Cloud;

/// <summary>
/// Background service that polls for due scheduled tasks and reminders and fires them.
/// Only active when persistence is configured.
/// </summary>
internal sealed class SchedulerService(
    IServiceScopeFactory scopeFactory,
    CapabilityCoordinator capabilities,
    TimeProvider clock,
    ILogger<SchedulerService> logger) : BackgroundService
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(30);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("Scheduler service started");
        try
        {
            await SuspendStaleClaimsOnStartupAsync(stoppingToken);
            while (!stoppingToken.IsCancellationRequested)
            {
                await Task.Delay(PollInterval, stoppingToken);
                await FireDueItemsAsync(stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
        logger.LogInformation("Scheduler service stopped");
    }

    private async Task SuspendStaleClaimsOnStartupAsync(CancellationToken stoppingToken)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var repo = scope.ServiceProvider.GetRequiredService<ISchedulerRepository>();
            var now = clock.GetUtcNow();
            var suspended = await repo.SuspendStaleClaimedTasksAsync(now, stoppingToken);
            if (suspended > 0)
                logger.LogWarning(
                    "Suspended {Count} scheduled task(s) with stale claims — prior dispatch outcome unknown. " +
                    "Review and re-enable each task after confirming it did not execute.",
                    suspended);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("Startup stale-claim check failed — scheduler will continue without it");
        }
    }

    private async Task FireDueItemsAsync(CancellationToken stoppingToken)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var repo = scope.ServiceProvider.GetRequiredService<ISchedulerRepository>();
            var now = clock.GetUtcNow();

            var dueTasks = await repo.GetDueTasksAsync(now, limit: 20, stoppingToken);
            foreach (var task in dueTasks)
            {
                // Atomically claim before firing to prevent duplicate execution on restart.
                var claimed = await repo.ClaimTaskAsync(task.Id, now, stoppingToken);
                if (!claimed) continue; // Another scheduler instance already claimed it.
                await FireScheduledTaskAsync(task, repo, now, stoppingToken);
            }

            var dueReminders = await repo.GetDueRemindersAsync(now, limit: 50, stoppingToken);
            foreach (var reminder in dueReminders)
                await AdvanceReminderAsync(reminder, repo, stoppingToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("Scheduler poll failed");
        }
    }

    private async Task FireScheduledTaskAsync(
        ScheduledTask task, ISchedulerRepository repo, DateTimeOffset claimedAt, CancellationToken stoppingToken)
    {
        try
        {
            var now = clock.GetUtcNow();
            var args = string.IsNullOrWhiteSpace(task.ArgumentsJson)
                ? new Dictionary<string, string>()
                : System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(task.ArgumentsJson)
                  ?? new Dictionary<string, string>();

            var request = new CapabilityRequest(
                RequestId: Guid.NewGuid(),
                ProtocolVersion: Protocol.Version,
                TargetDeviceId: task.TargetDeviceId,
                CapabilityId: task.CapabilityId,
                Arguments: args,
                ApprovalToken: null,
                CreatedAtUtc: now,
                ExpiresAtUtc: now.AddMinutes(5));

            var (code, _) = await capabilities.SubmitAsync(request, stoppingToken);
            if (code != CapabilityErrorCode.None && code != CapabilityErrorCode.AgentOffline)
                logger.LogWarning("Scheduled task {Id} dispatch: {Code}", task.Id, code);

            var nextFire = AdvanceSchedule(task.NextFireAtUtc, task.RecurrenceRule);
            if (nextFire.HasValue)
                task.NextFireAtUtc = nextFire.Value;
            else
                task.IsActive = false;
            // Clear the claim after successful schedule advance.
            task.ClaimedAtUtc = null;
            await repo.UpdateScheduledTaskAsync(task, stoppingToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("Scheduled task {Id} failed to fire", task.Id);
        }
    }

    private async Task AdvanceReminderAsync(
        Reminder reminder, ISchedulerRepository repo, CancellationToken stoppingToken)
    {
        try
        {
            var now = clock.GetUtcNow();
            reminder.LastDeliveredAtUtc = now;
            reminder.DeliveryCount++;
            var nextFire = AdvanceSchedule(reminder.NextFireAtUtc ?? reminder.FireAtUtc, reminder.RecurrenceRule);
            if (nextFire.HasValue)
                reminder.NextFireAtUtc = nextFire;
            else
                reminder.IsActive = false;
            await repo.UpdateReminderAsync(reminder, stoppingToken);
            logger.LogInformation("Reminder {Id} '{Title}' delivered", reminder.Id, reminder.Title);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("Reminder {Id} advance failed", reminder.Id);
        }
    }

    /// <summary>Calculates the next fire time given a recurrence rule string.</summary>
    private static DateTimeOffset? AdvanceSchedule(DateTimeOffset current, string? rule)
    {
        return rule?.ToLowerInvariant() switch
        {
            "once" or null or "" => null,
            "hourly" => current.AddHours(1),
            "daily" => current.AddDays(1),
            "weekly" => current.AddDays(7),
            "monthly" => current.AddMonths(1),
            _ => null
        };
    }
}
