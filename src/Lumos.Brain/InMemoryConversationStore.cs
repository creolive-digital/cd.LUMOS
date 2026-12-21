using Lumos.Contracts;

namespace Lumos.Brain;

/// <summary>Owner-isolated bounded storage; update callbacks execute under one session's async gate.</summary>
public interface IConversationStore
{
    /// <summary>Creates a unique empty session or reports invalid owner/capacity; no model call.</summary>
    /// <param name="ownerId">Trusted authenticated identity, never a display name.</param>
    /// <returns>Created session or safe outcome.</returns>
    ConversationOutcome Create(string ownerId);
    /// <summary>Lists only the authenticated owner's active metadata; purges idle expired entries.</summary>
    /// <param name="ownerId">Trusted identity.</param>
    /// <returns>Bounded metadata list; invalid owner returns empty.</returns>
    IReadOnlyList<ConversationSummary> List(string ownerId);
    /// <summary>Reads a synchronized immutable snapshot; foreign/expired/unknown IDs are indistinguishable.</summary>
    /// <param name="ownerId">Trusted identity.</param>
    /// <param name="conversationId">Nonempty UUID.</param>
    /// <param name="cancellationToken">Cancels gate wait.</param>
    /// <returns>Safe outcome; cancellation propagates before commit.</returns>
    Task<ConversationOutcome> ReadAsync(string ownerId, Guid conversationId, CancellationToken cancellationToken);
    /// <summary>Deletes one authorized session after earlier session operations finish.</summary>
    /// <param name="ownerId">Trusted identity.</param>
    /// <param name="conversationId">Nonempty UUID.</param>
    /// <param name="cancellationToken">Cancels gate wait.</param>
    /// <returns>Safe outcome; deletion has no model/network side effect.</returns>
    Task<ConversationOutcome> DeleteAsync(string ownerId, Guid conversationId, CancellationToken cancellationToken);
    /// <summary>Serializes a trusted update and atomically commits only a valid successful complete-turn snapshot.</summary>
    /// <param name="ownerId">Trusted identity.</param>
    /// <param name="conversationId">Nonempty UUID.</param>
    /// <param name="update">Trusted cancellable callback; no store lock held across I/O.</param>
    /// <param name="cancellationToken">Cancels gate/callback and prevents a later commit.</param>
    /// <returns>Safe callback outcome or validation/not-found/busy outcome; cancellation propagates.</returns>
    Task<ConversationOutcome> UpdateAsync(string ownerId, Guid conversationId,
        Func<ConversationSession, CancellationToken, Task<ConversationOutcome>> update, CancellationToken cancellationToken);
}

/// <summary>Volatile bounded sessions, absolute TTL and per-session bounded asynchronous serialization.</summary>
public sealed class InMemoryConversationStore : IConversationStore
{
    private sealed class Entry(string owner, ConversationSession session)
    {
        internal readonly string Owner = owner;
        internal readonly SemaphoreSlim Gate = new(1, 1);
        internal ConversationSession Session = session;
        internal int Users;
    }

    private readonly object _gate = new();
    private readonly Dictionary<Guid, Entry> _sessions = [];
    private readonly ConversationOptions _options;
    private readonly TimeProvider _clock;

    /// <summary>Captures validated limits and clock; performs no credential or filesystem access.</summary>
    /// <param name="options">Nonsecret immutable resource policies.</param>
    /// <param name="clock">UTC clock; tests inject manual time.</param>
    public InMemoryConversationStore(ConversationOptions options, TimeProvider? clock = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();
        _options = options;
        _clock = clock ?? TimeProvider.System;
    }

