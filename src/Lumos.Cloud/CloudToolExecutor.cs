using Lumos.Brain;
using Lumos.Contracts;
using TaskStatus = Lumos.Contracts.TaskStatus;

namespace Lumos.Cloud;

/// <summary>Typed read-only bridge to the live registry and existing authenticated ping coordinator.</summary>
internal sealed class CloudToolExecutor(TaskCoordinator tasks, LocalCredentials credentials,
    IToolAuthorizationPolicy policy, TimeProvider clock, IToolAuditSink audit, CodexTaskCoordinator codex) : IToolExecutor
{
    /// <inheritdoc />
    public async Task<ToolExecutionResult> ExecuteAsync(ToolDefinition definition, ToolInvocation invocation,
        ToolExecutionContext context, CancellationToken cancellationToken)
    {
        if (context.ExpiresAtUtc <= clock.GetUtcNow())
            return Result(invocation, context, ToolExecutionStatus.TimedOut, ToolResultCode.TimedOutBeforeDispatch);
        if (!policy.IsAuthorized(context, definition))
            return Result(invocation, context, ToolExecutionStatus.Rejected, ToolResultCode.Unauthorized);
        if (invocation.Name != definition.Name || !KnownName(invocation.Name))
            return Result(invocation, context, ToolExecutionStatus.Rejected, ToolResultCode.UnknownTool);
        if (cancellationToken.IsCancellationRequested)
            return Result(invocation, context, ToolExecutionStatus.Cancelled, ToolResultCode.CancelledBeforeDispatch);
        if (CodexName(invocation.Name)) return await ExecuteCodexAsync(invocation, context, cancellationToken);
        if (invocation.Name == ToolNames.ListConnectedDevices)
        {
            if (invocation.Arguments.TargetDeviceId is not null)
                return Result(invocation, context, ToolExecutionStatus.Rejected, ToolResultCode.InvalidArguments);
            return Result(invocation, context, ToolExecutionStatus.Completed, ToolResultCode.DevicesListed,
                devices: tasks.Agents().Select(a => new ConnectedDevice(a.DeviceId, true)).ToArray());
        }
        var target = invocation.Arguments.TargetDeviceId;
        if (!ProtocolRules.IsDeviceId(target) || !credentials.IsKnownDevice(target!))
            return Result(invocation, context, ToolExecutionStatus.Rejected, ToolResultCode.UnsupportedDevice);
        var now = clock.GetUtcNow();
        var request = new TaskRequest(Guid.NewGuid(), Protocol.Version, target!, Protocol.Ping, now, context.ExpiresAtUtc);
        try
        {
            var pending = tasks.SubmitAsync(request, cancellationToken);
            // Submit reserves synchronously before its first I/O await. Retain correlation even if
            // the caller's deadline wins the result wait; a receipt alone never proves execution.
            if (tasks.Get(request.TaskId) is not null)
                audit.Record(context, Result(invocation, context, ToolExecutionStatus.Executing,
                    ToolResultCode.None, request.TaskId).Metadata);
            var submitted = await pending;
            if (submitted.Code == ProtocolErrorCode.AgentOffline)
                return Result(invocation, context, ToolExecutionStatus.Offline, ToolResultCode.AgentOffline);
            if (submitted.Code != ProtocolErrorCode.None)
                return Result(invocation, context,
                    tasks.Get(request.TaskId) is null ? ToolExecutionStatus.Rejected : ToolExecutionStatus.Uncertain,
                    tasks.Get(request.TaskId) is null ? ToolResultCode.TaskFailed : ToolResultCode.DeliveryUncertain,
                    tasks.Get(request.TaskId) is null ? null : request.TaskId);
            while (true)
            {
                var terminal = VerifiedTerminal(invocation, context, request);
                if (terminal is not null) return terminal;
                await Task.Delay(20, cancellationToken);
            }
        }
        catch (OperationCanceledException)
        {
            var terminal = VerifiedTerminal(invocation, context, request);
            if (terminal is not null) return terminal;
            var reserved = tasks.Get(request.TaskId) is not null;
            var expired = clock.GetUtcNow() >= context.ExpiresAtUtc;
            return Result(invocation, context,
                reserved ? ToolExecutionStatus.Uncertain : expired ? ToolExecutionStatus.TimedOut : ToolExecutionStatus.Cancelled,
                reserved ? expired ? ToolResultCode.TimedOutAfterDispatch : ToolResultCode.CancelledAfterDispatch
                    : expired ? ToolResultCode.TimedOutBeforeDispatch : ToolResultCode.CancelledBeforeDispatch,
                reserved ? request.TaskId : null);
        }
        catch (Exception)
        {
            return Result(invocation, context, ToolExecutionStatus.Uncertain, ToolResultCode.DeliveryUncertain,
                tasks.Get(request.TaskId) is null ? null : request.TaskId);
        }
    }

    private ToolExecutionResult? VerifiedTerminal(ToolInvocation invocation, ToolExecutionContext context, TaskRequest request)
    {
        var task = tasks.Get(request.TaskId);
        if (task?.Status == TaskStatus.Expired)
            return Result(invocation, context, ToolExecutionStatus.TimedOut, ToolResultCode.TaskExpired, request.TaskId);
        if (task?.Status == TaskStatus.Failed)
            return Result(invocation, context, ToolExecutionStatus.Failed, ToolResultCode.TaskFailed, request.TaskId);
        if (task?.Status != TaskStatus.Succeeded) return null;
        if (task.Request != request || task.Result is not { Status: TaskStatus.Succeeded, Output: "pong", ErrorCode: ProtocolErrorCode.None } report
            || report.TaskId != request.TaskId || report.ProtocolVersion != Protocol.Version)
            return Result(invocation, context, ToolExecutionStatus.Failed, ToolResultCode.InvalidToolResult, request.TaskId);
        return Result(invocation, context, ToolExecutionStatus.Completed, ToolResultCode.PongVerified, request.TaskId,
            ping: new(request.TaskId, request.TargetDeviceId, "pong"));
    }


    private async Task<ToolExecutionResult> ExecuteCodexAsync(ToolInvocation invocation, ToolExecutionContext context, CancellationToken token)
    {
        if (!context.AllowCodexTools) return Result(invocation, context, ToolExecutionStatus.Rejected, ToolResultCode.Unauthorized);
        if (invocation.Name == ToolNames.CodexTaskStatus)
        {
            var outcome = codex.Get(context.OwnerId, invocation.Arguments.CodexTaskId ?? Guid.Empty);
            if (outcome.Code != CodexErrorCode.None || outcome.Task is null)
                return Result(invocation, context, ToolExecutionStatus.Rejected, ToolResultCode.CodexUnavailable);
            var summary = Summary(outcome.Task);
            return Result(invocation, context, ToolExecutionStatus.Completed, ToolResultCode.CodexTaskObserved, summary.TaskId)
                with { Codex = new(Task: summary) };
        }
        if (invocation.Name == ToolNames.CodexReview)
        {
            var outcome = await codex.ProposeAsync(context.OwnerId, new(invocation.Arguments.TargetDeviceId!,
                invocation.Arguments.WorkspaceId!, invocation.Arguments.ReviewInstruction!), token);
            if (outcome.Code != CodexErrorCode.None || outcome.Task is null)
                return Result(invocation, context, outcome.Code == CodexErrorCode.AgentOffline ? ToolExecutionStatus.Offline : ToolExecutionStatus.Rejected,
                    ToolResultCode.CodexUnavailable);
            var summary = Summary(outcome.Task);
            return Result(invocation, context, ToolExecutionStatus.AwaitingApproval, ToolResultCode.CodexProposalCreated, summary.TaskId)
                with { Codex = new(Task: summary) };
        }
        var discovered = await codex.GetAgentAsync(context.OwnerId, invocation.Arguments.TargetDeviceId!, token);
        if (discovered.Info is null)
            return Result(invocation, context, discovered.Code == CodexErrorCode.AgentOffline ? ToolExecutionStatus.Offline : ToolExecutionStatus.Failed,
                ToolResultCode.CodexUnavailable);
        return Result(invocation, context, ToolExecutionStatus.Completed,
            invocation.Name == ToolNames.CodexStatus ? ToolResultCode.CodexStatusObserved : ToolResultCode.WorkspacesListed)
            with { Codex = invocation.Name == ToolNames.CodexStatus ? new(Availability: discovered.Info.Availability)
                : new(Workspaces: discovered.Info.Workspaces) };
    }

    private static CodexTaskSummary Summary(CodexTaskSnapshot snapshot) => new(snapshot.Proposal.TaskId,
        snapshot.Proposal.Request.TargetDeviceId, snapshot.Proposal.Request.WorkspaceId, snapshot.State, snapshot.Code);

    private static bool CodexName(string? name) => name is ToolNames.CodexStatus or ToolNames.ListWorkspaces or ToolNames.CodexReview or ToolNames.CodexTaskStatus;
    private static bool KnownName(string? name) => name is ToolNames.ListConnectedDevices or ToolNames.SystemPing || CodexName(name);

    private static ToolExecutionResult Result(ToolInvocation invocation, ToolExecutionContext context,
        ToolExecutionStatus status, ToolResultCode code, Guid? taskId = null,
        IReadOnlyList<ConnectedDevice>? devices = null, PingReceipt? ping = null) =>
        new(new(context.OperationId, invocation.InvocationId, KnownName(invocation.Name) ? invocation.Name : null,
            ProtocolRules.IsDeviceId(invocation.Arguments.TargetDeviceId) ? invocation.Arguments.TargetDeviceId : null,
            taskId, status, code, 0), devices, ping);
}
