using System.Threading.Channels;
using Lumos.Contracts;

namespace Lumos.Agent;

/// <summary>Agent-local runtime contract; fakes never invoke authenticated generation.</summary>
internal interface ICodexRuntime
{
    Task<CodexAgentInfo> GetInfoAsync(CancellationToken token);
    Task<CodexErrorCode> EnqueueAsync(CodexDispatch dispatch, CancellationToken token);
    Task<CodexErrorCode> CancelAsync(CodexCancellation cancellation, CancellationToken token);
    IReadOnlyList<CodexTaskUpdate> Snapshots();
    Task RunAsync(Func<CodexTaskUpdate, CancellationToken, Task> report, CancellationToken token);
}

/// <summary>Single active execution, bounded queue and retained IDs; no reconnect execution replay.</summary>
internal sealed class CodexRuntimeManager : ICodexRuntime
{
    private sealed class Entry(CodexDispatch dispatch)
    {
        internal readonly CodexDispatch Dispatch = dispatch;
        internal readonly CancellationTokenSource Stop = new();
        internal readonly TaskCompletionSource Ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal CodexTaskUpdate Update = new(CodexProtocol.Version, dispatch.Proposal.TaskId, dispatch.ApprovalId,
            CodexTaskState.Queued, CodexErrorCode.None, null, DateTimeOffset.UtcNow);
    }

    private readonly object _gate = new();
    private readonly Dictionary<Guid, Entry> _entries = [];
    private readonly Channel<Entry> _queue;
    private readonly string _device;
    private readonly CodexExecutionOptions _options;
    private readonly CodexWorkspaceRegistry _workspaces;
    private readonly ICodexProcessRunner _runner;
    private readonly ICodexIsolationPolicy _isolation;
    private readonly TimeProvider _clock;
    private readonly SemaphoreSlim _probeGate = new(1, 1);
    private CodexAgentInfo? _cachedInfo;
    private DateTimeOffset _probeUntil;
    private Func<CodexTaskUpdate, CancellationToken, Task>? _report;
    private int _started;
    private bool _quarantined;

    internal CodexRuntimeManager(string device, CodexExecutionOptions options, ICodexProcessRunner? runner = null,
        ICodexIsolationPolicy? isolation = null, TimeProvider? clock = null)
    {
        if (!ProtocolRules.IsDeviceId(device)) throw new InvalidOperationException("Invalid Codex device.");
        options.Validate();
        _device = device; _options = options; _clock = clock ?? TimeProvider.System;
        _workspaces = new(options); _isolation = isolation ?? new UnverifiedCodexIsolationPolicy();
        _runner = runner ?? new CodexProcessRunner(options, _isolation);
        _queue = Channel.CreateBounded<Entry>(new BoundedChannelOptions(options.QueueCapacity)
        { SingleReader = true, FullMode = BoundedChannelFullMode.Wait });
    }

    public async Task<CodexAgentInfo> GetInfoAsync(CancellationToken token)
    {
        if (!await _probeGate.WaitAsync(0, token))
            return new(CodexProtocol.Version, _device, new(false, null, false, false, false, CodexErrorCode.Unavailable), []);
        try
        {
            if (_cachedInfo is null || _probeUntil <= _clock.GetUtcNow())
            {
                var availability = await _runner.ProbeAsync(token);
                // Capability claims do not bypass the effective production isolation gate.
                if (_isolation is UnverifiedCodexIsolationPolicy)
                    availability = availability with { LiveExecutionEnabled = false };
                _cachedInfo = new(CodexProtocol.Version, _device, availability, []);
                _probeUntil = _clock.GetUtcNow().AddSeconds(30);
            }
            var info = _cachedInfo with { Workspaces = _workspaces.List() };
            lock (_gate) if (_quarantined) info = info with
            { Availability = info.Availability with { LiveExecutionEnabled = false, Code = CodexErrorCode.TerminationUncertain } };
            return info;
        }
        finally { _probeGate.Release(); }
    }

