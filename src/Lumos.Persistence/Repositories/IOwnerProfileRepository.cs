using Lumos.Persistence.Entities;

namespace Lumos.Persistence.Repositories;

/// <summary>Owner profile persistence abstraction.</summary>
public interface IOwnerProfileRepository
{
    /// <summary>Returns the owner profile, or null if not yet created.</summary>
    Task<OwnerProfile?> GetAsync(CancellationToken cancellationToken = default);
    /// <summary>Creates or updates the owner profile atomically.</summary>
    Task<OwnerProfile> UpsertAsync(OwnerProfile profile, CancellationToken cancellationToken = default);
}
