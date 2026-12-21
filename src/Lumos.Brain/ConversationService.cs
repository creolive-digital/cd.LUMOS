namespace Lumos.Brain;

/// <summary>Owner-isolated text-only conversations; never dispatches tools or collects local PC data.</summary>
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
    {
        if (request is null || string.IsNullOrWhiteSpace(request.Text) || request.Text.Length > _options.MaxMessageCharacters
            || request.MaxOutputTokens is < 1 or > 1024 || request.Text.Contains('\0'))
            return Task.FromResult(new ConversationOutcome(ConversationStatus.InvalidRequest));
        return BoundedAsync(ct => _store.UpdateAsync(ownerId, conversationId,
            (session, token) => GenerateTurnAsync(session, request, token), ct), cancellationToken);
    }

    private async Task<ConversationOutcome> GenerateTurnAsync(ConversationSession session, ConversationMessageRequest request, CancellationToken token)
    {
        if (_providers is null) return new(ConversationStatus.ProviderUnavailable);
        var userTime = _clock.GetUtcNow();
        var context = _context.Build(session.Messages, request.Text);
        var result = await _providers.GenerateAsync(new(request.Text, request.MaxOutputTokens, request.AuthorizeTransientFailover)
        { Context = context }, token);
        token.ThrowIfCancellationRequested();
        var metadata = result with { Text = "" };
        if (result.Status != GenerationStatus.Succeeded)
            return new(result.Status == GenerationStatus.DeadlineExceeded ? ConversationStatus.DeadlineExceeded
                : result.Status == GenerationStatus.Cancelled ? ConversationStatus.Cancelled : ConversationStatus.ProviderFailed, Generation: metadata);
        if (string.IsNullOrWhiteSpace(result.Text) || result.Text.Length > _options.MaxAssistantCharacters || result.Text.Contains('\0'))
            return new(ConversationStatus.ProviderFailed, Generation: metadata with { Status = GenerationStatus.InvalidResponse });
        var messages = session.Messages.Concat(new[]
        {
            new ConversationMessage(Guid.NewGuid(), ConversationRole.User, request.Text, userTime),
            new ConversationMessage(Guid.NewGuid(), ConversationRole.Assistant, result.Text, _clock.GetUtcNow())
        }).TakeLast(_options.MaxHistoryMessages).ToArray();
        return new(ConversationStatus.Succeeded, session with { Messages = Array.AsReadOnly(messages) }, metadata);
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
