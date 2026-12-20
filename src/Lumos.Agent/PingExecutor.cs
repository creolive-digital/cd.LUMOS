using Lumos.Contracts;
using TaskStatus = Lumos.Contracts.TaskStatus;

namespace Lumos.Agent;

/// <summary>The only executable tool; has no OS or network side effects.</summary>
internal static class PingTool
{
    internal static string Execute() => "pong";
}

/// <summary>Validates identity/expiry and atomically deduplicates bounded ping execution.</summary>
internal sealed class PingExecutor(string deviceId, int capacity = 1024)
{
    private readonly object _gate = new();
    private readonly Dictionary<Guid, (TaskRequest Request, TaskResult Result)> _cache = [];
    internal int ExecutionCount { get; private set; }

    internal TaskResult Execute(TaskRequest? request, DateTimeOffset now)
    {
        lock (_gate)
        {
            var code = ProtocolRules.Validate(request, now);
            if (code == ProtocolErrorCode.None && request!.TargetDeviceId != deviceId) code = ProtocolErrorCode.Forbidden;
            if (code != ProtocolErrorCode.None) return Failure(request?.TaskId ?? Guid.Empty, code, now);
            Purge(now);
            if (_cache.TryGetValue(request!.TaskId, out var cached))
                return cached.Request == request ? cached.Result : Failure(request.TaskId, ProtocolErrorCode.DuplicateTask, now);
            if (_cache.Count >= capacity) return Failure(request.TaskId, ProtocolErrorCode.CapacityExceeded, now);
            var result = new TaskResult(request.TaskId, Protocol.Version, TaskStatus.Succeeded, PingTool.Execute(), ProtocolErrorCode.None, now);
            _cache.Add(request.TaskId, (request, result));
            ExecutionCount++;
            return result;
        }
    }

    internal TaskResult[] Results(DateTimeOffset now)
    {
        lock (_gate)
        {
            Purge(now);
            return _cache.Values.Select(value => value.Result).ToArray();
        }
    }

    private void Purge(DateTimeOffset now)
    {
        // Never evict a live ID to make room: reject capacity instead of risking re-execution.
        foreach (var id in _cache.Where(pair => pair.Value.Request.ExpiresAtUtc <= now).Select(pair => pair.Key).ToArray())
            _cache.Remove(id);
    }

    private static TaskResult Failure(Guid id, ProtocolErrorCode code, DateTimeOffset now) =>
        new(id, Protocol.Version, TaskStatus.Failed, null, code, now);
}
