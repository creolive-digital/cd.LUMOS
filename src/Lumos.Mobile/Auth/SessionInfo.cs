namespace Lumos.Mobile.Auth;

/// <summary>Browser session state returned by the Cloud session endpoint. Never stored in localStorage.</summary>
public sealed record SessionInfo(bool IsAuthenticated, string? AntiforgeryToken = null);
