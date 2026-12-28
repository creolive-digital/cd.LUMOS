using Lumos.Contracts;

namespace Lumos.Brain;

/// <summary>Owner-isolated text conversations with explicitly opted-in authorized read-only tools.</summary>
public interface IConversationService
{
    /// <summary>Creates a bounded empty session without calling Gemini.</summary>
    /// <param name="ownerId">Authenticated server-derived identity.</param>
    /// <returns>Safe creation/capacity outcome.</returns>
    ConversationOutcome Create(string ownerId);
    /// <summary>Lists only active metadata for one authenticated identity.</summary>
    /// <param name="ownerId">Authenticated identity.</param>
    /// <returns>Bounded session summaries.</returns>
    IReadOnlyList<ConversationSummary> List(string ownerId);
    /// <summary>Retrieves authorized visible history with bounded gate waiting.</summary>
    /// <param name="ownerId">Authenticated identity.</param>
    /// <param name="conversationId">Session UUID.</param>
    /// <param name="cancellationToken">Request cancellation.</param>
    /// <returns>Typed snapshot or safe error/cancellation outcome.</returns>
    Task<ConversationOutcome> GetAsync(string ownerId, Guid conversationId, CancellationToken cancellationToken);
    /// <summary>Submits explicit user text and commits a complete turn only after successful visible generation.</summary>
    /// <param name="ownerId">Authenticated identity, never client body input.</param>
    /// <param name="conversationId">Session UUID.</param>
    /// <param name="request">Bounded text/output and explicit availability-failover permission.</param>
    /// <param name="cancellationToken">Cancels waiting/generation and prevents a later commit.</param>
    /// <returns>Bounded successful history or sanitized failure; no partial turn on failure.</returns>
    Task<ConversationOutcome> SendAsync(string ownerId, Guid conversationId, ConversationMessageRequest request, CancellationToken cancellationToken);
    /// <summary>Uses a server-derived caller; only an authenticated Owner may opt into tools.</summary>
    /// <param name="caller">Trusted authentication context, never body input.</param>
    /// <param name="conversationId">Store-authorized session ID.</param>
    /// <param name="request">Bounded text and explicit tool opt-in.</param>
    /// <param name="cancellationToken">Request cancellation.</param>
    /// <returns>Visible outcome and authoritative sanitized tool evidence.</returns>
    Task<ConversationOutcome> SendAuthorizedAsync(ConversationCaller caller, Guid conversationId, ConversationMessageRequest request, CancellationToken cancellationToken);
    /// <summary>Deletes one authorized session, synchronized with active turns.</summary>
    /// <param name="ownerId">Authenticated identity.</param>
    /// <param name="conversationId">Session UUID.</param>
    /// <param name="cancellationToken">Cancels waiting.</param>
    /// <returns>Safe deletion/not-found/cancellation outcome.</returns>
    Task<ConversationOutcome> DeleteAsync(string ownerId, Guid conversationId, CancellationToken cancellationToken);
}

/// <summary>Composes session storage, structured context and a shared long-lived provider manager.</summary>
public sealed class ConversationService : IConversationService
{
    private readonly IConversationStore _store;
    private readonly ProviderManager? _providers;
    private readonly ConversationOptions _options;
    private readonly PromptContextBuilder _context;
    private readonly TimeProvider _clock;
    private FunctionCallOrchestrator? _functions;
    private Func<string, CancellationToken, Task<string?>>? _memoryContext;

    /// <summary>Composition-root-only one-time wiring before listening; no I/O or remote reconfiguration.</summary>
    /// <param name="orchestrator">Trusted singleton function orchestration dependencies.</param>
    /// <exception cref="InvalidOperationException">Already configured.</exception>
    public void ConfigureTools(FunctionCallOrchestrator orchestrator)
    {
        ArgumentNullException.ThrowIfNull(orchestrator);
        if (Interlocked.CompareExchange(ref _functions, orchestrator, null) is not null)
            throw new InvalidOperationException("Tool orchestration is already configured.");
    }

    /// <summary>Composition-root-only one-time wiring; enables memory context injection into conversation turns.</summary>
    /// <param name="factory">Delegate that returns a sanitized memory context string for a given query, or null.</param>
    public void ConfigureMemory(Func<string, CancellationToken, Task<string?>> factory) =>
        _memoryContext = factory ?? throw new ArgumentNullException(nameof(factory));

    /// <summary>Captures dependencies without reading keys or generating text.</summary>
    /// <param name="store">Thread-safe owner-isolated store.</param>
    /// <param name="providers">Shared manager; null disables generation while session/SignalR operations remain available.</param>
    /// <param name="options">Validated immutable limits.</param>
    /// <param name="context">Configured structured context builder.</param>
    /// <param name="clock">UTC source used for message timestamps.</param>
    public ConversationService(IConversationStore store, ProviderManager? providers, ConversationOptions options,
        PromptContextBuilder context, TimeProvider? clock = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _providers = providers;
        _options = options;
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _clock = clock ?? TimeProvider.System;
    }

    /// <inheritdoc />
    public ConversationOutcome Create(string ownerId) => _store.Create(ownerId);
    /// <inheritdoc />
    public IReadOnlyList<ConversationSummary> List(string ownerId) => _store.List(ownerId);
    /// <inheritdoc />
    public Task<ConversationOutcome> GetAsync(string ownerId, Guid conversationId, CancellationToken cancellationToken) =>
        BoundedAsync(ct => _store.ReadAsync(ownerId, conversationId, ct), cancellationToken);
    /// <inheritdoc />
    public Task<ConversationOutcome> DeleteAsync(string ownerId, Guid conversationId, CancellationToken cancellationToken) =>
        BoundedAsync(ct => _store.DeleteAsync(ownerId, conversationId, ct), cancellationToken);

