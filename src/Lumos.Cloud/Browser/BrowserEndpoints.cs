using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authentication;

namespace Lumos.Cloud;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record BrowserLoginRequest(string Password)
{
    public override string ToString() => "BrowserLoginRequest [REDACTED]";
}

internal sealed record BrowserSessionResponse(bool IsAuthenticated, string? AntiforgeryToken = null);

/// <summary>Browser authentication endpoints: login, logout and session check. No bearer-token fallback.</summary>
internal static class BrowserEndpoints
{
    private const string SessionCookieName = BrowserAuthenticationHandler.CookieName;
    private const int MaxPasswordLength = 128;

    internal static void Map(WebApplication app)
    {
        // Login and logout do not require prior authentication.
        app.MapPost("/api/browser/login", LoginAsync).AllowAnonymous();
        app.MapPost("/api/browser/logout", Logout).AllowAnonymous();
        // Session returns auth state; never 401 — returns isAuthenticated:false instead.
        app.MapGet("/api/browser/session", (Delegate)SessionAsync).AllowAnonymous();
    }

    private static async Task<IResult> LoginAsync(
        BrowserLoginRequest? request,
        BrowserCredentials? credentials,
        BrowserSessionStore sessions,
        BrowserLoginLimiter limiter,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        if (credentials is null)
            return Results.Problem(statusCode: 503, title: "Browser authentication is not configured.");
        if (request is null || string.IsNullOrWhiteSpace(request.Password)
            || request.Password.Length > MaxPasswordLength)
            return Results.Problem(statusCode: 400, title: "Invalid request.");

        var ip = context.Connection.RemoteIpAddress?.ToString() ?? "loopback";
        if (!limiter.TryRecord(ip))
            return Results.Problem(statusCode: 429, title: "Too many login attempts. Try again later.");

        // Yield before CPU-intensive PBKDF2 to allow request pipeline to stay responsive.
        await Task.Yield();
        cancellationToken.ThrowIfCancellationRequested();
        if (!credentials.Verify(request.Password))
            return Results.Problem(statusCode: 401, title: "Invalid credentials.");

        limiter.ResetOnSuccess(ip);
        var session = sessions.Create("owner");
        if (session is null)
            return Results.Problem(statusCode: 503, title: "Session capacity reached. Try again later.");

        AppendSessionCookie(context.Response, session);
        return Results.Ok(new BrowserSessionResponse(true, session.AntiforgeryToken));
    }

    private static IResult Logout(HttpContext context, BrowserSessionStore sessions)
    {
        if (context.Request.Cookies.TryGetValue(SessionCookieName, out var sessionId))
            sessions.Remove(sessionId);
        ClearSessionCookie(context.Response, context.Request.IsHttps);
        return Results.Ok();
    }

    private static async Task<IResult> SessionAsync(HttpContext context)
    {
        // The default authentication scheme is "Local" (bearer). Explicitly authenticate with "Browser"
        // so that the session cookie is validated regardless of whether authorization was triggered.
        var result = await context.AuthenticateAsync(BrowserAuthenticationHandler.SchemeName);
        if (result.Principal?.Identity?.IsAuthenticated != true)
            return Results.Ok(new BrowserSessionResponse(false));
        var token = result.Principal.FindFirstValue("antiforgery-token");
        return Results.Ok(new BrowserSessionResponse(true, token));
    }

    /// <summary>Validates the X-XSRF-Token header against the session's antiforgery token.</summary>
    internal static bool IsAntiforgeryValid(HttpContext context, ClaimsPrincipal user)
    {
        var expected = user.FindFirstValue("antiforgery-token");
        var header = context.Request.Headers["X-XSRF-Token"].FirstOrDefault();
        if (expected is null || header is null) return false;
        var expectedBytes = Encoding.UTF8.GetBytes(expected);
        var headerBytes = Encoding.UTF8.GetBytes(header);
        return expectedBytes.Length == headerBytes.Length
            && CryptographicOperations.FixedTimeEquals(expectedBytes, headerBytes);
    }

    private static void AppendSessionCookie(HttpResponse response, BrowserSession session)
    {
        response.Cookies.Append(SessionCookieName, session.SessionId, new CookieOptions
        {
            HttpOnly = true,
            Secure = response.HttpContext.Request.IsHttps,
            SameSite = SameSiteMode.Strict,
            Path = "/",
            Expires = session.ExpiresAtUtc.UtcDateTime,
            IsEssential = true
        });
    }

    private static void ClearSessionCookie(HttpResponse response, bool isHttps)
    {
        response.Cookies.Append(SessionCookieName, "", new CookieOptions
        {
            HttpOnly = true,
            Secure = isHttps,
            SameSite = SameSiteMode.Strict,
            Path = "/",
            Expires = DateTimeOffset.UnixEpoch.UtcDateTime
        });
    }
}
