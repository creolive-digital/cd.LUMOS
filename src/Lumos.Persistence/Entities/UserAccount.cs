namespace Lumos.Persistence.Entities;

/// <summary>
/// User account for browser login. First registered account becomes the owner.
/// Password is PBKDF2-SHA256; raw password is never stored.
/// </summary>
public sealed class UserAccount
{
    /// <summary>Stable account GUID.</summary>
    public Guid Id { get; set; }

    /// <summary>Unique email address (login identity). Lower-cased on write.</summary>
    public string Email { get; set; } = string.Empty;

    /// <summary>Display name shown in the UI.</summary>
    public string DisplayName { get; set; } = string.Empty;

    /// <summary>PBKDF2-SHA256 hash (Base64). Never null for active accounts.</summary>
    public string PasswordHash { get; set; } = string.Empty;

    /// <summary>Random 16-byte salt (Base64).</summary>
    public string PasswordSalt { get; set; } = string.Empty;

    /// <summary>Whether this account holds the owner role (can manage devices, approvals).</summary>
    public bool IsOwner { get; set; }

    /// <summary>Whether the account is disabled (cannot log in).</summary>
    public bool IsDisabled { get; set; }

    /// <summary>UTC creation timestamp.</summary>
    public DateTimeOffset CreatedAtUtc { get; set; }

    /// <summary>UTC last successful login.</summary>
    public DateTimeOffset? LastLoginAtUtc { get; set; }

    // Navigation
    public ICollection<RegisteredDevice> Devices { get; set; } = [];
    public ICollection<Conversation> Conversations { get; set; } = [];
}
