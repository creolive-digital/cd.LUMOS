namespace Lumos.Mobile.Components;

/// <summary>Static layout variants; neither enables GPU rendering or animation.</summary>
public enum PortraitSize
{
    /// <summary>Large assistant portrait.</summary>
    Hero,
    /// <summary>Compact selection card.</summary>
    Thumbnail
}

/// <summary>Explicit approved asset import switch. No remote portraits, identity generation or probing.</summary>
public static class AvatarAssets
{
    /// <summary>Enable only after importing the exact approved male file; see AVATAR_ASSET_SPEC.</summary>
    public const bool MaleImported = false;
    /// <summary>Enable only after importing the exact approved female file.</summary>
    public const bool FemaleImported = false;
    /// <summary>Whether the chosen approved image was deliberately imported.</summary>
    /// <param name="choice">Allowlisted identity.</param>
    /// <returns>False for missing assets or invalid enum values.</returns>
    public static bool IsAvailable(Lumos.Mobile.Preferences.AvatarChoice choice) => choice switch
    {
        Lumos.Mobile.Preferences.AvatarChoice.Male => MaleImported,
        Lumos.Mobile.Preferences.AvatarChoice.Female => FemaleImported,
        _ => false
    };
    /// <summary>Maps a validated identity to an application-owned relative path.</summary>
    /// <param name="choice">Allowlisted identity, never an arbitrary URL.</param>
    /// <returns>Exact approved PNG path; invalid enum maps to female default.</returns>
    public static string Path(Lumos.Mobile.Preferences.AvatarChoice choice) => choice == Lumos.Mobile.Preferences.AvatarChoice.Male
        ? "images/avatars/lumos-avatar-male.png" : "images/avatars/lumos-avatar-female.png";
}
