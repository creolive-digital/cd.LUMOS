using Lumos.Persistence.Entities;

namespace Lumos.Persistence.Repositories;

/// <summary>One-time pairing code management.</summary>
public interface IDevicePairingRepository
{
    /// <summary>Stores a new pairing code; returns the created record.</summary>
    Task<DevicePairingCode> CreateAsync(string code, DateTimeOffset now, DateTimeOffset expiresAt, CancellationToken cancellationToken = default);

    /// <summary>Finds an unused, non-expired code. Returns null if invalid or expired.</summary>
    Task<DevicePairingCode?> FindValidAsync(string code, DateTimeOffset now, CancellationToken cancellationToken = default);

    /// <summary>Marks a code as used. Returns true if the code was found and unmarked.</summary>
    Task<bool> ConsumeAsync(Guid id, string deviceId, DateTimeOffset now, CancellationToken cancellationToken = default);
}
