namespace Lumos.Brain;

/// <summary>Priority manager with explicitly authorized availability failover and no quota escape.</summary>
public sealed class ProviderManager
{
    private sealed class State(ProviderSettings settings)
    {
        internal readonly ProviderSettings Settings = settings;
        internal readonly UsageTracker Usage = new();
        internal readonly Queue<DateTimeOffset> Requests = new();
        internal ProviderHealth Health;
        internal CircuitState Circuit;
        internal DateTimeOffset? Cooldown;
        internal int Failures;
    }

    private readonly ProviderConfiguration _configuration;
    private readonly State[] _states;
    private readonly ProviderCredentialResolver _credentials;
    private readonly IProviderTransport _transport;
    private readonly IResilienceClock _clock;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private bool _policyHold;

    /// <summary>Validates/copies configuration without resolving credentials or calling a provider.</summary>
    /// <param name="configuration">Nonsecret policies and ordered providers.</param>
    /// <param name="credentials">Lazy provider-specific secret resolver.</param>
    /// <param name="transport">One-attempt adapter; tests supply a fake.</param>
    /// <param name="clock">Injectable clock/delay/jitter for deterministic tests.</param>
    public ProviderManager(ProviderConfiguration configuration, ProviderCredentialResolver credentials,
        IProviderTransport transport, IResilienceClock? clock = null)
    {
        configuration.Validate();
        _configuration = configuration with { Providers = configuration.Providers.ToArray() };
        _states = _configuration.Providers.OrderBy(p => p.Priority).Select(p => new State(p)).ToArray();
        _credentials = credentials ?? throw new ArgumentNullException(nameof(credentials));
        _transport = transport ?? throw new ArgumentNullException(nameof(transport));
        _clock = clock ?? new SystemResilienceClock();
    }

