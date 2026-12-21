using System.Diagnostics;
using System.Text.Json;
using Lumos.Contracts;

namespace Lumos.Brain;

/// <summary>Creates request-scoped bounded deduplication around authorization, execution and safe audit.</summary>
public sealed class ToolExecutionCoordinator
{
    internal readonly IToolRegistry Registry;
    internal readonly IToolAuthorizationPolicy Policy;
    internal readonly IToolExecutor Executor;
    internal readonly IToolAuditSink Audit;
    internal readonly ToolOptions Options;
    internal readonly TimeProvider Clock;

    /// <summary>Captures trusted dependencies without executing tools or reading credentials.</summary>
    /// <param name="registry">Immutable explicit allowlist.</param>
    /// <param name="policy">Application authorization.</param>
    /// <param name="executor">Typed Cloud/SignalR bridge.</param>
    /// <param name="audit">Bounded metadata sink.</param>
    /// <param name="options">Validated hard-bounded budgets.</param>
    /// <param name="clock">UTC clock.</param>
    public ToolExecutionCoordinator(IToolRegistry registry, IToolAuthorizationPolicy policy, IToolExecutor executor,
        IToolAuditSink audit, ToolOptions options, TimeProvider? clock = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();
        Registry = registry ?? throw new ArgumentNullException(nameof(registry));
        Policy = policy ?? throw new ArgumentNullException(nameof(policy));
        Executor = executor ?? throw new ArgumentNullException(nameof(executor));
        Audit = audit ?? throw new ArgumentNullException(nameof(audit));
        Options = options;
        Clock = clock ?? TimeProvider.System;
    }

    /// <summary>Creates a new logical operation; never reuse after an ambiguous HTTP outcome.</summary>
    /// <param name="context">Trusted server caller/session/deadline.</param>
    /// <returns>Bounded operation whose cache lives only for this logical request.</returns>
    public ToolOperation BeginOperation(ToolExecutionContext context) => new(this, context);

    /// <summary>Returns latest safe evidence per invocation, including uncertain in-flight work.</summary>
    /// <param name="context">Trusted owner/operation mapping.</param>
    /// <returns>At most four metadata items, never raw arguments/signatures.</returns>
    public IReadOnlyList<ToolExecutionMetadata> ReadEvidence(ToolExecutionContext context) =>
        Audit.Read(context.OwnerId, context.OperationId).GroupBy(m => m.InvocationId).Select(g => g.Last())
            .Take(4).Select(m => m.Status == ToolExecutionStatus.Executing
                ? m with { Status = ToolExecutionStatus.Uncertain, Code = ToolResultCode.DeliveryUncertain } : m).ToArray();

    internal bool TryAudit(ToolExecutionContext context, ToolExecutionMetadata metadata)
    {
        try { Audit.Record(context, metadata); return true; }
        catch (Exception) { return false; }
    }

    internal static bool ValidResult(ToolDefinition definition, ToolInvocation invocation, ToolExecutionContext context, ToolExecutionResult? result)
    {
        if (result is null || result.Metadata is not { } evidence || evidence.OperationId != context.OperationId
            || evidence.InvocationId != invocation.InvocationId || evidence.ToolName != definition.Name
            || evidence.TargetDeviceId != invocation.Arguments.TargetDeviceId || !Enum.IsDefined(evidence.Status)
            || !Enum.IsDefined(evidence.Code) || evidence.Status == ToolExecutionStatus.Executing
            || evidence.ElapsedMilliseconds < 0) return false;
        if (definition.OutputContract == ToolOutputContract.CodexMetadata) return ValidCodexResult(definition, invocation, result);
        if (result.Codex is not null) return false;
        if (evidence.Status == ToolExecutionStatus.AwaitingApproval) return false;
        if (evidence.Status != ToolExecutionStatus.Completed) return result.Devices is null && result.Ping is null;
        if (definition.OutputContract == ToolOutputContract.ConnectedDevices)
            return evidence.Code == ToolResultCode.DevicesListed && evidence.TaskId is null && result.Ping is null
                && result.Devices is { Count: <= 16 } && result.Devices.All(d => d is not null && ProtocolRules.IsDeviceId(d.DeviceId) && d.Connected)
                && result.Devices.Select(d => d.DeviceId).Distinct(StringComparer.Ordinal).Count() == result.Devices.Count;
        return evidence.Code == ToolResultCode.PongVerified && result.Devices is null && evidence.TaskId is { } id && id != Guid.Empty
            && result.Ping is { Output: "pong" } ping && ping.TaskId == id && ping.TargetDeviceId == invocation.Arguments.TargetDeviceId;
    }