    /// <inheritdoc />
    public ConversationOutcome Create(string ownerId)
    {
        if (!SafeOwner(ownerId)) return new(ConversationStatus.InvalidRequest);
        lock (_gate)
        {
            PurgeExpired();
            if (_sessions.Count >= _options.MaxSessions) return new(ConversationStatus.CapacityExceeded);
            var now = _clock.GetUtcNow();
            var session = new ConversationSession(Guid.NewGuid(), now, now.AddMinutes(_options.SessionLifetimeMinutes), Array.AsReadOnly(Array.Empty<ConversationMessage>()));
            _sessions.Add(session.ConversationId, new(ownerId, session));
            return new(ConversationStatus.Succeeded, session);
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<ConversationSummary> List(string ownerId)
    {
        if (!SafeOwner(ownerId)) return [];
        lock (_gate)
        {
            PurgeExpired();
            return _sessions.Values.Where(e => e.Owner == ownerId && e.Session.ExpiresAtUtc > _clock.GetUtcNow())
                .Select(e => new ConversationSummary(e.Session.ConversationId, e.Session.CreatedAtUtc, e.Session.ExpiresAtUtc, e.Session.Messages.Count))
                .OrderBy(s => s.CreatedAtUtc).ThenBy(s => s.ConversationId).ToArray();
        }
    }

    /// <inheritdoc />
    public Task<ConversationOutcome> ReadAsync(string ownerId, Guid conversationId, CancellationToken cancellationToken) =>
        ProcessAsync(ownerId, conversationId, null, false, cancellationToken);

    /// <inheritdoc />
    public Task<ConversationOutcome> DeleteAsync(string ownerId, Guid conversationId, CancellationToken cancellationToken) =>
        ProcessAsync(ownerId, conversationId, null, true, cancellationToken);

    /// <inheritdoc />
    public Task<ConversationOutcome> UpdateAsync(string ownerId, Guid conversationId,
        Func<ConversationSession, CancellationToken, Task<ConversationOutcome>> update, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(update);
        return ProcessAsync(ownerId, conversationId, update, false, cancellationToken);
    }

    private async Task<ConversationOutcome> ProcessAsync(string owner, Guid id,
        Func<ConversationSession, CancellationToken, Task<ConversationOutcome>>? update, bool delete, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!SafeOwner(owner) || id == Guid.Empty) return new(ConversationStatus.InvalidRequest);
        Entry entry;
        lock (_gate)
        {
            PurgeExpired();
            if (!_sessions.TryGetValue(id, out entry!) || entry.Owner != owner || entry.Session.ExpiresAtUtc <= _clock.GetUtcNow())
                return new(ConversationStatus.NotFound);
            if (entry.Users >= _options.MaxPendingPerSession) return new(ConversationStatus.Busy);
            entry.Users++;
        }
        var acquired = false;
        try
        {
            await entry.Gate.WaitAsync(token);
            acquired = true;
            lock (_gate)
            {
                if (!IsCurrent(id, entry)) return new(ConversationStatus.NotFound);
                token.ThrowIfCancellationRequested();
                if (delete) { _sessions.Remove(id); return new(ConversationStatus.Succeeded); }
                if (update is null) return new(ConversationStatus.Succeeded, entry.Session);
            }
            var result = await update(entry.Session, token).WaitAsync(token);
            token.ThrowIfCancellationRequested();
            if (result.Status != ConversationStatus.Succeeded) return result with { Session = null };
            var proposed = result.Session;
            lock (_gate)
            {
                if (!IsCurrent(id, entry)) return new(ConversationStatus.NotFound);
                token.ThrowIfCancellationRequested();
                if (!ValidUpdate(entry.Session, proposed)) return new(ConversationStatus.InvalidRequest);
                entry.Session = proposed! with { Messages = Array.AsReadOnly(proposed!.Messages
                    .Select(m => m with { Executions = Array.AsReadOnly(m.Executions.ToArray()) }).ToArray()) };
                return result with { Session = entry.Session };
            }
        }
        finally
        {
            if (acquired) entry.Gate.Release();
            lock (_gate) { entry.Users--; PurgeExpired(); }
        }
    }

    private bool IsCurrent(Guid id, Entry entry) => _sessions.TryGetValue(id, out var current)
        && ReferenceEquals(current, entry) && entry.Session.ExpiresAtUtc > _clock.GetUtcNow();

    private void PurgeExpired()
    {
        // In-use expired entries retain their capacity slot: expiry cannot admit unbounded orphan work.
        foreach (var id in _sessions.Where(p => p.Value.Users == 0 && p.Value.Session.ExpiresAtUtc <= _clock.GetUtcNow()).Select(p => p.Key).ToArray())
            _sessions.Remove(id);
    }

    private bool ValidUpdate(ConversationSession old, ConversationSession? updated)
    {
        if (updated is null || updated.ConversationId != old.ConversationId || updated.CreatedAtUtc != old.CreatedAtUtc
            || updated.ExpiresAtUtc != old.ExpiresAtUtc || updated.Messages is null
            || updated.Messages.Count > _options.MaxHistoryMessages || updated.Messages.Count % 2 != 0) return false;
        var ids = new HashSet<Guid>();
        for (var i = 0; i < updated.Messages.Count; i++)
        {
            var message = updated.Messages[i];
            if (message is null || message.MessageId == Guid.Empty || !ids.Add(message.MessageId)
                || message.Role != (i % 2 == 0 ? ConversationRole.User : ConversationRole.Assistant)
                || string.IsNullOrWhiteSpace(message.Content) || message.Content.Length > (i % 2 == 0 ? _options.MaxMessageCharacters : _options.MaxAssistantCharacters)
                || message.CreatedAtUtc.Offset != TimeSpan.Zero || message.CreatedAtUtc < old.CreatedAtUtc
                || message.CreatedAtUtc > _clock.GetUtcNow() || message.Executions is null
                || message.Executions.Count > 4 || i % 2 == 0 && message.Executions.Count != 0
                || message.Executions.Any(e => e is null || e.OperationId == Guid.Empty || e.InvocationId == Guid.Empty
                    || e.ToolName is not null && !ToolRegistry.KnownName(e.ToolName)
                    || e.TargetDeviceId is not null && !ProtocolRules.IsDeviceId(e.TargetDeviceId)
                    || !Enum.IsDefined(e.Status) || !Enum.IsDefined(e.Code) || e.ElapsedMilliseconds < 0)) return false;
        }
        return true;
    }

    private static bool SafeOwner(string? owner) => owner is { Length: > 0 and <= 128 }
        && owner.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.');
}
