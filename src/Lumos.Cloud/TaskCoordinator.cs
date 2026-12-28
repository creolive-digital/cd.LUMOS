using Lumos.Contracts;
using Microsoft.AspNetCore.SignalR;
using TaskStatus = Lumos.Contracts.TaskStatus;

namespace Lumos.Cloud;

/// <summary>Atomic in-memory registry, task lifecycle and bounded dispatch service.</summary>
internal sealed class TaskCoordinator(IHubContext<AgentHub> hub, TimeProvider clock,
    ILogger<TaskCoordinator> logger)
{
    private readonly object _gate = new();
    private readonly Dictionary<string, (string ConnectionId, AgentConnectionInfo Info)> _agents = new(StringComparer.Ordinal);
    private readonly Dictionary<Guid, TaskSnapshot> _tasks = [];
    internal const int Capacity = 4096;

    /// <summary>Server-only current transport route; never returned through an owner/model DTO.</summary>
    internal string? Connection(string device) { lock (_gate) return _agents.TryGetValue(device, out var agent) ? agent.ConnectionId : null; }

    /// <summary>Checks authenticated device/current transport under the registry lock.</summary>
    internal bool CurrentConnection(string device, string connection) { lock (_gate) return IsCurrent(device, connection); }

    internal bool Register(string device, string connection)
    {
        lock (_gate)
        {
            if (_agents.ContainsKey(device)) return false;
            _agents.Add(device, (connection, new(device, Protocol.Version, clock.GetUtcNow())));
            return true;
        }
    }

    internal void Disconnect(string device, string connection)
    {
        lock (_gate)
            if (IsCurrent(device, connection)) _agents.Remove(device);
    }

    internal AgentConnectionInfo[] Agents()
    {
        lock (_gate) return _agents.Values.Select(value => value.Info).OrderBy(info => info.DeviceId).ToArray();
    }

    internal TaskSnapshot[] RecentTasks(int max)
    {
        lock (_gate)
            return _tasks.Values
                .OrderByDescending(t => t.Request.CreatedAtUtc)
                .Take(max)
                .Select(t => Refresh(t.Request.TaskId)!)
                .Where(t => t is not null)
                .ToArray();
    }

    internal TaskSnapshot? Get(Guid taskId)
    {
        lock (_gate) return Refresh(taskId);
    }

    internal async Task<(ProtocolErrorCode Code, TaskSnapshot? Snapshot)> SubmitAsync(
        TaskRequest request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var code = ProtocolRules.Validate(request, clock.GetUtcNow());
        if (code != ProtocolErrorCode.None) return (code, null);
        string connection;
        lock (_gate)
        {
            if (_tasks.ContainsKey(request.TaskId)) return (ProtocolErrorCode.DuplicateTask, null);
            if (!_agents.TryGetValue(request.TargetDeviceId, out var agent)) return (ProtocolErrorCode.AgentOffline, null);
            if (_tasks.Count >= Capacity) return (ProtocolErrorCode.CapacityExceeded, null);
            connection = agent.ConnectionId;
            _tasks.Add(request.TaskId, new(request, TaskStatus.Dispatched, null));
        }

        // Reserve before sending: a fast device may acknowledge before SendAsync returns.
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(5));
        try
        {
            await hub.Clients.Client(connection).SendAsync(nameof(IAgentClient.ReceiveTask), request, deadline.Token);
            logger.LogInformation("Task {TaskId} dispatched", request.TaskId);
            return (ProtocolErrorCode.None, Get(request.TaskId));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Delivery may already have occurred. Preserve state for correlation/reconciliation.
            throw;
        }
        catch (Exception)
        {
            logger.LogWarning("Task {TaskId} dispatch unavailable", request.TaskId);
            // Unknown delivery outcome is not proof of failure: leave the task queryable until expiry.
            return (ProtocolErrorCode.DispatchUnavailable, Get(request.TaskId));
        }
    }

    internal ProtocolErrorCode Acknowledge(string device, string connection, Guid taskId)
    {
        lock (_gate)
        {
            var error = CheckAssignment(device, connection, taskId, out var task);
            if (error != ProtocolErrorCode.None) return error;
            if (task!.Status == TaskStatus.Dispatched)
                _tasks[taskId] = task with { Status = TaskStatus.Running };
            // Repeated acknowledgment permits cached-result replay, never a new transition.
            return ProtocolErrorCode.None;
        }
    }

    internal ProtocolErrorCode Report(string device, string connection, TaskResult? result)
    {
        if (result is null) return ProtocolErrorCode.InvalidRequest;
        lock (_gate)
        {
            var error = CheckAssignment(device, connection, result.TaskId, out var task);
            if (error != ProtocolErrorCode.None) return error;
            if (task!.Result == result) return ProtocolErrorCode.None;
            if (task.Status != TaskStatus.Running) return ProtocolErrorCode.InvalidState;
            if (result.ProtocolVersion != Protocol.Version || result.CompletedAtUtc.Offset != TimeSpan.Zero
                || result.CompletedAtUtc >= task.Request.ExpiresAtUtc
                || result.CompletedAtUtc < task.Request.CreatedAtUtc.AddSeconds(-5)
                || result.CompletedAtUtc > clock.GetUtcNow().AddSeconds(5)
                || !Enum.IsDefined(result.ErrorCode)
                || !(result.Status == TaskStatus.Succeeded && result.Output == "pong" && result.ErrorCode == ProtocolErrorCode.None
                    || result.Status == TaskStatus.Failed && result.Output is null && result.ErrorCode != ProtocolErrorCode.None))
                return ProtocolErrorCode.InvalidRequest;
            _tasks[result.TaskId] = task with { Status = result.Status, Result = result };
            logger.LogInformation("Task {TaskId} completed with {Status}", result.TaskId, result.Status);
            return ProtocolErrorCode.None;
        }
    }

    private bool IsCurrent(string device, string connection) =>
        _agents.TryGetValue(device, out var agent) && agent.ConnectionId == connection;

    private ProtocolErrorCode CheckAssignment(string device, string connection, Guid id, out TaskSnapshot? task)
    {
        task = null;
        if (!IsCurrent(device, connection)) return ProtocolErrorCode.Forbidden;
        task = Refresh(id);
        if (task is null) return ProtocolErrorCode.UnknownTask;
        if (task.Request.TargetDeviceId != device) return ProtocolErrorCode.Forbidden;
        return task.Status == TaskStatus.Expired ? ProtocolErrorCode.Expired : ProtocolErrorCode.None;
    }

    private TaskSnapshot? Refresh(Guid id)
    {
        if (!_tasks.TryGetValue(id, out var task)) return null;
        if (task.Status is TaskStatus.Dispatched or TaskStatus.Running && task.Request.ExpiresAtUtc <= clock.GetUtcNow())
        {
            var result = new TaskResult(id, Protocol.Version, TaskStatus.Expired, null,
                ProtocolErrorCode.Expired, clock.GetUtcNow());
            task = task with { Status = TaskStatus.Expired, Result = result };
            _tasks[id] = task;
        }
        return task;
    }
}