    private static bool ValidCodexResult(ToolDefinition definition, ToolInvocation invocation, ToolExecutionResult result)
    {
        if (result.Devices is not null || result.Ping is not null) return false;
        var evidence = result.Metadata;
        if (evidence.Status is not (ToolExecutionStatus.Completed or ToolExecutionStatus.AwaitingApproval))
            return result.Codex is null;
        var payload = result.Codex;
        if (payload is null) return false;
        if (definition.Name == ToolNames.CodexStatus)
            return evidence.Status == ToolExecutionStatus.Completed && evidence.Code == ToolResultCode.CodexStatusObserved
                && evidence.TaskId is null && payload.Workspaces is null && payload.Task is null
                && payload.Availability is { } a && Enum.IsDefined(a.Code)
                && (a.Version is null || a.Version.Length <= 32 && a.Version.Split('.').Length == 3
                    && a.Version.Split('.').All(p => p.Length > 0 && p.All(char.IsAsciiDigit)));
        if (definition.Name == ToolNames.ListWorkspaces)
            return evidence.Status == ToolExecutionStatus.Completed && evidence.Code == ToolResultCode.WorkspacesListed
                && evidence.TaskId is null && payload.Availability is null && payload.Task is null
                && payload.Workspaces is { Count: <= 8 } workspaces
                && workspaces.All(w => w is not null && w.Synthetic && ProtocolRules.IsDeviceId(w.Id)
                    && w.DisplayName is { Length: > 0 and <= 64 } && !w.DisplayName.Any(char.IsControl))
                && workspaces.Select(w => w.Id).Distinct(StringComparer.Ordinal).Count() == workspaces.Count;
        return payload.Availability is null && payload.Workspaces is null && payload.Task is { } task && task.TaskId != Guid.Empty
            && evidence.TaskId == task.TaskId && ProtocolRules.IsDeviceId(task.WorkspaceId) && ProtocolRules.IsDeviceId(task.TargetDeviceId)
            && Enum.IsDefined(task.State) && Enum.IsDefined(task.Code)
            && (definition.Name == ToolNames.CodexReview
                ? evidence.Status == ToolExecutionStatus.AwaitingApproval && evidence.Code == ToolResultCode.CodexProposalCreated
                    && task.State == CodexTaskState.AwaitingApproval && task.Code == CodexErrorCode.None
                    && task.WorkspaceId == invocation.Arguments.WorkspaceId && task.TargetDeviceId == invocation.Arguments.TargetDeviceId
                : evidence.Status == ToolExecutionStatus.Completed && evidence.Code == ToolResultCode.CodexTaskObserved
                    && task.TaskId == invocation.Arguments.CodexTaskId);
    }
}

/// <summary>Serialized request-local invocation cache; duplicates never repeat an executed tool.</summary>
public sealed class ToolOperation
{
    private readonly ToolExecutionCoordinator _owner;
    private readonly ToolExecutionContext _context;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Dictionary<string, ToolExecutionResult> _cache = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _callIds = new(StringComparer.Ordinal);
    private int _requests;

    internal ToolOperation(ToolExecutionCoordinator owner, ToolExecutionContext context) { _owner = owner; _context = context; }

