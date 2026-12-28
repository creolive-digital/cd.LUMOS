using Lumos.Persistence.Entities;

namespace Lumos.Persistence.Repositories;

/// <summary>Persistent storage for L3 owner approval records.</summary>
public interface IActionApprovalRepository
{
    /// <summary>Returns the approval record by primary key, or null if not found.</summary>
    Task<ActionApproval?> GetAsync(Guid id, CancellationToken cancellationToken = default);
    /// <summary>Returns the approval record whose token hash matches, or null if not found.</summary>
    Task<ActionApproval?> GetByTokenHashAsync(string tokenHash, CancellationToken cancellationToken = default);
    /// <summary>Returns all Pending approvals that have not yet expired, ordered by request time.</summary>
    Task<IReadOnlyList<ActionApproval>> ListPendingAsync(CancellationToken cancellationToken = default);
    /// <summary>Returns the most recent approval records (any status), newest first, up to the given limit.</summary>
    Task<IReadOnlyList<ActionApproval>> ListRecentAsync(int limit = 50, CancellationToken cancellationToken = default);
    /// <summary>Persists a new approval record. Assigns a new ID if the record has an empty one.</summary>
    Task<ActionApproval> CreateAsync(ActionApproval approval, CancellationToken cancellationToken = default);
    /// <summary>Atomically transitions a Pending approval to Approved and sets the token hash.</summary>
    Task<bool> ApproveAsync(Guid id, string tokenHash, DateTimeOffset decidedAtUtc, CancellationToken cancellationToken = default);
    /// <summary>Atomically transitions a Pending approval to Denied.</summary>
    Task<bool> DenyAsync(Guid id, DateTimeOffset decidedAtUtc, CancellationToken cancellationToken = default);
    /// <summary>Atomically marks an Approved approval as Consumed. Returns false if already consumed.</summary>
    Task<bool> ConsumeAsync(Guid id, DateTimeOffset consumedAtUtc, CancellationToken cancellationToken = default);
    /// <summary>Transitions all Pending approvals whose expiry is on or before <paramref name="now"/> to Expired.</summary>
    Task ExpireStaleAsync(DateTimeOffset now, CancellationToken cancellationToken = default);
}
