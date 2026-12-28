using System.Security.Claims;
using System.Text.Json;
using Lumos.Persistence.Entities;
using Lumos.Persistence.Repositories;

namespace Lumos.Cloud;

/// <summary>Browser-authenticated CRUD endpoints for scheduled tasks and reminders.</summary>
internal static class BrowserSchedulerEndpoints
{
    private const int MaxPageSize = 100;

    internal static void Map(WebApplication app)
    {
        var group = app.MapGroup("/api/browser/scheduler").RequireAuthorization("BrowserOwner");
        group.AddEndpointFilter(NoCacheFilter);

        // Scheduled tasks
        group.MapGet("/tasks", ListTasksAsync);
        group.MapPost("/tasks", CreateTaskAsync);
        group.MapGet("/tasks/{id:guid}", GetTaskAsync);
        group.MapPut("/tasks/{id:guid}", UpdateTaskAsync);
        group.MapDelete("/tasks/{id:guid}", DeleteTaskAsync);

        // Reminders
        group.MapGet("/reminders", ListRemindersAsync);
        group.MapPost("/reminders", CreateReminderAsync);
        group.MapGet("/reminders/{id:guid}", GetReminderAsync);
        group.MapPut("/reminders/{id:guid}", UpdateReminderAsync);
        group.MapDelete("/reminders/{id:guid}", DeleteReminderAsync);
    }

    // --- Scheduled Tasks ---

    private static async Task<IResult> ListTasksAsync(
        ISchedulerRepository repo, bool? active = null, CancellationToken cancellationToken = default)
    {
        var tasks = await repo.ListScheduledTasksAsync(active, cancellationToken);
        return Results.Ok(new { tasks = tasks.Select(ScheduledTaskView).ToArray() });
    }

    private static async Task<IResult> CreateTaskAsync(
        CreateScheduledTaskRequest? request,
        ISchedulerRepository repo,
        ClaimsPrincipal user, HttpContext context,
        CancellationToken cancellationToken)
    {
        if (!BrowserEndpoints.IsAntiforgeryValid(context, user))
            return Results.Problem(statusCode: 403, title: "Antiforgery validation failed.");
        if (request is null) return Results.Problem(statusCode: 400, title: "Request body required.");
        if (!request.IsValid()) return Results.Problem(statusCode: 400, title: "Invalid scheduled task.");

        var now = DateTimeOffset.UtcNow;
        var task = new ScheduledTask
        {
            Id = Guid.NewGuid(),
            Title = request.Title,
            CapabilityId = request.CapabilityId,
            TargetDeviceId = request.TargetDeviceId,
            ArgumentsJson = request.ArgumentsJson ?? "{}",
            NextFireAtUtc = request.NextFireAtUtc ?? DateTimeOffset.UtcNow.AddMinutes(1),
            RecurrenceRule = request.RecurrenceRule ?? "once",
            TimeZoneId = request.TimeZoneId ?? "UTC",
            IsActive = true,
            RequiresApproval = request.RequiresApproval,
            MaxRetries = Math.Clamp(request.MaxRetries, 0, 5),
            MissedRunPolicy = request.MissedRunPolicy ?? "skip"
        };
        var saved = await repo.CreateScheduledTaskAsync(task, cancellationToken);
        return Results.Created($"/api/browser/scheduler/tasks/{saved.Id}", ScheduledTaskView(saved));
    }

    private static async Task<IResult> GetTaskAsync(Guid id, ISchedulerRepository repo, CancellationToken cancellationToken)
    {
        var task = await repo.GetScheduledTaskAsync(id, cancellationToken);
        return task is null ? Results.NotFound() : Results.Ok(ScheduledTaskView(task));
    }

