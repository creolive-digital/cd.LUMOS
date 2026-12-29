using Lumos.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace Lumos.Persistence.Repositories;

/// <inheritdoc />
public sealed class UserAccountRepository(LumosDbContext db) : IUserAccountRepository
{
    /// <inheritdoc />
    public Task<bool> AnyExistsAsync(CancellationToken ct = default)
        => db.UserAccounts.AnyAsync(ct);

    /// <inheritdoc />
    public Task<UserAccount?> FindByEmailAsync(string email, CancellationToken ct = default)
    {
        var normalized = email.Trim().ToLowerInvariant();
        return db.UserAccounts
            .FirstOrDefaultAsync(u => u.Email == normalized && !u.IsDisabled, ct);
    }

    /// <inheritdoc />
    public Task<UserAccount?> FindByIdAsync(Guid id, CancellationToken ct = default)
        => db.UserAccounts.FirstOrDefaultAsync(u => u.Id == id && !u.IsDisabled, ct);

    /// <inheritdoc />
    public async Task<UserAccount> RegisterAsync(
        string email, string displayName, string passwordHash, string passwordSalt,
        bool isOwner, DateTimeOffset now, CancellationToken ct = default)
    {
        var account = new UserAccount
        {
            Id = Guid.NewGuid(),
            Email = email.Trim().ToLowerInvariant(),
            DisplayName = displayName.Trim(),
            PasswordHash = passwordHash,
            PasswordSalt = passwordSalt,
            IsOwner = isOwner,
            CreatedAtUtc = now,
        };
        db.UserAccounts.Add(account);
        await db.SaveChangesAsync(ct);
        return account;
    }

    /// <inheritdoc />
    public async Task UpdateLastLoginAsync(Guid id, DateTimeOffset now, CancellationToken ct = default)
    {
        await db.UserAccounts
            .Where(u => u.Id == id)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.LastLoginAtUtc, now), ct);
        db.ChangeTracker.Clear();
    }
}