    public async Task<CodexErrorCode> EnqueueAsync(CodexDispatch dispatch, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var validation = CodexRules.Validate(dispatch, _device, _clock.GetUtcNow());
        if (validation != CodexErrorCode.None) return validation;
        var workspace = _workspaces.Find(dispatch.Proposal.Request.WorkspaceId);
        token.ThrowIfCancellationRequested();
        Entry entry;
        lock (_gate)
        {
            if (_entries.TryGetValue(dispatch.Proposal.TaskId, out var existing))
                return existing.Dispatch == dispatch ? CodexErrorCode.DuplicateTask : CodexErrorCode.InvalidRequest;
            if (_entries.Count >= _options.RecordCapacity) return CodexErrorCode.CapacityExceeded;
            if (_quarantined) return CodexErrorCode.TerminationUncertain;
            entry = new(dispatch);
            if (workspace is null)
                entry.Update = entry.Update with { State = CodexTaskState.Failed, Code = CodexErrorCode.InvalidWorkspace };
            else if (!_queue.Writer.TryWrite(entry))
                return CodexErrorCode.CapacityExceeded;
            _entries.Add(dispatch.Proposal.TaskId, entry);
        }
        await PublishAsync(entry);
        entry.Ready.TrySetResult();
        return CodexErrorCode.None;
    }

    public async Task<CodexErrorCode> CancelAsync(CodexCancellation cancellation, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        Entry entry;
        lock (_gate)
        {
            if (cancellation.ProtocolVersion != CodexProtocol.Version || !_entries.TryGetValue(cancellation.TaskId, out entry!)
                || entry.Dispatch.ApprovalId != cancellation.ApprovalId) return CodexErrorCode.NotFound;
            if (CodexRules.IsTerminal(entry.Update.State)) return CodexErrorCode.AlreadyDecided;
            entry.Stop.Cancel();
            if (entry.Update.State == CodexTaskState.Queued)
                entry.Update = entry.Update with { State = CodexTaskState.Cancelled, Code = CodexErrorCode.Cancelled,
                    ReportedAtUtc = _clock.GetUtcNow() };
        }
        await PublishAsync(entry);
        return CodexErrorCode.None;
    }

    public IReadOnlyList<CodexTaskUpdate> Snapshots() { lock (_gate) return _entries.Values.Select(e => e.Update).ToArray(); }

