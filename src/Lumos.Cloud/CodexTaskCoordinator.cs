using Lumos.Contracts;
using Microsoft.AspNetCore.SignalR;

namespace Lumos.Cloud;

/// <summary>Trusted in-memory limits; no remote configuration endpoint.</summary>
internal sealed record CodexTaskOptions(int Capacity = 128, int ApprovalSeconds = 120, int LifetimeSeconds = 600)
{
    internal void Validate()
    {
        if (Capacity is < 1 or > 256 || ApprovalSeconds is < 10 or > 120
            || LifetimeSeconds <= ApprovalSeconds || LifetimeSeconds > 600)
            throw new InvalidOperationException("Invalid Codex task limits.");
    }
}

/// <summary>Owner-bound immutable proposals/single-use approval and correlated Agent evidence. Never starts a local process.</summary>
internal sealed class CodexTaskCoordinator(IHubContext<AgentHub> hub, TaskCoordinator devices,
    LocalCredentials credentials, TimeProvider clock, CodexTaskOptions options)
{
    private sealed class Entry(string owner, CodexTaskSnapshot snapshot)
    {
        internal readonly string Owner = owner;
        internal CodexTaskSnapshot Snapshot = snapshot;
        internal CodexTaskUpdate? LastUpdate;
        internal DateTimeOffset? RunningAt;
    }

    private readonly object _gate = new();
    private readonly Dictionary<Guid, Entry> _tasks = [];

    internal async Task<(CodexErrorCode Code, CodexAgentInfo? Info)> GetAgentAsync(string owner, string device, CancellationToken token)
    {
        if (!SafeOwner(owner)) return (CodexErrorCode.Forbidden, null);
        if (!ProtocolRules.IsDeviceId(device) || !credentials.IsKnownDevice(device)) return (CodexErrorCode.NotFound, null);
        var connection = devices.Connection(device);
        if (connection is null) return (CodexErrorCode.AgentOffline, null);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(5));
        try
        {
            var info = await hub.Clients.Client(connection).InvokeAsync<CodexAgentInfo>("GetCodexInfo", deadline.Token);
            if (!devices.CurrentConnection(device, connection) || !ValidInfo(info, device))
                return (CodexErrorCode.Unavailable, null);
            return (CodexErrorCode.None, info with { Workspaces = Array.AsReadOnly(info.Workspaces.ToArray()) });
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch (Exception) { return (CodexErrorCode.Unavailable, null); }
    }

    internal async Task<CodexTaskOutcome> ProposeAsync(string owner, CodexReviewRequest request, CancellationToken token)
    {
        if (!SafeOwner(owner)) return new(CodexErrorCode.Forbidden);
        if (!CodexRules.ValidRequest(request)) return new(CodexErrorCode.InvalidRequest);
        var discovery = await GetAgentAsync(owner, request.TargetDeviceId, token);
        if (discovery.Code != CodexErrorCode.None) return new(discovery.Code);
        if (!discovery.Info!.Workspaces.Any(w => w.Id == request.WorkspaceId && w.Synthetic)) return new(CodexErrorCode.InvalidWorkspace);
        token.ThrowIfCancellationRequested();
        lock (_gate)
        {
            if (_tasks.Count >= options.Capacity) return new(CodexErrorCode.CapacityExceeded);
            var now = clock.GetUtcNow();
            var proposal = new CodexTaskProposal(Guid.NewGuid(), request, now,
                now.AddSeconds(options.ApprovalSeconds), now.AddSeconds(options.LifetimeSeconds));
            var snapshot = new CodexTaskSnapshot(proposal, CodexTaskState.AwaitingApproval, CodexErrorCode.None);
            _tasks.Add(proposal.TaskId, new(owner, snapshot));
            return new(CodexErrorCode.None, snapshot);
        }
    }

    internal CodexTaskOutcome Get(string owner, Guid id)
    {
        lock (_gate)
        {
            var entry = Owned(owner, id);
            return entry is null ? new(CodexErrorCode.NotFound) : new(CodexErrorCode.None, Refresh(entry));
        }
    }

    internal async Task<CodexTaskOutcome> ApproveAsync(string owner, Guid id, CodexApproveRequest approval, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        CodexDispatch dispatch;
        string connection;
        lock (_gate)
        {
            var entry = Owned(owner, id);
            if (entry is null) return new(CodexErrorCode.NotFound);
            var snapshot = Refresh(entry);
            if (snapshot.State != CodexTaskState.AwaitingApproval) return new(CodexErrorCode.AlreadyDecided, snapshot);
            if (approval is null || !approval.ConfirmReadOnlyReview || !CodexRules.ValidProposal(approval.Proposal) || approval.Proposal != snapshot.Proposal)
                return new(CodexErrorCode.InvalidRequest, snapshot);
            connection = devices.Connection(snapshot.Proposal.Request.TargetDeviceId)!;
            if (connection is null) return new(CodexErrorCode.AgentOffline, snapshot);
            var approvalId = Guid.NewGuid();
            entry.Snapshot = snapshot with { State = CodexTaskState.Approved, ApprovalId = approvalId };
            dispatch = new(CodexProtocol.Version, approvalId, snapshot.Proposal, clock.GetUtcNow());
        }
        try
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
            deadline.CancelAfter(TimeSpan.FromSeconds(5));
            await hub.Clients.Client(connection).SendAsync("ReceiveCodexTask", dispatch, deadline.Token);
            return Get(owner, id);
        }
        catch (Exception)
        {
            lock (_gate)
            {
                var entry = _tasks[id];
                // A receipt can race send completion; preserve actual later device evidence.
                if (entry.Snapshot.State == CodexTaskState.Approved)
                    entry.Snapshot = entry.Snapshot with { State = CodexTaskState.Uncertain, Code = CodexErrorCode.DispatchUncertain };
                return new(CodexErrorCode.DispatchUncertain, entry.Snapshot);
            }
        }
    }

    internal CodexTaskOutcome Reject(string owner, Guid id)
    {
        lock (_gate)
        {
            var entry = Owned(owner, id);
            if (entry is null) return new(CodexErrorCode.NotFound);
            var snapshot = Refresh(entry);
            if (snapshot.State != CodexTaskState.AwaitingApproval) return new(CodexErrorCode.AlreadyDecided, snapshot);
            return new(CodexErrorCode.None, entry.Snapshot = snapshot with { State = CodexTaskState.Rejected, Code = CodexErrorCode.Rejected });
        }
    }

    internal async Task<CodexTaskOutcome> CancelAsync(string owner, Guid id, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        CodexCancellation cancellation;
        string? connection;
        lock (_gate)
        {
            var entry = Owned(owner, id);
            if (entry is null) return new(CodexErrorCode.NotFound);
            var snapshot = Refresh(entry);
            if (snapshot.State == CodexTaskState.AwaitingApproval)
                return new(CodexErrorCode.None, entry.Snapshot = snapshot with
                { State = CodexTaskState.Cancelled, Code = CodexErrorCode.Cancelled, CancellationRequested = true });
            if (CodexRules.IsTerminal(snapshot.State) && snapshot.State != CodexTaskState.Uncertain)
                return new(CodexErrorCode.AlreadyDecided, snapshot);
            if (snapshot.ApprovalId is not { } approvalId) return new(CodexErrorCode.InvalidTransition, snapshot);
            entry.Snapshot = snapshot with { CancellationRequested = true };
            cancellation = new(CodexProtocol.Version, id, approvalId);
            connection = devices.Connection(snapshot.Proposal.Request.TargetDeviceId);
            if (connection is null)
                return new(CodexErrorCode.AgentOffline, entry.Snapshot = entry.Snapshot with
                { State = CodexTaskState.Uncertain, Code = CodexErrorCode.TerminationUncertain });
        }
        try
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
            deadline.CancelAfter(TimeSpan.FromSeconds(5));
            await hub.Clients.Client(connection).SendAsync("CancelCodexTask", cancellation, deadline.Token);
            return Get(owner, id);
        }
        catch (Exception)
        {
            lock (_gate)
            {
                var entry = _tasks[id];
                if (!CodexRules.IsTerminal(entry.Snapshot.State))
                    entry.Snapshot = entry.Snapshot with { State = CodexTaskState.Uncertain, Code = CodexErrorCode.TerminationUncertain };
                return new(CodexErrorCode.TerminationUncertain, entry.Snapshot);
            }
        }
    }

    internal CodexErrorCode Report(string device, string connection, CodexTaskUpdate? update)
    {
        lock (_gate)
        {
            if (!devices.CurrentConnection(device, connection)) return CodexErrorCode.Forbidden;
            if (update is null || !_tasks.TryGetValue(update.TaskId, out var entry)) return CodexErrorCode.NotFound;
            var snapshot = Refresh(entry);
            if (snapshot.Proposal.Request.TargetDeviceId != device) return CodexErrorCode.Forbidden;
            if (update.ProtocolVersion != CodexProtocol.Version || update.ApprovalId == Guid.Empty || update.ApprovalId != snapshot.ApprovalId
                || update.ReportedAtUtc.Offset != TimeSpan.Zero || update.ReportedAtUtc < snapshot.Proposal.CreatedAtUtc
                || update.ReportedAtUtc > clock.GetUtcNow().AddSeconds(5) || !ValidUpdate(update))
                return CodexErrorCode.InvalidRequest;
            if (entry.LastUpdate == update) return CodexErrorCode.None;
            if (snapshot.ApprovalId is null || snapshot.State == CodexTaskState.AwaitingApproval
                || CodexRules.IsTerminal(snapshot.State) && snapshot.State != CodexTaskState.Uncertain)
                return CodexErrorCode.InvalidTransition;
            if (update.State == CodexTaskState.Queued && snapshot.State != CodexTaskState.Approved
                || update.State == CodexTaskState.Running && snapshot.State != CodexTaskState.Queued
                || update.State == CodexTaskState.Succeeded && snapshot.State is not (CodexTaskState.Running or CodexTaskState.Uncertain)
                || snapshot.State == CodexTaskState.Uncertain && !CodexRules.IsTerminal(update.State)
                || update.State == CodexTaskState.Succeeded && (update.ReportedAtUtc >= snapshot.Proposal.ExpiresAtUtc
                    || entry.RunningAt is { } started && update.ReportedAtUtc > started.AddSeconds(snapshot.Proposal.Request.TimeoutSeconds + 5)))
                return CodexErrorCode.InvalidTransition;
            if (update.State == CodexTaskState.Running) entry.RunningAt = update.ReportedAtUtc;
            entry.Snapshot = snapshot with { State = update.State, Code = update.Code, Result = update.Result };
            entry.LastUpdate = update;
            return CodexErrorCode.None;
        }
    }

    private Entry? Owned(string owner, Guid id) => SafeOwner(owner) && id != Guid.Empty
        && _tasks.TryGetValue(id, out var entry) && entry.Owner == owner ? entry : null;

    private CodexTaskSnapshot Refresh(Entry entry)
    {
        var snapshot = entry.Snapshot;
        var now = clock.GetUtcNow();
        if (snapshot.State == CodexTaskState.AwaitingApproval && snapshot.Proposal.ApprovalExpiresAtUtc <= now)
            entry.Snapshot = snapshot with { State = CodexTaskState.TimedOut, Code = CodexErrorCode.Expired };
        else if (!CodexRules.IsTerminal(snapshot.State) && snapshot.Proposal.ExpiresAtUtc <= now)
            entry.Snapshot = snapshot with { State = CodexTaskState.Uncertain, Code = CodexErrorCode.Expired };
        return entry.Snapshot;
    }

    private static bool SafeOwner(string? owner) => owner is { Length: > 0 and <= 128 }
        && owner.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.');

    private static bool ValidUpdate(CodexTaskUpdate update) => Enum.IsDefined(update.State) && Enum.IsDefined(update.Code)
        && (update.State == CodexTaskState.Succeeded
            ? update.Code == CodexErrorCode.None && update.Result is { ExitCode: 0, FindingCount: >= 0 and <= 1000, EventCount: > 0 and <= 128 }
            : update.Result is null && (update.State is CodexTaskState.Queued or CodexTaskState.Running
                ? update.Code == CodexErrorCode.None
                : update.State is CodexTaskState.Failed or CodexTaskState.Cancelled or CodexTaskState.TimedOut or CodexTaskState.Uncertain
                    && update.Code != CodexErrorCode.None));

    private static bool ValidInfo(CodexAgentInfo? info, string device) => info is not null
        && info.ProtocolVersion == CodexProtocol.Version && info.DeviceId == device && info.Availability is { } availability
        && Enum.IsDefined(availability.Code) && (availability.Version is null || availability.Version.Length <= 32
            && availability.Version.Split('.').Length == 3 && availability.Version.All(c => char.IsAsciiDigit(c) || c == '.'))
        && (!availability.LiveExecutionEnabled || availability.Installed && availability.NonInteractiveSupported && availability.ReadOnlySupported)
        && info.Workspaces is { Count: <= 8 } && info.Workspaces.All(w => w is not null && w.Synthetic
            && ProtocolRules.IsDeviceId(w.Id) && w.DisplayName is { Length: > 0 and <= 64 } && !w.DisplayName.Any(char.IsControl))
        && info.Workspaces.Select(w => w.Id).Distinct(StringComparer.Ordinal).Count() == info.Workspaces.Count;
}
