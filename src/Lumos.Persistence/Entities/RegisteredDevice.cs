namespace Lumos.Persistence.Entities;

/// <summary>Persistent device registration. Tokens are stored as SHA-256 hashes; never raw.</summary>
public sealed class RegisteredDevice
{
    /// <summary>Primary key.</summary>
    public Guid Id { get; set; }

    /// <summary>Device identifier used in the protocol (e.g. "pc-one").</summary>
    public string DeviceId { get; set; } = string.Empty;

    /// <summary>Owner-visible display name (e.g. "Home PC").</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>SHA-256 hash of the device bearer token (hex). Never the raw token.</summary>
    public string TokenHash { get; set; } = string.Empty;

    /// <summary>UTC time the device was first registered.</summary>
    public DateTimeOffset RegisteredAtUtc { get; set; }

    /// <summary>UTC time the device last successfully authenticated.</summary>
    public DateTimeOffset? LastSeenAtUtc { get; set; }

    /// <summary>Whether this device registration has been revoked by the owner.</summary>
    public bool IsRevoked { get; set; }

    /// <summary>UTC time of revocation, if revoked.</summary>
    public DateTimeOffset? RevokedAtUtc { get; set; }

    /// <summary>User account that owns this device. Null for devices paired before accounts were introduced.</summary>
    public Guid? UserId { get; set; }

    /// <summary>Navigation property to the owning user.</summary>
    public UserAccount? User { get; set; }
}