    public async Task RunAsync(Func<CodexTaskUpdate, CancellationToken, Task> report, CancellationToken token)
    {
        if (Interlocked.Exchange(ref _started, 1) != 0) throw new InvalidOperationException("Codex runtime can run only once.");
        _report = report;
        try
        {
            while (await _queue.Reader.WaitToReadAsync(token))
                while (_queue.Reader.TryRead(out var entry)) await ExecuteAsync(entry, token);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        finally
        {
            Entry[] pending;
            lock (_gate)
            {
                _quarantined = true;
                pending = _entries.Values.Where(e => !CodexRules.IsTerminal(e.Update.State)).ToArray();
            }
            foreach (var entry in pending)
            {
                lock (_gate) entry.Update = entry.Update with { State = CodexTaskState.Cancelled,
                    Code = CodexErrorCode.Cancelled, ReportedAtUtc = _clock.GetUtcNow() };
                await PublishAsync(entry);
            }
        }
    }

    private async Task ExecuteAsync(Entry entry, CancellationToken stopping)
    {
        await entry.Ready.Task.WaitAsync(stopping);
        bool quarantined;
        lock (_gate)
        {
            if (CodexRules.IsTerminal(entry.Update.State)) return;
            quarantined = _quarantined;
        }
        if (quarantined) { await FinishAsync(entry, new(CodexTaskState.Failed, CodexErrorCode.TerminationUncertain)); return; }
        var workspace = _workspaces.Find(entry.Dispatch.Proposal.Request.WorkspaceId);
        var validation = CodexRules.Validate(entry.Dispatch, _device, _clock.GetUtcNow());
        var gate = workspace is null ? CodexErrorCode.InvalidWorkspace : _isolation.Check(workspace);
        if (validation != CodexErrorCode.None || gate != CodexErrorCode.None)
        {
            await FinishAsync(entry, new(validation == CodexErrorCode.Expired ? CodexTaskState.TimedOut : CodexTaskState.Failed,
                validation != CodexErrorCode.None ? validation : gate));
            return;
        }
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(stopping, entry.Stop.Token);
        var remaining = entry.Dispatch.Proposal.ExpiresAtUtc - _clock.GetUtcNow();
        if (remaining <= TimeSpan.Zero)
        {
            await FinishAsync(entry, new(CodexTaskState.TimedOut, CodexErrorCode.Expired));
            return;
        }
        var duration = TimeSpan.FromSeconds(entry.Dispatch.Proposal.Request.TimeoutSeconds);
        deadline.CancelAfter(remaining < duration ? remaining : duration);
        lock (_gate)
        {
            if (entry.Stop.IsCancellationRequested || stopping.IsCancellationRequested)
            {
                entry.Update = entry.Update with { State = CodexTaskState.Cancelled, Code = CodexErrorCode.Cancelled };
                return;
            }
            entry.Update = entry.Update with { State = CodexTaskState.Running, ReportedAtUtc = _clock.GetUtcNow() };
        }
        await PublishAsync(entry);
        CodexRunResult result;
        Task<CodexRunResult>? running = null;
        try
        {
            running = _runner.ReviewAsync(entry.Dispatch, workspace!, deadline.Token);
            result = await running.WaitAsync(deadline.Token);
            if (result.State == CodexTaskState.Cancelled && !stopping.IsCancellationRequested && !entry.Stop.IsCancellationRequested)
                result = result with { State = CodexTaskState.TimedOut, Code = CodexErrorCode.TimedOut };
            if (!ValidResult(result)) result = new(CodexTaskState.Uncertain, CodexErrorCode.MalformedOutput);
        }
        catch (OperationCanceledException)
        {
            using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            try
            {
                result = running is null ? new(CodexTaskState.Cancelled, CodexErrorCode.Cancelled) : await running.WaitAsync(cleanup.Token);
                if (!ValidResult(result)) result = new(CodexTaskState.Uncertain, CodexErrorCode.TerminationUncertain);
                if (result.State == CodexTaskState.Cancelled && !stopping.IsCancellationRequested && !entry.Stop.IsCancellationRequested)
                    result = result with { State = CodexTaskState.TimedOut, Code = CodexErrorCode.TimedOut };
            }
            catch (Exception) { result = new(CodexTaskState.Uncertain, CodexErrorCode.TerminationUncertain); }
        }
        catch (Exception) { result = new(CodexTaskState.Uncertain, CodexErrorCode.ProcessStartFailed); }
        await FinishAsync(entry, result);
    }

    private static bool ValidResult(CodexRunResult result) => Enum.IsDefined(result.Code)
        && result.State is CodexTaskState.Succeeded or CodexTaskState.Failed or CodexTaskState.Cancelled or CodexTaskState.TimedOut or CodexTaskState.Uncertain
        && (result.State == CodexTaskState.Succeeded
            ? result.Code == CodexErrorCode.None && result.Result is { ExitCode: 0, FindingCount: >= 0 and <= 1000, EventCount: > 0 and <= 128 }
            : result.Result is null && result.Code != CodexErrorCode.None);

    private async Task FinishAsync(Entry entry, CodexRunResult result)
    {
        lock (_gate)
        {
            if (result.State == CodexTaskState.Uncertain) _quarantined = true;
            entry.Update = new(CodexProtocol.Version, entry.Dispatch.Proposal.TaskId, entry.Dispatch.ApprovalId,
                result.State, result.Code, result.Result, _clock.GetUtcNow());
        }
        await PublishAsync(entry);
    }

    private async Task PublishAsync(Entry entry)
    {
        CodexTaskUpdate update;
        lock (_gate) update = entry.Update;
        if (_report is null) return;
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        try { await _report(update, deadline.Token).WaitAsync(deadline.Token); }
        catch (Exception) { /* Cache retained for state-only reconnect reconciliation. No retry of execution. */ }
    }
}
