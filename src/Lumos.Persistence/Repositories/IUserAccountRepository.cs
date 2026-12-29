using Lumos.Persistence.Entities;

namespace Lumos.Persistence.Repositories;

/// <summary>Data access for user accounts. Passwords are never returned or stored raw.</summary>
public interface IUserAccountRepository
{
    /// <summary>Returns true if at least one account exists (registration gate for first-run).</summary>
    Task<bool> AnyExistsAsync(CancellationToken ct = default);

    /// <summary>Finds by email (case-insensitive). Returns null if not found or disabled.</summary>
    Task<UserAccount?> FindByEmailAsync(string email, CancellationToken ct = default);

    /// <summary>Finds by primary key.</summary>
    Task<UserAccount?> FindByIdAsync(Guid id, CancellationToken ct = default);

    /// <summary>Creates a new user account. First account is automatically made owner.</summary>
    Task<UserAccount> RegisterAsync(
        string email, string displayName, string passwordHash, string passwordSalt,
        bool isOwner, DateTimeOffset now, CancellationToken ct = default);

    /// <summary>Stamps the last login time (non-critical; failures are swallowed by callers).</summary>
    Task UpdateLastLoginAsync(Guid id, DateTimeOffset now, CancellationToken ct = default);
}
