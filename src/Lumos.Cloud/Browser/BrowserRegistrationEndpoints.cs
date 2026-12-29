using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;
using Lumos.Persistence.Repositories;

namespace Lumos.Cloud;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record RegisterRequest(string Email, string DisplayName, string Password)
{
    public override string ToString() => "RegisterRequest [REDACTED]";
}

/// <summary>
/// User registration endpoints. The first account created becomes the owner.
/// Registration is open only when no accounts exist (first-run setup).
/// </summary>
internal static class BrowserRegistrationEndpoints
{
    private const int MaxPasswordLength = 128;
    private const int MinPasswordLength = 8;
    private const int Iterations = 310_000;
    private const int KeyLength = 32;
    private const int SaltLength = 16;

    internal static void Map(WebApplication app)
    {
        // Anonymous: check if registration is open (no accounts exist yet).
        app.MapGet("/api/browser/registration-status", GetRegistrationStatusAsync).AllowAnonymous();
        // Anonymous: register (open only when no accounts exist); auto-logs-in on success.
        app.MapPost("/api/browser/register", RegisterAsync).AllowAnonymous();
    }

    private static async Task<IResult> GetRegistrationStatusAsync(
        IUserAccountRepository userAccounts,
        HttpResponse response,
        CancellationToken ct)
    {
        response.Headers.CacheControl = "no-store";
        var anyExists = await userAccounts.AnyExistsAsync(ct);
        return Results.Ok(new { registrationOpen = !anyExists, usersExist = anyExists });
    }

    private static async Task<IResult> RegisterAsync(
        RegisterRequest? request,
        IUserAccountRepository userAccounts,
        BrowserSessionStore sessions,
        BrowserPreAuthStore? preAuthStore,
        BrowserGatewayOptions gatewayOptions,
        TimeProvider clock,
        HttpContext context,
        CancellationToken ct)
    {
        context.Response.Headers.CacheControl = "no-store";

        if (request is null)
            return Results.Problem(statusCode: 400, title: "Request body required.");
        if (string.IsNullOrWhiteSpace(request.Email) || request.Email.Length > 256
            || !request.Email.Contains('@'))
            return Results.Problem(statusCode: 400, title: "Valid email is required.");
        if (string.IsNullOrWhiteSpace(request.DisplayName) || request.DisplayName.Length > 100)
            return Results.Problem(statusCode: 400, title: "Display name is required (max 100 chars).");
        if (string.IsNullOrWhiteSpace(request.Password)
            || request.Password.Length < MinPasswordLength
            || request.Password.Length > MaxPasswordLength)
            return Results.Problem(statusCode: 400, title: $"Password must be {MinPasswordLength}–{MaxPasswordLength} characters.");

        if (!gatewayOptions.IsValidOrigin(context))
            return Results.Problem(statusCode: 403, title: "Origin not permitted.");

        // Pre-auth antiforgery (single-use, 10-min TTL — same gate as login).
        if (preAuthStore is not null)
        {
            var preToken = context.Request.Headers["X-Pre-Auth-Token"].FirstOrDefault();
            if (!preAuthStore.Consume(preToken))
                return Results.Problem(statusCode: 403, title: "Pre-auth token missing or expired.");
        }

        var anyExists = await userAccounts.AnyExistsAsync(ct);
        if (anyExists)
            return Results.Problem(statusCode: 409,
                title: "Registration is closed. The owner manages additional accounts.");

        await Task.Yield();
        ct.ThrowIfCancellationRequested();

        var salt = RandomNumberGenerator.GetBytes(SaltLength);
        var hash = Rfc2898DeriveBytes.Pbkdf2(
            Encoding.UTF8.GetBytes(request.Password), salt, Iterations, HashAlgorithmName.SHA256, KeyLength);

        var account = await userAccounts.RegisterAsync(
            request.Email, request.DisplayName,
            Convert.ToBase64String(hash), Convert.ToBase64String(salt),
            isOwner: true, now: clock.GetUtcNow(), ct: ct);

        // Auto-login: create a session so the user is immediately authenticated.
        var session = sessions.Create(account.Id.ToString(), account.Id);
        if (session is null)
            return Results.Problem(statusCode: 503, title: "Session capacity reached.");

        if (context.Request.Cookies.TryGetValue(BrowserAuthenticationHandler.CookieName, out var prev))
            sessions.Remove(prev);

        context.Response.Cookies.Append(BrowserAuthenticationHandler.CookieName, session.SessionId,
            new CookieOptions
            {
                HttpOnly = true,
                Secure = context.Request.IsHttps,
                SameSite = SameSiteMode.Strict,
                Path = "/",
                Expires = session.ExpiresAtUtc.UtcDateTime,
                IsEssential = true
            });

        return Results.Ok(new
        {
            isAuthenticated = true,
            antiforgeryToken = session.AntiforgeryToken,
            accountId = account.Id,
            email = account.Email,
            displayName = account.DisplayName,
            isOwner = account.IsOwner
        });
    }
}