    private static async Task<IResult> UpdateTaskAsync(
        Guid id, UpdateScheduledTaskRequest? request,
        ISchedulerRepository repo,
        ClaimsPrincipal user, HttpContext context, CancellationToken cancellationToken)
    {
        if (!BrowserEndpoints.IsAntiforgeryValid(context, user))
            return Results.Problem(statusCode: 403, title: "Antiforgery validation failed.");
        if (request is null) return Results.Problem(statusCode: 400, title: "Request body required.");
        var task = await repo.GetScheduledTaskAsync(id, cancellationToken);
        if (task is null) return Results.NotFound();

        if (request.Title is not null) task.Title = request.Title;
        if (request.NextFireAtUtc.HasValue) task.NextFireAtUtc = request.NextFireAtUtc.Value;
        if (request.RecurrenceRule is not null) task.RecurrenceRule = request.RecurrenceRule;
        if (request.IsActive.HasValue) task.IsActive = request.IsActive.Value;
        if (request.ArgumentsJson is not null) task.ArgumentsJson = request.ArgumentsJson;
        await repo.UpdateScheduledTaskAsync(task, cancellationToken);
        return Results.NoContent();
    }

    private static async Task<IResult> DeleteTaskAsync(
        Guid id, ISchedulerRepository repo,
        ClaimsPrincipal user, HttpContext context, CancellationToken cancellationToken)
    {
        if (!BrowserEndpoints.IsAntiforgeryValid(context, user))
            return Results.Problem(statusCode: 403, title: "Antiforgery validation failed.");
        var deleted = await repo.DeleteScheduledTaskAsync(id, cancellationToken);
        return deleted ? Results.NoContent() : Results.NotFound();
    }

    // --- Reminders ---

    private static async Task<IResult> ListRemindersAsync(
        ISchedulerRepository repo, bool? active = null, CancellationToken cancellationToken = default)
    {
        var reminders = await repo.ListRemindersAsync(active, cancellationToken);
        return Results.Ok(new { reminders = reminders.Select(ReminderView).ToArray() });
    }

    private static async Task<IResult> CreateReminderAsync(
        CreateReminderRequest? request,
        ISchedulerRepository repo,
        ClaimsPrincipal user, HttpContext context, CancellationToken cancellationToken)
    {
        if (!BrowserEndpoints.IsAntiforgeryValid(context, user))
            return Results.Problem(statusCode: 403, title: "Antiforgery validation failed.");
        if (request is null) return Results.Problem(statusCode: 400, title: "Request body required.");
        if (!request.IsValid()) return Results.Problem(statusCode: 400, title: "Invalid reminder.");

        var reminder = new Reminder
        {
            Id = Guid.NewGuid(),
            Title = request.Title,
            Body = request.Body ?? string.Empty,
            FireAtUtc = request.FireAtUtc,
            NextFireAtUtc = request.FireAtUtc,
            TimeZoneId = request.TimeZoneId ?? "UTC",
            RecurrenceRule = request.RecurrenceRule ?? "once",
            IsActive = true,
            DeliveryCount = 0
        };
        var saved = await repo.CreateReminderAsync(reminder, cancellationToken);
        return Results.Created($"/api/browser/scheduler/reminders/{saved.Id}", ReminderView(saved));
    }

    private static async Task<IResult> GetReminderAsync(Guid id, ISchedulerRepository repo, CancellationToken cancellationToken)
    {
        var reminder = await repo.GetReminderAsync(id, cancellationToken);
        return reminder is null ? Results.NotFound() : Results.Ok(ReminderView(reminder));
    }

    private static async Task<IResult> UpdateReminderAsync(
        Guid id, UpdateReminderRequest? request,
        ISchedulerRepository repo,
        ClaimsPrincipal user, HttpContext context, CancellationToken cancellationToken)
    {
        if (!BrowserEndpoints.IsAntiforgeryValid(context, user))
            return Results.Problem(statusCode: 403, title: "Antiforgery validation failed.");
        if (request is null) return Results.Problem(statusCode: 400, title: "Request body required.");
        var reminder = await repo.GetReminderAsync(id, cancellationToken);
        if (reminder is null) return Results.NotFound();

        if (request.Title is not null) reminder.Title = request.Title;
        if (request.Body is not null) reminder.Body = request.Body;
        if (request.IsActive.HasValue) reminder.IsActive = request.IsActive.Value;
        if (request.NextFireAtUtc.HasValue) reminder.NextFireAtUtc = request.NextFireAtUtc;
        await repo.UpdateReminderAsync(reminder, cancellationToken);
        return Results.NoContent();
    }

