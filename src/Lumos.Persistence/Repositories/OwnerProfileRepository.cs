using Lumos.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace Lumos.Persistence.Repositories;

/// <summary>EF Core implementation of owner profile persistence.</summary>
public sealed class OwnerProfileRepository(LumosDbContext db) : IOwnerProfileRepository
{
    /// <inheritdoc />
    public async Task<OwnerProfile?> GetAsync(CancellationToken cancellationToken = default)
        => await db.OwnerProfiles.FirstOrDefaultAsync(cancellationToken);

    /// <inheritdoc />
    public async Task<OwnerProfile> UpsertAsync(OwnerProfile profile, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(profile);
        var now = DateTimeOffset.UtcNow;
        var existing = await db.OwnerProfiles.FirstOrDefaultAsync(cancellationToken);
        if (existing is null)
        {
            profile.Id = profile.Id == Guid.Empty ? Guid.NewGuid() : profile.Id;
            profile.CreatedAtUtc = now;
            profile.UpdatedAtUtc = now;
            db.OwnerProfiles.Add(profile);
        }
        else
        {
            existing.DisplayName = profile.DisplayName;
            existing.PreferredLanguage = profile.PreferredLanguage;
            existing.ResponseStyle = profile.ResponseStyle;
            existing.PreferredAvatar = profile.PreferredAvatar;
            existing.PreferredVoice = profile.PreferredVoice;
            existing.TimeZoneId = profile.TimeZoneId;
            existing.ExplicitPreferences = profile.ExplicitPreferences;
            existing.MemoryEnabled = profile.MemoryEnabled;
            existing.ConversationRetentionDays = profile.ConversationRetentionDays;
            existing.UpdatedAtUtc = now;
            profile = existing;
        }
        await db.SaveChangesAsync(cancellationToken);
        return profile;
    }
}
