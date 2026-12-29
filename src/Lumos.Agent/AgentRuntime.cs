using System.Threading.Channels;
using Lumos.Contracts;
using Lumos.Windows.Capabilities;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Lumos.Agent;

/// <summary>Outbound, cancellable SignalR lifecycle with cached-result replay.</summary>
internal sealed class AgentRuntime
{
    private readonly AgentSettings _settings;
    private readonly ILogger<AgentRuntime> _logger;
    private readonly Channel<bool> _restart = Channel.CreateBounded<bool>(1);
    private readonly TimeProvider _clock;
    private readonly HubConnection _connection;
    private CancellationToken _stopping;
    private int _started;
    private readonly ICodexRuntime _codex;
    private readonly CapabilityDispatcher? _capabilityDispatcher;
    internal PingExecutor Executor { get; }
    internal event Action<AgentConnectionInfo>? Registered;

    internal AgentRuntime(AgentSettings settings, ILogger<AgentRuntime> logger, TimeProvider? clock = null, ICodexRuntime? codex = null, ICapabilityExecutor? capabilityExecutor = null)
    {
        _settings = settings;
        _logger = logger;
        _clock = clock ?? TimeProvider.System;
        _codex = codex ?? new CodexRuntimeManager(settings.DeviceId, new(), clock: _clock);
        Executor = new(settings.DeviceId);

        if (capabilityExecutor is not null)
            _capabilityDispatcher = new CapabilityDispatcher(settings.DeviceId, capabilityExecutor,
                logger as ILogger<CapabilityDispatcher> ?? Microsoft.Extensions.Logging.Abstractions.NullLogger<CapabilityDispatcher>.Instance);

        _connection = new HubConnectionBuilder()
            .WithUrl(new Uri(settings.CloudAddress, "/agentHub"), options =>
            {
                options.Headers["Authorization"] = "Bearer " + settings.Token;
                options.Transports = HttpTransportType.WebSockets;
                options.HttpMessageHandlerFactory = handler =>
                {
                    if (handler is HttpClientHandler client)
                    {
                        client.AllowAutoRedirect = false;
                        // For HTTPS remote connections, use system certificate trust store.
                        // Certificate validation bypass is never permitted.
                        // No ServerCertificateCustomValidationCallback is set — default validation applies.
                    }
                    return handler;
                };
            })
            // Bounded reconnect backoff: 0s, 2s, 5s, 10s, 30s, then cap at 60s.
            // Prevents unbounded reconnect storms while ensuring timely recovery.
            .WithAutomaticReconnect(new AgentReconnectPolicy())
            .Build();
        _connection.On<TaskRequest>("ReceiveTask", ReceiveAsync);
        _connection.On("GetCodexInfo", () => _codex.GetInfoAsync(_stopping));
        _connection.On<CodexDispatch>("ReceiveCodexTask", ReceiveCodexAsync);
        _connection.On<CodexCancellation>("CancelCodexTask", async request =>
            { await _codex.CancelAsync(request, _stopping); });
        // Capability request handler (Phase 05)
        if (_capabilityDispatcher is not null)
            _connection.On<CapabilityRequest>("ReceiveCapabilityRequest", ReceiveCapabilityAsync);
        _connection.Reconnected += async _ =>
        {
            try { await RegisterAsync(_stopping); }
            catch (Exception) when (!_stopping.IsCancellationRequested)
            {
                _logger.LogWarning("Agent registration unavailable");
                _restart.Writer.TryWrite(true);
            }
        };
        _connection.Closed += _ =>
        {
            _restart.Writer.TryWrite(true);
            return Task.CompletedTask;
        };
    }

