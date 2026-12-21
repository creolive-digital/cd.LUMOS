using System.Security.Claims;
using System.Text.Json.Serialization;
using Lumos.Contracts;

namespace Lumos.Cloud;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record CodexDecisionRequest;
internal sealed record CodexDiscoveryResponse(CodexErrorCode Code, CodexAvailability? Availability = null,
    IReadOnlyList<CodexWorkspaceInfo>? Workspaces = null);
internal sealed record CodexResultResponse(Guid TaskId, CodexTaskState State, CodexErrorCode Code, CodexReviewResult? Result);

/// <summary>Owner-only approval/cancellation boundary; no route accepts paths, executable names or CLI flags.</summary>
internal static class CodexEndpoints
{
    internal static void Map(WebApplication app)
    {
        var group = app.MapGroup("/api/codex").RequireAuthorization("Owner");
        group.MapGet("/{deviceId}/availability", (string deviceId, ClaimsPrincipal user, CodexTaskCoordinator tasks, CancellationToken token)
            => GuardAsync(async () => Discovery(await tasks.GetAgentAsync(Owner(user), deviceId, token), false), token));
        group.MapGet("/{deviceId}/workspaces", (string deviceId, ClaimsPrincipal user, CodexTaskCoordinator tasks, CancellationToken token)
            => GuardAsync(async () => Discovery(await tasks.GetAgentAsync(Owner(user), deviceId, token), true), token));
        group.MapPost("/tasks", (CodexReviewRequest request, ClaimsPrincipal user, CodexTaskCoordinator tasks, CancellationToken token)
            => GuardAsync(async () => Reply(await tasks.ProposeAsync(Owner(user), request, token), 201), token));
        group.MapGet("/tasks/{taskId:guid}", (Guid taskId, ClaimsPrincipal user, CodexTaskCoordinator tasks) => Reply(tasks.Get(Owner(user), taskId)));
        group.MapPost("/tasks/{taskId:guid}/approve", (Guid taskId, CodexApproveRequest request, ClaimsPrincipal user, CodexTaskCoordinator tasks, CancellationToken token)
            => GuardAsync(async () => Reply(await tasks.ApproveAsync(Owner(user), taskId, request, token), 202), token));
        group.MapPost("/tasks/{taskId:guid}/reject", (Guid taskId, CodexDecisionRequest request, ClaimsPrincipal user, CodexTaskCoordinator tasks)
            => request is null ? Reply(new(CodexErrorCode.InvalidRequest)) : Reply(tasks.Reject(Owner(user), taskId)));
        group.MapPost("/tasks/{taskId:guid}/cancel", (Guid taskId, CodexDecisionRequest request, ClaimsPrincipal user, CodexTaskCoordinator tasks, CancellationToken token)
            => GuardAsync(async () => request is null ? Reply(new(CodexErrorCode.InvalidRequest))
                : Reply(await tasks.CancelAsync(Owner(user), taskId, token), 202), token));
        group.MapGet("/tasks/{taskId:guid}/result", (Guid taskId, ClaimsPrincipal user, CodexTaskCoordinator tasks) => Result(tasks.Get(Owner(user), taskId), taskId));
    }

    private static IResult Discovery((CodexErrorCode Code, CodexAgentInfo? Info) response, bool workspaces) =>
        Results.Json(new CodexDiscoveryResponse(response.Code, workspaces ? null : response.Info?.Availability,
            workspaces ? response.Info?.Workspaces : null), statusCode: Status(response.Code));

    private static IResult Result(CodexTaskOutcome outcome, Guid taskId) =>
        outcome.Code != CodexErrorCode.None ? Reply(outcome)
        : Results.Json(new CodexResultResponse(taskId, outcome.Task!.State,
            outcome.Task.Result is null ? CodexErrorCode.ResultUnavailable : CodexErrorCode.None, outcome.Task.Result),
            statusCode: outcome.Task.Result is null ? 409 : 200);

    private static IResult Reply(CodexTaskOutcome outcome, int success = 200) =>
        Results.Json(outcome, statusCode: outcome.Code == CodexErrorCode.None ? success : Status(outcome.Code));

    private static int Status(CodexErrorCode code) => code switch
    {
        CodexErrorCode.None => 200,
        CodexErrorCode.Forbidden => 403,
        CodexErrorCode.NotFound => 404,
        CodexErrorCode.InvalidRequest or CodexErrorCode.InvalidWorkspace => 400,
        CodexErrorCode.AlreadyDecided or CodexErrorCode.InvalidTransition or CodexErrorCode.Expired => 409,
        CodexErrorCode.CapacityExceeded => 429,
        _ => 503
    };

    private static async Task<IResult> GuardAsync(Func<Task<IResult>> action, CancellationToken token)
    {
        try { return await action(); }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        { return Results.Json(new CodexTaskOutcome(CodexErrorCode.Cancelled), statusCode: 499); }
        catch (Exception) { return Reply(new(CodexErrorCode.Unavailable)); }
    }

    private static string Owner(ClaimsPrincipal user) => user.FindFirstValue(ClaimTypes.NameIdentifier)!;
}