    private static async Task<IResult> DeleteReminderAsync(
        Guid id, ISchedulerRepository repo,
        ClaimsPrincipal user, HttpContext context, CancellationToken cancellationToken)
    {
        if (!BrowserEndpoints.IsAntiforgeryValid(context, user))
            return Results.Problem(statusCode: 403, title: "Antiforgery validation failed.");
        var deleted = await repo.DeleteReminderAsync(id, cancellationToken);
        return deleted ? Results.NoContent() : Results.NotFound();
    }

    // --- Views ---

    private static object ScheduledTaskView(ScheduledTask t) => new
    {
        id = t.Id,
        title = t.Title,
        capabilityId = t.CapabilityId,
        targetDeviceId = t.TargetDeviceId,
        nextFireAtUtc = t.NextFireAtUtc,
        recurrenceRule = t.RecurrenceRule,
        isActive = t.IsActive,
        requiresApproval = t.RequiresApproval
    };

    private static object ReminderView(Reminder r) => new
    {
        id = r.Id,
        title = r.Title,
        body = r.Body,
        fireAtUtc = r.FireAtUtc,
        nextFireAtUtc = r.NextFireAtUtc,
        recurrenceRule = r.RecurrenceRule,
        isActive = r.IsActive,
        deliveryCount = r.DeliveryCount,
        lastDeliveredAtUtc = r.LastDeliveredAtUtc
    };

    private static async ValueTask<object?> NoCacheFilter(
        EndpointFilterInvocationContext ctx, EndpointFilterDelegate next)
    {
        ctx.HttpContext.Response.Headers.CacheControl = "no-store";
        ctx.HttpContext.Response.Headers.Pragma = "no-cache";
        return await next(ctx);
    }
}

/// <summary>Request to create a scheduled task.</summary>
internal sealed record CreateScheduledTaskRequest
{
    public string Title { get; init; } = string.Empty;
    public string CapabilityId { get; init; } = string.Empty;
    public string TargetDeviceId { get; init; } = string.Empty;
    public string? ArgumentsJson { get; init; }
    public DateTimeOffset? NextFireAtUtc { get; init; }
    public string? RecurrenceRule { get; init; }
    public string? TimeZoneId { get; init; }
    public bool RequiresApproval { get; init; }
    public int MaxRetries { get; init; }
    public string? MissedRunPolicy { get; init; }

    public bool IsValid() =>
        !string.IsNullOrWhiteSpace(Title) && Title.Length <= 200 &&
        !string.IsNullOrWhiteSpace(CapabilityId) && CapabilityId.Length <= 128 &&
        !string.IsNullOrWhiteSpace(TargetDeviceId) && TargetDeviceId.Length <= 64;
}

/// <summary>Patch request for a scheduled task.</summary>
internal sealed record UpdateScheduledTaskRequest
{
    public string? Title { get; init; }
    public string? ArgumentsJson { get; init; }
    public DateTimeOffset? NextFireAtUtc { get; init; }
    public string? RecurrenceRule { get; init; }
    public bool? IsActive { get; init; }
}

/// <summary>Request to create a reminder.</summary>
internal sealed record CreateReminderRequest
{
    public string Title { get; init; } = string.Empty;
    public string? Body { get; init; }
    public DateTimeOffset FireAtUtc { get; init; }
    public string? TimeZoneId { get; init; }
    public string? RecurrenceRule { get; init; }

    public bool IsValid() =>
        !string.IsNullOrWhiteSpace(Title) && Title.Length <= 200 &&
        FireAtUtc != default;
}

/// <summary>Patch request for a reminder.</summary>
internal sealed record UpdateReminderRequest
{
    public string? Title { get; init; }
    public string? Body { get; init; }
    public bool? IsActive { get; init; }
    public DateTimeOffset? NextFireAtUtc { get; init; }
}