    internal async Task RunAsync(CancellationToken cancellationToken)
    {
        if (Interlocked.Exchange(ref _started, 1) != 0) throw new InvalidOperationException("Agent runtime can run only once.");
        _stopping = cancellationToken;
        var codexWork = _codex.RunAsync(ReportCodexAsync, cancellationToken);
        var delay = TimeSpan.FromMilliseconds(250);
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                while (_restart.Reader.TryRead(out _)) { }
                try
                {
                    using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                    deadline.CancelAfter(TimeSpan.FromSeconds(5));
                    await _connection.StartAsync(deadline.Token);
                    await RegisterAsync(cancellationToken);
                    delay = TimeSpan.FromMilliseconds(250);
                    await _restart.Reader.ReadAsync(cancellationToken);
                }
                catch (Exception) when (!cancellationToken.IsCancellationRequested)
                {
                    // Do not log transport exceptions: they may include remote-supplied content.
                    _logger.LogWarning("Agent connection unavailable; retrying");
                }
                if (cancellationToken.IsCancellationRequested) break;
                using var stopDeadline = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                await _connection.StopAsync(stopDeadline.Token);
                await Task.Delay(delay, cancellationToken);
                delay = TimeSpan.FromMilliseconds(Math.Min(delay.TotalMilliseconds * 2, 5000));
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
        finally
        {
            try { await codexWork.WaitAsync(TimeSpan.FromSeconds(10)); }
            catch (Exception) { _logger.LogWarning("Agent Codex shutdown unconfirmed"); }
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            try { await _connection.StopAsync(deadline.Token); }
            finally { await _connection.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5)); }
            _logger.LogInformation("Agent stopped");
        }
    }

    private async Task RegisterAsync(CancellationToken cancellationToken)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(5));
        var info = await _connection.InvokeAsync<AgentConnectionInfo>("GetConnectionInfo", deadline.Token);
        if (info.DeviceId != _settings.DeviceId || info.ProtocolVersion != Protocol.Version)
            throw new InvalidOperationException("Agent registration rejected.");
        _logger.LogInformation("Agent registered");
        Registered?.Invoke(info);
        // Report capability descriptors so Cloud can expose them to the browser owner.
        if (_capabilityDispatcher is not null)
        {
            var descriptors = _capabilityDispatcher.GetDescriptors();
            await _connection.InvokeAsync("RegisterCapabilities", descriptors, deadline.Token);
        }
        // Reconcile cached results only. Reconnect never calls the tool again.
        foreach (var result in Executor.Results(_clock.GetUtcNow()))
            await ReportAsync(result, deadline.Token);
        foreach (var update in _codex.Snapshots())
            await ReportCodexAsync(update, deadline.Token);
    }

    private async Task ReceiveAsync(TaskRequest request)
    {
        try
        {
            var validation = ProtocolRules.Validate(request, _clock.GetUtcNow());
            if (validation != ProtocolErrorCode.None || request.TargetDeviceId != _settings.DeviceId)
            {
                _logger.LogWarning("Agent rejected invalid task");
                return;
            }
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(_stopping);
            deadline.CancelAfter(TimeSpan.FromSeconds(5));
            var code = await _connection.InvokeAsync<ProtocolErrorCode>("Acknowledge", request.TaskId, deadline.Token);
            if (code != ProtocolErrorCode.None)
            {
                _logger.LogWarning("Task {TaskId} acknowledgment rejected with {Code}", request.TaskId, code);
                return;
            }
            var result = Executor.Execute(request, _clock.GetUtcNow());
            await ReportAsync(result, deadline.Token);
        }
        catch (Exception)
        {
            _logger.LogWarning("Agent task reporting unavailable");
        }
    }

    private async Task ReportAsync(TaskResult result, CancellationToken cancellationToken)
    {
        var code = await _connection.InvokeAsync<ProtocolErrorCode>("ReportResult", result, cancellationToken);
        _logger.LogInformation("Task {TaskId} report response {Code}", result.TaskId, code);
    }

    private async Task ReceiveCodexAsync(CodexDispatch dispatch)
    {
        try
        {
            var code = await _codex.EnqueueAsync(dispatch, _stopping);
            if (code is CodexErrorCode.CapacityExceeded or CodexErrorCode.TerminationUncertain)
                await ReportCodexAsync(new(CodexProtocol.Version, dispatch.Proposal.TaskId, dispatch.ApprovalId,
                    CodexTaskState.Failed, code, null, _clock.GetUtcNow()), _stopping);
        }
        catch (Exception) { _logger.LogWarning("Agent Codex delivery unavailable"); }
    }

    private async Task ReportCodexAsync(CodexTaskUpdate update, CancellationToken cancellationToken)
    {
        var code = await _connection.InvokeAsync<CodexErrorCode>("ReportCodexUpdate", update, cancellationToken);
        _logger.LogInformation("Codex task {TaskId} report response {Code}", update.TaskId, code);
    }

    private async Task ReceiveCapabilityAsync(CapabilityRequest request)
    {
        if (_capabilityDispatcher is null) return;
        try
        {
            var result = await _capabilityDispatcher.DispatchAsync(request, _stopping);
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(_stopping);
            deadline.CancelAfter(TimeSpan.FromSeconds(10));
            await _connection.InvokeAsync("ReportCapabilityResult", result, deadline.Token);
        }
        catch (Exception) { _logger.LogWarning("Capability result reporting unavailable"); }
    }
}
