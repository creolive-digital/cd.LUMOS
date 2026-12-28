namespace Lumos.Cloud;

/// <summary>
/// Browser-authenticated endpoints for connected device discovery and task history (Task03.08).
/// Read-only; never submits tasks or modifies task state.
/// Codex production execution gate is unchanged and independently enforced.
/// </summary>
internal static class BrowserDeviceEndpoints
{
    internal static void Map(WebApplication app)
    {
        app.MapGet("/api/browser/devices", GetDevicesAsync)
           .RequireAuthorization("BrowserOwner")
           .AddEndpointFilter(NoCacheFilter);
        app.MapGet("/api/browser/tasks", GetTasksAsync)
           .RequireAuthorization("BrowserOwner")
           .AddEndpointFilter(NoCacheFilter);
    }

    private static IResult GetDevicesAsync(TaskCoordinator tasks)
    {
        var agents = tasks.Agents();
        var view = agents.Select(a => new
        {
            deviceId = a.DeviceId,
            protocolVersion = a.ProtocolVersion,
            connectedAtUtc = a.ConnectedAtUtc,
        }).ToArray();
        return Results.Ok(new { devices = view });
    }

    private static IResult GetTasksAsync(TaskCoordinator tasks)
    {
        var recent = tasks.RecentTasks(50);
        var view = recent.Select(t => new
        {
            taskId = t.Request.TaskId,
            tool = t.Request.Tool,
            targetDeviceId = t.Request.TargetDeviceId,
            status = t.Status.ToString(),
            createdAtUtc = t.Request.CreatedAtUtc,
            expiresAtUtc = t.Request.ExpiresAtUtc,
            output = t.Result?.Output,
            errorCode = t.Result?.ErrorCode.ToString(),
        }).ToArray();
        return Results.Ok(new { tasks = view });
    }

    private static async ValueTask<object?> NoCacheFilter(
        EndpointFilterInvocationContext ctx, EndpointFilterDelegate next)
    {
        ctx.HttpContext.Response.Headers.CacheControl = "no-store";
        ctx.HttpContext.Response.Headers.Pragma = "no-cache";
        return await next(ctx);
    }
}
