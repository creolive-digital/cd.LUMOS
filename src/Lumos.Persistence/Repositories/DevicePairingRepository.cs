using Lumos.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace Lumos.Persistence.Repositories;

/// <summary>EF Core implementation of one-time device pairing code management.</summary>
public sealed class DevicePairingRepository(LumosDbContext db) : IDevicePairingRepository
{
    public async Task<DevicePairingCode> CreateAsync(string code, DateTimeOffset now, DateTimeOffset expiresAt,
        CancellationToken cancellationToken = default)
    {
        var record = new DevicePairingCode
        {
            Id = Guid.NewGuid(),
            Code = code,
            CreatedAtUtc = now,
            ExpiresAtUtc = expiresAt,
        };
        db.DevicePairingCodes.Add(record);
        await db.SaveChangesAsync(cancellationToken);
        return record;
    }

    public async Task<DevicePairingCode?> FindValidAsync(string code, DateTimeOffset now,
        CancellationToken cancellationToken = default)
        => await db.DevicePairingCodes
            .Where(c => c.Code == code && !c.IsUsed && c.ExpiresAtUtc > now)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<bool> ConsumeAsync(Guid id, string deviceId, DateTimeOffset now,
        CancellationToken cancellationToken = default)
    {
        var affected = await db.DevicePairingCodes
            .Where(c => c.Id == id && !c.IsUsed)
            .ExecuteUpdateAsync(s => s
                .SetProperty(c => c.IsUsed, true)
                .SetProperty(c => c.UsedAtUtc, now)
                .SetProperty(c => c.PairedDeviceId, deviceId),
            cancellationToken);
        db.ChangeTracker.Clear();
        return affected > 0;
    }
}
