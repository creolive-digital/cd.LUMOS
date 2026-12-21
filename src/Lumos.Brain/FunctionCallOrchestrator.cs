using Lumos.Contracts;

namespace Lumos.Brain;

/// <summary>Sanitized orchestration outcome; provider protocol turns remain internal.</summary>
/// <param name="Generation">Final safe model result, not tool-success proof.</param>
/// <param name="Executions">Application-owned actual execution evidence.</param>
/// <param name="ModelRounds">Number of logical model requests, excluding internal availability retries.</param>
public sealed record ToolOrchestrationResult(GenerationResult Generation, IReadOnlyList<ToolExecutionMetadata> Executions, int ModelRounds);

/// <summary>Bounded sequential function-call loop; does not parse prose or retry tool execution.</summary>
public sealed class FunctionCallOrchestrator
{
    private readonly ProviderManager? _providers;
    private readonly IToolRegistry _registry;
    private readonly IToolAuthorizationPolicy _policy;
    private readonly ToolExecutionCoordinator _tools;
    private readonly ToolOptions _options;
    private readonly TimeProvider _clock;

    /// <summary>Captures singleton provider state and trusted tool dependencies without I/O.</summary>
    /// <param name="providers">Shared manager, null if optional setup unavailable.</param>
    /// <param name="registry">Explicit registrations.</param>
    /// <param name="policy">Independent owner policy.</param>
    /// <param name="tools">Request-scoped execution coordinator factory.</param>
    /// <param name="options">Bounded rounds/executions/deadline.</param>
    /// <param name="clock">UTC source.</param>
    public FunctionCallOrchestrator(ProviderManager? providers, IToolRegistry registry, IToolAuthorizationPolicy policy,
        ToolExecutionCoordinator tools, ToolOptions options, TimeProvider? clock = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();
        _providers = providers;
        _registry = registry ?? throw new ArgumentNullException(nameof(registry));
        _policy = policy ?? throw new ArgumentNullException(nameof(policy));
        _tools = tools ?? throw new ArgumentNullException(nameof(tools));
        _options = options;
        _clock = clock ?? TimeProvider.System;
    }

    /// <summary>Creates a server-owned logical context; no identity comes from model arguments.</summary>
    /// <param name="caller">Authenticated server caller.</param>
    /// <param name="conversationId">Authorized session ID.</param>
    /// <returns>Unique operation with bounded UTC expiry.</returns>
    public ToolExecutionContext CreateContext(ConversationCaller caller, Guid conversationId) => CreateContext(caller, conversationId, false);

    /// <summary>Creates trusted explicit Codex metadata/proposal opt-in, never execution approval.</summary>
    /// <param name="caller">Server-derived Owner identity.</param>
    /// <param name="conversationId">Store-authorized session.</param>
    /// <param name="allowCodexTools">Explicit message opt-in.</param>
    /// <returns>Bounded operation context.</returns>
    public ToolExecutionContext CreateContext(ConversationCaller caller, Guid conversationId, bool allowCodexTools) =>
        new(caller.OwnerId, caller.IsAuthenticatedOwner, conversationId, Guid.NewGuid(), _clock.GetUtcNow().AddMilliseconds(_options.OperationTimeoutMilliseconds))
        { AllowCodexTools = allowCodexTools };

    /// <summary>Reads safe latest evidence without contacting providers/devices.</summary>
    /// <param name="context">Trusted logical context.</param>
    /// <returns>Bounded sanitized execution records.</returns>
    public IReadOnlyList<ToolExecutionMetadata> ReadEvidence(ToolExecutionContext context) => _tools.ReadEvidence(context);

