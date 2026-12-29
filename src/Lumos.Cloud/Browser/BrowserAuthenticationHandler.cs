using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace Lumos.Cloud;

/// <summary>HttpOnly session-cookie authentication; never reads bearer tokens or query credentials.</summary>
internal sealed class BrowserAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    BrowserSessionStore sessions)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    internal const string SchemeName = "Browser";
    internal const string CookieName = "lumos-session";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Cookies.TryGetValue(CookieName, out var sessionId) || string.IsNullOrEmpty(sessionId))
            return Task.FromResult(AuthenticateResult.NoResult());
        var session = sessions.Get(sessionId);
        if (session is null)
            return Task.FromResult(AuthenticateResult.Fail("Session not found or expired."));
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, session.OwnerId),
            new(ClaimTypes.Role, "BrowserOwner"),
            new("session-id", session.SessionId),
            new("antiforgery-token", session.AntiforgeryToken)
        };
        if (session.UserId.HasValue)
            claims.Add(new Claim("user-id", session.UserId.Value.ToString()));
        var identity = new ClaimsIdentity(claims, SchemeName);
        return Task.FromResult(AuthenticateResult.Success(
            new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName)));
    }
}