    /// <summary>Validates/authorizes and invokes at most once per canonical name/target; repeated IDs must retain arguments.</summary>
    /// <param name="name">Untrusted structured function name.</param>
    /// <param name="arguments">Untrusted JSON object, validated against the closed schema.</param>
    /// <param name="providerCallId">Optional opaque correlation; internal only, never audit/API data.</param>
    /// <param name="cancellationToken">Caller and whole-operation cancellation.</param>
    /// <returns>Safe typed actual result, rejection or uncertain outcome.</returns>
    public async Task<ToolExecutionResult> InvokeAsync(string name, JsonElement arguments, string? providerCallId, CancellationToken cancellationToken)
    {
        try { await _gate.WaitAsync(cancellationToken); }
        catch (OperationCanceledException) { return Reject(name, null, ToolExecutionStatus.Cancelled, ToolResultCode.CancelledBeforeDispatch); }
        try
        {
            if (++_requests > _owner.Options.MaxModelRounds)
                return Reject(name, null, ToolExecutionStatus.Rejected, ToolResultCode.TooManyCalls);
            var definition = _owner.Registry.Find(name);
            if (definition is null) return Reject(null, null, ToolExecutionStatus.Rejected, ToolResultCode.UnknownTool);
            if (_context.ExpiresAtUtc <= _owner.Clock.GetUtcNow())
                return Reject(name, null, ToolExecutionStatus.TimedOut, ToolResultCode.TimedOutBeforeDispatch);
            if (!_owner.Policy.IsAuthorized(_context, definition))
                return Reject(name, null, ToolExecutionStatus.Rejected, ToolResultCode.Unauthorized);
            if (!_owner.Registry.TryBind(name, arguments, out var bound))
                return Reject(name, null, ToolExecutionStatus.Rejected, ToolResultCode.InvalidArguments);
            var canonical = name + "|" + bound.TargetDeviceId + "|" + bound.WorkspaceId + "|" + bound.CodexTaskId + "|" + bound.ReviewInstruction;
            if (providerCallId is not null)
            {
                if (providerCallId.Length is 0 or > 256) return Reject(name, bound.TargetDeviceId, ToolExecutionStatus.Rejected, ToolResultCode.InvalidArguments);
                if (_callIds.TryGetValue(providerCallId, out var prior) && prior != canonical)
                    return Reject(name, bound.TargetDeviceId, ToolExecutionStatus.Rejected, ToolResultCode.DuplicateConflict);
                _callIds[providerCallId] = canonical;
            }
            if (_cache.TryGetValue(canonical, out var cached)) return cached;
            if (_cache.Count >= _owner.Options.MaxExecutions)
                return Reject(name, bound.TargetDeviceId, ToolExecutionStatus.Rejected, ToolResultCode.TooManyCalls);
            if (cancellationToken.IsCancellationRequested)
                return Reject(name, bound.TargetDeviceId, ToolExecutionStatus.Cancelled, ToolResultCode.CancelledBeforeDispatch);

            var invocation = new ToolInvocation(Guid.NewGuid(), name, bound);
            var start = new ToolExecutionMetadata(_context.OperationId, invocation.InvocationId, name, bound.TargetDeviceId,
                null, ToolExecutionStatus.Executing, ToolResultCode.None, 0);
            // Reserve a non-replayable cache entry before calling even a failing/cancelled executor.
            _cache[canonical] = new(start with { Status = ToolExecutionStatus.Uncertain, Code = ToolResultCode.DeliveryUncertain });
            if (!_owner.TryAudit(_context, start))
                return _cache[canonical] = new(start with { Status = ToolExecutionStatus.Rejected, Code = ToolResultCode.AuditUnavailable });
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var expires = _owner.Clock.GetUtcNow().AddMilliseconds(definition.TimeoutMilliseconds);
            if (expires > _context.ExpiresAtUtc) expires = _context.ExpiresAtUtc;
            var remaining = expires - _owner.Clock.GetUtcNow();
            if (remaining <= TimeSpan.Zero) remaining = TimeSpan.FromMilliseconds(1);
            deadline.CancelAfter(remaining);
            var executionContext = _context with { ExpiresAtUtc = expires };
            var watch = Stopwatch.StartNew();
            ToolExecutionResult result;
            try
            {
                result = await _owner.Executor.ExecuteAsync(definition, invocation, executionContext, deadline.Token).WaitAsync(deadline.Token);
                if (!ToolExecutionCoordinator.ValidResult(definition, invocation, _context, result))
                    result = new(start with { Status = ToolExecutionStatus.Failed, Code = ToolResultCode.InvalidToolResult });
            }
            catch (OperationCanceledException)
            {
                // Executor may already have dispatched. Never infer nonexecution or replay it.
                var receipt = _owner.ReadEvidence(_context).LastOrDefault(e => e.InvocationId == invocation.InvocationId);
                if (receipt?.TaskId is not null) start = start with { TaskId = receipt.TaskId };
                result = new(start with { Status = ToolExecutionStatus.Uncertain,
                    Code = cancellationToken.IsCancellationRequested ? ToolResultCode.CancelledAfterDispatch : ToolResultCode.TimedOutAfterDispatch });
            }
            catch (Exception) { result = new(start with { Status = ToolExecutionStatus.Uncertain, Code = ToolResultCode.DeliveryUncertain }); }
            result = result with { Metadata = result.Metadata with { ElapsedMilliseconds = watch.ElapsedMilliseconds },
                Devices = result.Devices is null ? null : Array.AsReadOnly(result.Devices.ToArray()),
                Codex = result.Codex is null ? null : result.Codex with
                { Workspaces = result.Codex.Workspaces is null ? null : Array.AsReadOnly(result.Codex.Workspaces.ToArray()) } };
            if (!_owner.TryAudit(_context, result.Metadata))
                result = new(result.Metadata with { Status = ToolExecutionStatus.Uncertain, Code = ToolResultCode.AuditUnavailable });
            _cache[canonical] = result;
            return result;
        }
        finally { _gate.Release(); }
    }

    private ToolExecutionResult Reject(string? name, string? target, ToolExecutionStatus status, ToolResultCode code)
    {
        var result = new ToolExecutionResult(new(_context.OperationId, Guid.NewGuid(),
            ToolRegistry.KnownName(name) ? name : null, target, null, status, code, 0));
        _owner.TryAudit(_context, result.Metadata);
        return result;
    }
}
