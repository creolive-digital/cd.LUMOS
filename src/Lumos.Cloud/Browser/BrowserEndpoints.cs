using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;
using Lumos.Persistence.Repositories;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;

namespace Lumos.Cloud;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record BrowserLoginRequest(string Email, string Password)
{
    public override string ToString() => "BrowserLoginRequest [REDACTED]";
}

internal sealed record BrowserSessionResponse(bool IsAuthenticated, string? AntiforgeryToken = null);

/// <summary>Browser authentication endpoints: pre-auth, login, logout and session check. No bearer-token fallback.</summary>
internal static class BrowserEndpoints
{
    private const string SessionCookieName = BrowserAuthenticationHandler.CookieName;
    private const string PreAuthHeader = "X-Pre-Auth-Token";
    private const int MaxPasswordLength = 128;

    internal static void Map(WebApplication app)
    {
        // Pre-auth token for CSRF protection on the login form (single-use, 10-minute TTL).
        app.MapGet("/api/browser/antiforgery", GetPreAuthAsync).AllowAnonymous();
        // Login and logout do not require prior authentication.
        app.MapPost("/api/browser/login", LoginAsync).AllowAnonymous();
        app.MapPost("/api/browser/logout", LogoutAsync).AllowAnonymous();
        // Session returns auth state; never 401 — returns isAuthenticated:false instead.
        app.MapGet("/api/browser/session", (Delegate)SessionAsync).AllowAnonymous();
    }

    private static IResult GetPreAuthAsync(BrowserPreAuthStore? store, HttpResponse response)
    {
        NoCacheHeaders(response);
        if (store is null)
            return Results.Problem(statusCode: 503, title: "Browser authentication is not configured.");
        var token = store.Generate();
        if (token is null)
            return Results.Problem(statusCode: 503, title: "Pre-auth token capacity reached.");
        return Results.Ok(new { preAuthToken = token });
    }

    private static async Task<IResult> LoginAsync(
        BrowserLoginRequest? request,
        BrowserCredentials? credentials,
        BrowserPreAuthStore? preAuthStore,
        BrowserSessionStore sessions,
        BrowserLoginLimiter limiter,
        BrowserGatewayOptions gatewayOptions,
        [FromServices] IUserAccountRepository? userAccounts,
        TimeProvider clock,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        NoCacheHeaders(context.Response);
        if (credentials is null)
            return Results.Problem(statusCode: 503, title: "Browser authentication is not configured.");
        if (request is null || string.IsNullOrWhiteSpace(request.Password)
            || request.Password.Length > MaxPasswordLength)
            return Results.Problem(statusCode: 400, title: "Invalid request.");

        // Origin validation: reject cross-origin login attempts (enforced only when HTTPS port is configured).
        if (!gatewayOptions.IsValidOrigin(context))
            return Results.Problem(statusCode: 403, title: "Origin not permitted.");

        var ip = context.Connection.RemoteIpAddress?.ToString() ?? "loopback";
        // Rate limit is checked before pre-auth so an exhausted IP cannot consume tokens.
        if (!limiter.TryRecord(ip))
            return Results.Problem(statusCode: 429, title: "Too many login attempts. Try again later.");

        // Pre-auth antiforgery: single-use token prevents CSRF on the login form.
        // Required in production and real-TLS test hosts.
        if (preAuthStore is not null)
        {
            var preAuthToken = context.Request.Headers[PreAuthHeader].FirstOrDefault();
            if (!preAuthStore.Consume(preAuthToken))
                return Results.Problem(statusCode: 403, title: "Pre-auth token missing, invalid or expired.");
        }

        // Yield before CPU-intensive PBKDF2 to allow request pipeline to stay responsive.
        await Task.Yield();
        cancellationToken.ThrowIfCancellationRequested();

        // Try DB-backed user accounts first (email+password). Fall back to file-based BrowserCredentials.
        string ownerId;
        Guid? userId = null;
        if (userAccounts is not null && !string.IsNullOrWhiteSpace(request.Email))
        {
            var account = await userAccounts.FindByEmailAsync(request.Email, cancellationToken);
            if (account is null || !VerifyAccountPassword(account.PasswordSalt, account.PasswordHash, request.Password))
                return Results.Problem(statusCode: 401, title: "Invalid credentials.");
            userId = account.Id;
            ownerId = account.Id.ToString();
            _ = userAccounts.UpdateLastLoginAsync(account.Id, clock.GetUtcNow(), cancellationToken);
        }
        else
        {
            // Legacy: single-password file auth (no email required).
            if (!credentials.Verify(request.Password))
                return Results.Problem(statusCode: 401, title: "Invalid credentials.");
            ownerId = "owner";
        }

        limiter.ResetOnSuccess(ip);
        var session = sessions.Create(ownerId, userId);
        if (session is null)
            return Results.Problem(statusCode: 503, title: "Session capacity reached. Try again later.");

        if (context.Request.Cookies.TryGetValue(SessionCookieName, out var previous)) sessions.Remove(previous);
        AppendSessionCookie(context.Response, session);
        return Results.Ok(new BrowserSessionResponse(true, session.AntiforgeryToken));
    }