    /// <summary>Runs bounded one-shot text generation with conservative, explicitly authorized resilience.</summary>
    /// <param name="request">Bounded prompt/output and per-request availability failover permission.</param>
    /// <param name="cancellationToken">Caller cancellation; combined with whole-operation deadline.</param>
    /// <returns>Safe result; cancellation/deadline are explicit outcomes, never raw exceptions.</returns>
    public async Task<GenerationResult> GenerateAsync(GenerationRequest request, CancellationToken cancellationToken)
    {
        if (!GenerationRequestRules.TrySnapshot(request, out var validated))
            return Result(null, GenerationStatus.InvalidRequest, 0);
        request = validated;
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(_configuration.RequestTimeoutMilliseconds);
        var expires = _clock.UtcNow.AddMilliseconds(_configuration.RequestTimeoutMilliseconds);
        var acquired = false;
        var attempts = 0;
        string? selected = null;
        ProviderReply? lastReply = null;
        try
        {
            await _gate.WaitAsync(deadline.Token);
            acquired = true;
            if (_policyHold) return Result(null, GenerationStatus.PolicyHold, 0);
            foreach (var state in _states)
            {
                var pinned = request.Functions?.PinnedProviderId;
                if (pinned is not null && state.Settings.Id != pinned) continue;
                if (pinned is null && state != _states[0] && (!request.AuthorizeTransientFailover || !state.Settings.AllowTransientFailoverTarget)) continue;
                selected = state.Settings.Id;
                var lastStatus = GenerationStatus.CoolingDown;
                if (state.Cooldown > _clock.UtcNow)
                {
                    if (state.Health == ProviderHealth.Degraded && request.AuthorizeTransientFailover) continue;
                    return Result(selected, state.Health == ProviderHealth.RateLimited ? GenerationStatus.LocalRateLimited : GenerationStatus.CoolingDown, attempts);
                }
                if (state.Circuit == CircuitState.Open) state.Circuit = CircuitState.HalfOpen;
                for (var attempt = 1; attempt <= _configuration.MaxAttemptsPerProvider; attempt++)
                {
                    deadline.Token.ThrowIfCancellationRequested();
                    if (_clock.UtcNow >= expires) return Result(selected, GenerationStatus.DeadlineExceeded, attempts);
                    while (state.Requests.TryPeek(out var time) && time <= _clock.UtcNow.AddMinutes(-1)) state.Requests.Dequeue();
                    if (state.Requests.Count >= state.Settings.RequestsPerMinute)
                    {
                        state.Health = ProviderHealth.RateLimited;
                        state.Cooldown = state.Requests.Peek().AddMinutes(1);
                        return Result(selected, GenerationStatus.LocalRateLimited, attempts);
                    }
                    using var secret = await _credentials.ResolveAsync(selected, deadline.Token);
                    if (secret is null)
                    {
                        state.Health = ProviderHealth.CredentialUnavailable;
                        return Result(selected, GenerationStatus.MissingCredential, attempts);
                    }
                    state.Requests.Enqueue(_clock.UtcNow);
                    attempts++;
                    ProviderReply reply;
                    try { reply = await _transport.GenerateAsync(state.Settings, secret, request, deadline.Token).WaitAsync(deadline.Token); }
                    catch (OperationCanceledException) when (deadline.IsCancellationRequested)
                    {
                        state.Health = ProviderHealth.Degraded;
                        state.Usage.Record(state.Settings, new(GenerationStatus.TransportFailure, "", new()));
                        throw;
                    }
                    catch (Exception) { reply = new(GenerationStatus.TransportFailure, "", new()); }
                    state.Usage.Record(state.Settings, reply);
                    lastReply = reply;
                    lastStatus = reply.Status;
                    if (reply.Status is GenerationStatus.Succeeded or GenerationStatus.FunctionCallRequested)
                    {
                        state.Health = ProviderHealth.Healthy;
                        state.Circuit = CircuitState.Closed;
                        state.Cooldown = null;
                        state.Failures = 0;
                        return new(selected, reply.Status, reply.Text, reply.Usage, attempts) { FunctionTurn = reply.FunctionTurn };
                    }
                    if (reply.Status == GenerationStatus.UsageRestricted)
                    {
                        state.Health = ProviderHealth.Restricted;
                        state.Cooldown = AddSafely(_clock.UtcNow, reply.RetryAfter ?? TimeSpan.FromMinutes(1));
                        _policyHold = true;
                        return new(selected, reply.Status, "", reply.Usage, attempts);
                    }
                    if (reply.Status != GenerationStatus.ServiceUnavailable)
                    {
                        state.Health = reply.Status is GenerationStatus.MissingCredential or GenerationStatus.AuthenticationFailed
                            ? ProviderHealth.CredentialUnavailable : ProviderHealth.Degraded;
                        return new(selected, reply.Status, "", reply.Usage, attempts);
                    }
                    state.Health = ProviderHealth.Degraded;
                    state.Failures++;
                    var backoff = TimeSpan.FromMilliseconds(Math.Min(_configuration.MaxBackoffMilliseconds,
                        _configuration.BaseBackoffMilliseconds * Math.Pow(2, attempt - 1) * (1 + Math.Clamp(_clock.NextJitter(), 0, 1) * 0.25)));
                    var wait = reply.RetryAfter is { } retry && retry > backoff ? retry : backoff;
                    var opened = state.Circuit == CircuitState.HalfOpen || state.Failures >= _configuration.CircuitFailureThreshold;
                    if (opened)
                    {
                        state.Circuit = CircuitState.Open;
                        wait = wait > TimeSpan.FromMilliseconds(_configuration.CircuitOpenMilliseconds)
                            ? wait : TimeSpan.FromMilliseconds(_configuration.CircuitOpenMilliseconds);
                    }
                    state.Cooldown = AddSafely(_clock.UtcNow, wait);
                    if (opened || attempt == _configuration.MaxAttemptsPerProvider) break;
                    if (state.Cooldown >= expires) return Result(selected, GenerationStatus.DeadlineExceeded, attempts);
                    await _clock.DelayAsync(wait, deadline.Token);
                }
                if (!request.AuthorizeTransientFailover) return new(selected, lastStatus, "", lastReply?.Usage ?? new(), attempts);
            }
            return new(selected, attempts > 0 ? GenerationStatus.ServiceUnavailable : GenerationStatus.CoolingDown,
                "", lastReply?.Usage ?? new(), attempts);
        }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested)
        {
            return Result(selected, cancellationToken.IsCancellationRequested ? GenerationStatus.Cancelled : GenerationStatus.DeadlineExceeded, attempts);
        }
        finally { if (acquired) _gate.Release(); }
    }

    /// <summary>Returns synchronized safe health/usage snapshots; never resolves credentials.</summary>
    /// <param name="cancellationToken">Cancels waiting for the serialized state gate.</param>
    /// <returns>Provider snapshots in priority order.</returns>
    public async Task<IReadOnlyList<ProviderSnapshot>> GetSnapshotsAsync(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try { return _states.Select(s => new ProviderSnapshot(s.Settings.Id, s.Health, s.Circuit, s.Cooldown, s.Failures, s.Usage.Snapshot())).ToArray(); }
        finally { _gate.Release(); }
    }

    private static DateTimeOffset AddSafely(DateTimeOffset now, TimeSpan wait) =>
        wait.Ticks > DateTimeOffset.MaxValue.UtcTicks - now.UtcTicks ? DateTimeOffset.MaxValue : now.Add(wait);
    private static GenerationResult Result(string? id, GenerationStatus status, int attempts) => new(id, status, "", new(), attempts);
}
