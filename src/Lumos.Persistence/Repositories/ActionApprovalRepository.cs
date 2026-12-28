using Lumos.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace Lumos.Persistence.Repositories;

/// <inheritdoc />
public sealed class ActionApprovalRepository(LumosDbContext db) : IActionApprovalRepository
{
    /// <inheritdoc/>
    public async Task<ActionApproval?> GetAsync(Guid id, CancellationToken cancellationToken = default)
        => await db.ActionApprovals.FirstOrDefaultAsync(a => a.Id == id, cancellationToken);

    /// <inheritdoc/>
    public async Task<ActionApproval?> GetByTokenHashAsync(string tokenHash, CancellationToken cancellationToken = default)
        => await db.ActionApprovals.FirstOrDefaultAsync(a => a.TokenHash == tokenHash, cancellationToken);

    /// <inheritdoc/>
    public async Task<IReadOnlyList<ActionApproval>> ListPendingAsync(CancellationToken cancellationToken = default)
    {
        var now = DateTimeOffset.UtcNow;
        return await db.ActionApprovals
            .Where(a => a.Status == ApprovalStatus.Pending && a.ExpiresAtUtc > now)
            .OrderBy(a => a.RequestedAtUtc)
            .ToListAsync(cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<ActionApproval>> ListRecentAsync(int limit = 50, CancellationToken cancellationToken = default)
        => await db.ActionApprovals
            .OrderByDescending(a => a.RequestedAtUtc)
            .Take(Math.Clamp(limit, 1, 200))
            .ToListAsync(cancellationToken);

    /// <inheritdoc/>
    public async Task<ActionApproval> CreateAsync(ActionApproval approval, CancellationToken cancellationToken = default)
    {
        if (approval.Id == Guid.Empty) approval.Id = Guid.NewGuid();
        db.ActionApprovals.Add(approval);
        await db.SaveChangesAsync(cancellationToken);
        return approval;
    }

    /// <inheritdoc/>
    public async Task<bool> ApproveAsync(Guid id, string tokenHash, DateTimeOffset decidedAtUtc, CancellationToken cancellationToken = default)
    {
        var updated = await db.ActionApprovals
            .Where(a => a.Id == id && a.Status == ApprovalStatus.Pending)
            .ExecuteUpdateAsync(s => s
                .SetProperty(a => a.Status, ApprovalStatus.Approved)
                .SetProperty(a => a.TokenHash, tokenHash)
                .SetProperty(a => a.DecidedAtUtc, decidedAtUtc),
                cancellationToken);
        return updated > 0;
    }

    /// <inheritdoc/>
    public async Task<bool> DenyAsync(Guid id, DateTimeOffset decidedAtUtc, CancellationToken cancellationToken = default)
    {
        var updated = await db.ActionApprovals
            .Where(a => a.Id == id && a.Status == ApprovalStatus.Pending)
            .ExecuteUpdateAsync(s => s
                .SetProperty(a => a.Status, ApprovalStatus.Denied)
                .SetProperty(a => a.DecidedAtUtc, decidedAtUtc),
                cancellationToken);
        return updated > 0;
    }

    /// <inheritdoc/>
    public async Task<bool> ConsumeAsync(Guid id, DateTimeOffset consumedAtUtc, CancellationToken cancellationToken = default)
    {
        var updated = await db.ActionApprovals
            .Where(a => a.Id == id && !a.IsConsumed && a.Status == ApprovalStatus.Approved)
            .ExecuteUpdateAsync(s => s
                .SetProperty(a => a.IsConsumed, true)
                .SetProperty(a => a.Status, ApprovalStatus.Consumed)
                .SetProperty(a => a.ConsumedAtUtc, consumedAtUtc),
                cancellationToken);
        return updated > 0;
    }

    /// <inheritdoc/>
    public async Task ExpireStaleAsync(DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        var stale = await db.ActionApprovals
            .Where(a => a.Status == ApprovalStatus.Pending && a.ExpiresAtUtc <= now)
            .ToListAsync(cancellationToken);
        foreach (var a in stale) a.Status = ApprovalStatus.Expired;
        if (stale.Count > 0) await db.SaveChangesAsync(cancellationToken);
    }
}