    /// <summary>Runs sequential model→validated tool→model rounds, preserving opaque parts only in ephemeral continuation.</summary>
    /// <param name="request">Bounded structured visible context.</param>
    /// <param name="context">Trusted owner/session/operation deadline.</param>
    /// <param name="cancellationToken">Caller/conversation cancellation.</param>
    /// <returns>Safe final status plus actual evidence, including failures after execution.</returns>
    public async Task<ToolOrchestrationResult> RunAsync(GenerationRequest request, ToolExecutionContext context, CancellationToken cancellationToken)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var remaining = context.ExpiresAtUtc - _clock.GetUtcNow();
        if (remaining <= TimeSpan.Zero) return Outcome(GenerationStatus.DeadlineExceeded, null, 0, 0, context);
        deadline.CancelAfter(remaining);
        if (_providers is null) return Outcome(GenerationStatus.MissingCredential, null, 0, 0, context);
        var declarations = _registry.Definitions.Where(d => _policy.IsAuthorized(context, d)).ToArray();
        if (declarations.Length == 0)
        {
            RecordRejected(context, null, ToolResultCode.Unauthorized);
            return Outcome(GenerationStatus.InvalidFunctionCall, null, 0, 0, context);
        }
        var operation = _tools.BeginOperation(context);
        var exchanges = new List<(ProviderFunctionTurn Turn, ToolExecutionResult Result)>();
        string? pinned = null;
        var attempts = 0;
        var rounds = 0;
        GenerationResult? last = null;
        try
        {
            for (var round = 1; round <= _options.MaxModelRounds; round++)
            {
                deadline.Token.ThrowIfCancellationRequested();
                var functions = new FunctionRequestContext(Array.AsReadOnly(declarations), Array.AsReadOnly(exchanges.ToArray()), pinned);
                if (!functions.IsValid) return Outcome(GenerationStatus.InvalidFunctionCall, pinned, attempts, rounds, context);
                var current = request with { Functions = functions, AuthorizeTransientFailover = pinned is null && request.AuthorizeTransientFailover };
                last = await _providers.GenerateAsync(current, deadline.Token);
                rounds++;
                attempts += last.Attempts;
                deadline.Token.ThrowIfCancellationRequested();
                if (last.Status != GenerationStatus.FunctionCallRequested)
                {
                    if (last.Status is GenerationStatus.InvalidFunctionCall or GenerationStatus.ParallelFunctionCalls)
                        RecordRejected(context, null, last.Status == GenerationStatus.ParallelFunctionCalls
                            ? ToolResultCode.ParallelCallsUnsupported : ToolResultCode.InvalidArguments);
                    return new(last with { Attempts = attempts, FunctionTurn = null }, ReadEvidence(context), rounds);
                }
                pinned ??= last.ProviderId;
                var turn = last.FunctionTurn;
                if (turn is null || pinned is null)
                    return Outcome(GenerationStatus.InvalidFunctionCall, pinned, attempts, rounds, context);
                // Never execute a call if no model round remains to consume its result.
                if (round == _options.MaxModelRounds)
                {
                    RecordRejected(context, turn.Name, ToolResultCode.ModelRoundLimit);
                    return Outcome(GenerationStatus.ToolLimitExceeded, pinned, attempts, rounds, context);
                }
                var result = await operation.InvokeAsync(turn.Name, turn.Arguments, turn.CallId, deadline.Token);
                if (result.Metadata.Status == ToolExecutionStatus.Rejected
                    && result.Metadata.Code is ToolResultCode.UnknownTool or ToolResultCode.Unauthorized
                        or ToolResultCode.TooManyCalls or ToolResultCode.DuplicateConflict or ToolResultCode.AuditUnavailable)
                    return Outcome(result.Metadata.Code == ToolResultCode.TooManyCalls ? GenerationStatus.ToolLimitExceeded
                        : GenerationStatus.InvalidFunctionCall, pinned, attempts, rounds, context);
                exchanges.Add((turn, result));
            }
        }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested)
        {
            return Outcome(cancellationToken.IsCancellationRequested ? GenerationStatus.Cancelled : GenerationStatus.DeadlineExceeded,
                pinned, attempts, rounds, context);
        }
        catch (Exception) { return Outcome(GenerationStatus.TransportFailure, pinned, attempts, rounds, context); }
        return Outcome(GenerationStatus.ToolLimitExceeded, pinned, attempts, rounds, context);
    }

    private ToolOrchestrationResult Outcome(GenerationStatus status, string? provider, int attempts, int rounds, ToolExecutionContext context) =>
        new(new(provider, status, "", new(), attempts), ReadEvidence(context), rounds);

    private void RecordRejected(ToolExecutionContext context, string? name, ToolResultCode code)
    {
        _tools.TryAudit(context, new(context.OperationId, Guid.NewGuid(), ToolRegistry.KnownName(name) ? name : null,
            null, null, ToolExecutionStatus.Rejected, code, 0));
    }
}
