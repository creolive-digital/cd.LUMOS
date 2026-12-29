using Lumos.Persistence.Entities;

namespace Lumos.Persistence.Repositories;

/// <summary>Persistent device management: registration, token validation, revocation.</summary>
public interface IRegisteredDeviceRepository
{
    /// <summary>Finds a registered device by its SHA-256 token hash. Returns null if not found or revoked.</summary>
    Task<RegisteredDevice?> FindByTokenHashAsync(string tokenHash, CancellationToken cancellationToken = default);

    /// <summary>Finds a registered device by its device ID. Returns null if not registered.</summary>
    Task<RegisteredDevice?> FindByDeviceIdAsync(string deviceId, CancellationToken cancellationToken = default);

    /// <summary>Lists all registered devices (including revoked), most-recently-registered first.</summary>
    Task<IReadOnlyList<RegisteredDevice>> ListAsync(int limit = 100, CancellationToken cancellationToken = default);

    /// <summary>Registers a new device; returns the created record.</summary>
    Task<RegisteredDevice> RegisterAsync(string deviceId, string name, string tokenHash, DateTimeOffset now, CancellationToken cancellationToken = default);

    /// <summary>Updates the last-seen timestamp for a device.</summary>
    Task TouchAsync(Guid id, DateTimeOffset now, CancellationToken cancellationToken = default);

    /// <summary>Revokes a device by ID; returns true if found and revoked.</summary>
    Task<bool> RevokeAsync(Guid id, DateTimeOffset now, CancellationToken cancellationToken = default);
}
