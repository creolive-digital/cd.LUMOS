using Lumos.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace Lumos.Persistence.Repositories;

/// <summary>EF Core implementation of persistent device registration.</summary>
public sealed class RegisteredDeviceRepository(LumosDbContext db) : IRegisteredDeviceRepository
{
    public async Task<RegisteredDevice?> FindByTokenHashAsync(string tokenHash, CancellationToken cancellationToken = default)
        => await db.RegisteredDevices
            .Where(d => d.TokenHash == tokenHash && !d.IsRevoked)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<RegisteredDevice?> FindByDeviceIdAsync(string deviceId, CancellationToken cancellationToken = default)
        => await db.RegisteredDevices
            .Where(d => d.DeviceId == deviceId)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<RegisteredDevice>> ListAsync(int limit = 100, CancellationToken cancellationToken = default)
        => await db.RegisteredDevices
            .OrderByDescending(d => d.RegisteredAtUtc)
            .Take(limit)
            .ToListAsync(cancellationToken);

    public async Task<RegisteredDevice> RegisterAsync(string deviceId, string name, string tokenHash,
        DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        var device = new RegisteredDevice
        {
            Id = Guid.NewGuid(),
            DeviceId = deviceId,
            Name = name,
            TokenHash = tokenHash,
            RegisteredAtUtc = now,
        };
        db.RegisteredDevices.Add(device);
        await db.SaveChangesAsync(cancellationToken);
        return device;
    }

    public async Task TouchAsync(Guid id, DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        await db.RegisteredDevices
            .Where(d => d.Id == id)
            .ExecuteUpdateAsync(s => s.SetProperty(d => d.LastSeenAtUtc, now), cancellationToken);
        db.ChangeTracker.Clear();
    }

    public async Task<bool> RevokeAsync(Guid id, DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        var affected = await db.RegisteredDevices
            .Where(d => d.Id == id && !d.IsRevoked)
            .ExecuteUpdateAsync(s => s
                .SetProperty(d => d.IsRevoked, true)
                .SetProperty(d => d.RevokedAtUtc, now),
            cancellationToken);
        db.ChangeTracker.Clear();
        return affected > 0;
    }
}