    private static bool VerifyAccountPassword(string saltBase64, string hashBase64, string candidate)
    {
        try
        {
            const int Iterations = 310_000;
            const int KeyLength = 32;
            var salt = Convert.FromBase64String(saltBase64);
            var stored = Convert.FromBase64String(hashBase64);
            var computed = Rfc2898DeriveBytes.Pbkdf2(
                Encoding.UTF8.GetBytes(candidate), salt, Iterations, HashAlgorithmName.SHA256, KeyLength);
            return CryptographicOperations.FixedTimeEquals(computed, stored);
        }
        catch { return false; }
    }

    private static async Task<IResult> LogoutAsync(HttpContext context, BrowserSessionStore sessions)
    {
        NoCacheHeaders(context.Response);
        if (!context.RequestServices.GetRequiredService<BrowserGatewayOptions>().IsValidOrigin(context))
            return Results.Problem(statusCode: 403, title: "Origin not permitted.");
        if (context.Request.Cookies.TryGetValue(SessionCookieName, out var sessionId)
            && !string.IsNullOrEmpty(sessionId))
        {
            // Explicitly authenticate to validate the session-bound antiforgery token before revoking.
            var authResult = await context.AuthenticateAsync(BrowserAuthenticationHandler.SchemeName);
            if (authResult.Succeeded && authResult.Principal is { } user)
            {
                if (!IsAntiforgeryValid(context, user))
                    return Results.Problem(statusCode: 403, title: "Antiforgery validation failed.");
            }
            sessions.Remove(sessionId);
        }
        ClearSessionCookie(context.Response);
        return Results.Ok();
    }

    private static async Task<IResult> SessionAsync(HttpContext context)
    {
        NoCacheHeaders(context.Response);
        // The default authentication scheme is "Local" (bearer). Explicitly authenticate with "Browser"
        // so that the session cookie is validated regardless of whether authorization was triggered.
        var result = await context.AuthenticateAsync(BrowserAuthenticationHandler.SchemeName);
        if (result.Principal?.Identity?.IsAuthenticated != true)
            return Results.Ok(new BrowserSessionResponse(false));
        var token = result.Principal.FindFirstValue("antiforgery-token");
        return Results.Ok(new BrowserSessionResponse(true, token));
    }

    /// <summary>Validates the X-XSRF-Token header against the session's antiforgery token (constant-time).</summary>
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

    private static void NoCacheHeaders(HttpResponse response)
    {
        response.Headers.CacheControl = "no-store";
        response.Headers.Pragma = "no-cache";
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

    private static void ClearSessionCookie(HttpResponse response)
    {
        response.Cookies.Append(SessionCookieName, "", new CookieOptions
        {
            HttpOnly = true,
            Secure = response.HttpContext.Request.IsHttps,
            SameSite = SameSiteMode.Strict,
            Path = "/",
            Expires = DateTimeOffset.UnixEpoch.UtcDateTime
        });
    }
}
