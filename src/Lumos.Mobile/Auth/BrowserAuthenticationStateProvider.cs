using System.Security.Claims;
using Microsoft.AspNetCore.Components.Authorization;

namespace Lumos.Mobile.Auth;

/// <summary>Checks the Cloud session endpoint to determine browser authentication state. Never stores tokens locally.</summary>
public sealed class BrowserAuthenticationStateProvider(BrowserApiClient api) : AuthenticationStateProvider
{
    private static readonly AuthenticationState Anonymous =
        new(new ClaimsPrincipal(new ClaimsIdentity()));

    /// <inheritdoc />
    public override async Task<AuthenticationState> GetAuthenticationStateAsync()
    {
        try
        {
            var session = await api.GetSessionAsync();
            if (session?.IsAuthenticated != true) return Anonymous;
            var identity = new ClaimsIdentity(
                [new Claim(ClaimTypes.Name, "owner"), new Claim(ClaimTypes.Role, "BrowserOwner")],
                "Browser");
            return new AuthenticationState(new ClaimsPrincipal(identity));
        }
        catch { return Anonymous; }
    }

    /// <summary>Call after a successful login to notify subscribers of the new state.</summary>
    public void NotifyLoginSuccess()
    {
        var identity = new ClaimsIdentity(
            [new Claim(ClaimTypes.Name, "owner"), new Claim(ClaimTypes.Role, "BrowserOwner")],
            "Browser");
        NotifyAuthenticationStateChanged(
            Task.FromResult(new AuthenticationState(new ClaimsPrincipal(identity))));
    }

    /// <summary>Call after logout to notify subscribers that the session ended.</summary>
    public void NotifyLogout()
    {
        api.ClearLocalSession();
        NotifyAuthenticationStateChanged(Task.FromResult(Anonymous));
    }
}