    /// <inheritdoc />
    public Task<ConversationOutcome> SendAsync(string ownerId, Guid conversationId, ConversationMessageRequest request, CancellationToken cancellationToken)
        => SendCoreAsync(new(ownerId, false), conversationId, request, cancellationToken);

    /// <inheritdoc />
    public Task<ConversationOutcome> SendAuthorizedAsync(ConversationCaller caller, Guid conversationId, ConversationMessageRequest request, CancellationToken cancellationToken)
        => SendCoreAsync(caller, conversationId, request, cancellationToken);

    private async Task<ConversationOutcome> SendCoreAsync(ConversationCaller caller, Guid conversationId, ConversationMessageRequest request, CancellationToken cancellationToken)
    {
        if (request is null || string.IsNullOrWhiteSpace(request.Text) || request.Text.Length > _options.MaxMessageCharacters
            || request.MaxOutputTokens is < 1 or > 1024 || request.Text.Contains('\0'))
            return new(ConversationStatus.InvalidRequest);
        if (request.EnableCodexTools && !request.EnableTools) return new(ConversationStatus.InvalidRequest);
        if (caller is null || request.EnableTools && !caller.IsAuthenticatedOwner) return new(ConversationStatus.Forbidden);
        var toolContext = request.EnableTools ? _functions?.CreateContext(caller, conversationId, request.EnableCodexTools) : null;
        var result = await BoundedAsync(ct => _store.UpdateAsync(caller.OwnerId, conversationId,
            (session, token) => GenerateTurnAsync(session, request, toolContext, token), ct), cancellationToken);
        return toolContext is null ? result : result with { Executions = _functions!.ReadEvidence(toolContext) };
    }

    private async Task<ConversationOutcome> GenerateTurnAsync(ConversationSession session, ConversationMessageRequest request,
        ToolExecutionContext? toolContext, CancellationToken token)
    {
        if (_providers is null) return new(ConversationStatus.ProviderUnavailable);
        var userTime = _clock.GetUtcNow();
        var context = request.EnableTools ? _context.BuildWithTools(session.Messages, request.Text) : _context.Build(session.Messages, request.Text);
        if (_memoryContext is not null)
        {
            var memCtx = await _memoryContext(request.Text, token);
            if (memCtx is not null)
            {
                const int SystemInstructionMax = 8192;
                var combined = context.SystemInstruction + "\n" + memCtx;
                if (combined.Length <= SystemInstructionMax)
                    context = context with { SystemInstruction = combined };
            }
        }
        var generationRequest = new GenerationRequest(request.Text, request.MaxOutputTokens, request.AuthorizeTransientFailover) { Context = context };
        GenerationResult result;
        IReadOnlyList<ToolExecutionMetadata> executions = [];
        var rounds = 1;
        if (request.EnableTools)
        {
            if (_functions is null || toolContext is null) return new(ConversationStatus.ProviderUnavailable);
            var orchestration = await _functions.RunAsync(generationRequest, toolContext, token);
            result = orchestration.Generation;
            executions = orchestration.Executions;
            rounds = orchestration.ModelRounds;
        }
        else result = await _providers.GenerateAsync(generationRequest, token);
        token.ThrowIfCancellationRequested();
        var metadata = result with { Text = "", FunctionTurn = null };
        if (result.Status != GenerationStatus.Succeeded)
            return new(executions.Any(e => e.Code == ToolResultCode.Unauthorized) ? ConversationStatus.Forbidden
                : result.Status == GenerationStatus.DeadlineExceeded ? ConversationStatus.DeadlineExceeded
                : result.Status == GenerationStatus.Cancelled ? ConversationStatus.Cancelled : ConversationStatus.ProviderFailed, Generation: metadata)
                { Executions = executions, ModelRounds = rounds };
        if (string.IsNullOrWhiteSpace(result.Text) || result.Text.Length > _options.MaxAssistantCharacters || result.Text.Contains('\0'))
            return new(ConversationStatus.ProviderFailed, Generation: metadata with { Status = GenerationStatus.InvalidResponse })
                { Executions = executions, ModelRounds = rounds };
        var messages = session.Messages.Concat(new[]
        {
            new ConversationMessage(Guid.NewGuid(), ConversationRole.User, request.Text, userTime),
            new ConversationMessage(Guid.NewGuid(), ConversationRole.Assistant, result.Text, _clock.GetUtcNow())
                { Executions = Array.AsReadOnly(executions.ToArray()) }
        }).TakeLast(_options.MaxHistoryMessages).ToArray();
        return new(ConversationStatus.Succeeded, session with { Messages = Array.AsReadOnly(messages) }, metadata)
            { Executions = executions, ModelRounds = rounds };
    }

    private async Task<ConversationOutcome> BoundedAsync(Func<CancellationToken, Task<ConversationOutcome>> action, CancellationToken caller)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(caller);
        deadline.CancelAfter(_options.RequestTimeoutMilliseconds);
        try { return await action(deadline.Token); }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested)
        { return new(caller.IsCancellationRequested ? ConversationStatus.Cancelled : ConversationStatus.DeadlineExceeded); }
        catch (Exception) { return new(ConversationStatus.ProviderFailed); }
    }
}
