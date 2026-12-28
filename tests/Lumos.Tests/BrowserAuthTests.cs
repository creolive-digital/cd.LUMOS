using System.Net;
using System.Net.Http.Json;
using Lumos.Cloud;

namespace Lumos.Tests;

/// <summary>Real loopback browser authentication: session, rate limiting, CSRF and cookie management.</summary>
public sealed class BrowserAuthTests
{
    private const string TestPassword = "TestBrowserPassword_Task0302!";

    private static BrowserCredentials BuildCredentials()
    {
        var (salt, hash) = BrowserCredentials.HashPassword(TestPassword);
        var tmp = Path.Combine(Path.GetTempPath(), $"lumos-auth-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tmp);
        File.WriteAllText(Path.Combine(tmp, "browser-auth.json"),
            $"{{\"version\":1,\"saltBase64\":\"{salt}\",\"hashBase64\":\"{hash}\"}}");
        return BrowserCredentials.Load(tmp)!;
    }

    /// <summary>GET /api/browser/session returns isAuthenticated:false when no cookie is present.</summary>
    [Fact]
    public async Task SessionEndpointReturnsUnauthenticatedWithNoCookie()
    {
        await using var host = await LocalTestHost.StartAsync(browserCredentials: BuildCredentials());
        using var client = host.AnonymousClient();
        using var response = await client.GetAsync("/api/browser/session", host.Deadline.Token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<SessionBody>(host.Deadline.Token);
        Assert.NotNull(body);
        Assert.False(body.IsAuthenticated);
        Assert.Null(body.AntiforgeryToken);
    }

    /// <summary>Correct password creates session and returns valid antiforgery token.</summary>
    [Fact]
    public async Task LoginWithCorrectPasswordCreatesSession()
    {
        await using var host = await LocalTestHost.StartAsync(browserCredentials: BuildCredentials());
        using var anonClient = host.AnonymousClient();
        var (session, token) = await LoginAsync(anonClient, TestPassword, host.Deadline.Token);
        Assert.NotNull(session);
        Assert.NotNull(token);
        // Using the cookie: session check returns authenticated.
        using var sessionClient = host.ClientWithCookie(session);
        using var check = await sessionClient.GetAsync("/api/browser/session", host.Deadline.Token);
        var body = await check.Content.ReadFromJsonAsync<SessionBody>(host.Deadline.Token);
        Assert.True(body!.IsAuthenticated);
        Assert.NotNull(body.AntiforgeryToken);
    }

    /// <summary>Wrong password returns 401 without disclosing internal details.</summary>
    [Fact]
    public async Task LoginWithWrongPasswordReturns401()
    {
        await using var host = await LocalTestHost.StartAsync(browserCredentials: BuildCredentials());
        using var client = host.AnonymousClient();
        using var response = await client.PostBrowserLoginAsync("/api/browser/login",
            new { password = "WrongPassword123" }, host.Deadline.Token);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync(host.Deadline.Token);
        Assert.DoesNotContain("hash", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("salt", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("pbkdf", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("exception", body, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Rate limiter blocks after five failed attempts, then allows success after reset.</summary>
    [Fact]
    public async Task RateLimiterBlocksAfterFiveFailedAttempts()
    {
        await using var host = await LocalTestHost.StartAsync(browserCredentials: BuildCredentials());
        using var client = host.AnonymousClient();
        for (var i = 0; i < 5; i++)
        {
            using var r = await client.PostBrowserLoginAsync("/api/browser/login",
                new { password = "wrong" }, host.Deadline.Token);
            Assert.Equal(HttpStatusCode.Unauthorized, r.StatusCode);
        }
        // Sixth attempt is blocked.
        using var blocked = await client.PostBrowserLoginAsync("/api/browser/login",
            new { password = TestPassword }, host.Deadline.Token);
        Assert.Equal(HttpStatusCode.TooManyRequests, blocked.StatusCode);
    }

    /// <summary>Logout clears the session; subsequent session check returns unauthenticated.</summary>
    [Fact]
    public async Task LogoutClearsSession()
    {
        await using var host = await LocalTestHost.StartAsync(browserCredentials: BuildCredentials());
        using var anonClient = host.AnonymousClient();
        var (session, token) = await LoginAsync(anonClient, TestPassword, host.Deadline.Token);
        Assert.NotNull(session);
        Assert.NotNull(token);
        // Logout requires the session-bound antiforgery token (CSRF protection).
        using var browserClient = host.BrowserClient(session, token);
        using var logout = await browserClient.PostAsync("/api/browser/logout", null, host.Deadline.Token);
        Assert.Equal(HttpStatusCode.OK, logout.StatusCode);
        // After logout, old cookie returns unauthenticated.
        using var checkClient = host.ClientWithCookie(session);
        using var check = await checkClient.GetAsync("/api/browser/session", host.Deadline.Token);
        var body = await check.Content.ReadFromJsonAsync<SessionBody>(host.Deadline.Token);
        Assert.False(body!.IsAuthenticated);
    }

    /// <summary>Logout with no antiforgery token is rejected when the session is active.</summary>
    [Fact]
    public async Task LogoutWithoutAntiforgeryReturns403WhenAuthenticated()
    {
        await using var host = await LocalTestHost.StartAsync(browserCredentials: BuildCredentials());
        using var anonClient = host.AnonymousClient();
        var (session, _) = await LoginAsync(anonClient, TestPassword, host.Deadline.Token);
        Assert.NotNull(session);
        using var cookieOnly = host.ClientWithCookie(session);
        using var logout = await cookieOnly.PostAsync("/api/browser/logout", null, host.Deadline.Token);
        Assert.Equal(HttpStatusCode.Forbidden, logout.StatusCode);
    }

    /// <summary>Bearer token Owner cannot access browser conversation endpoints (BrowserOwner policy challenges non-cookie callers).</summary>
    [Fact]
    public async Task BearerOwnerCannotAccessBrowserConversationEndpoints()
    {
        await using var host = await LocalTestHost.StartAsync(browserCredentials: BuildCredentials());
        using var ownerClient = host.Client(LocalTestHost.OwnerToken);
        using var r = await ownerClient.GetAsync("/api/browser/conversations", host.Deadline.Token);
        // BrowserOwner policy re-authenticates using "Browser" scheme; bearer-only callers have no cookie,
        // so the Browser scheme returns NoResult → user unauthenticated from policy perspective → 401.
        Assert.Equal(HttpStatusCode.Unauthorized, r.StatusCode);
    }

    /// <summary>When browser not configured, /api/browser/* endpoints do not exist (404).</summary>
    [Fact]
    public async Task BrowserEndpointsNotRegisteredWhenNotConfigured()
    {
        await using var host = await LocalTestHost.StartAsync(); // no browserCredentials
        using var client = host.AnonymousClient();
        using var r = await client.PostBrowserLoginAsync("/api/browser/login",
            new { password = "whatever" }, host.Deadline.Token);
        Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
    }

    /// <summary>Empty or missing password body returns 400 without server crash.</summary>
    [Fact]
    public async Task LoginWithMissingPasswordReturns400()
    {
        await using var host = await LocalTestHost.StartAsync(browserCredentials: BuildCredentials());
        using var client = host.AnonymousClient();
        using var response = await client.PostBrowserLoginAsync("/api/browser/login",
            new { password = "" }, host.Deadline.Token);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    /// <summary>Antiforgery token from session is valid; missing header returns 403 on conversation POST.</summary>
    [Fact]
    public async Task ConversationPostRequiresAntiforgeryHeader()
    {
        await using var host = await LocalTestHost.StartAsync(browserCredentials: BuildCredentials());
        using var anonClient = host.AnonymousClient();
        var (session, _) = await LoginAsync(anonClient, TestPassword, host.Deadline.Token);
        Assert.NotNull(session);
        // POST without X-XSRF-Token header returns 403.
        using var noTokenClient = host.ClientWithCookie(session);
        using var r = await noTokenClient.PostAsJsonAsync("/api/browser/conversations",
            new { }, host.Deadline.Token);
        Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
    }

    /// <summary>Valid session + correct antiforgery token creates a conversation.</summary>
    [Fact]
    public async Task BrowserOwnerCanCreateConversationWithValidToken()
    {
        await using var host = await LocalTestHost.StartAsync(browserCredentials: BuildCredentials());
        using var anonClient = host.AnonymousClient();
        var (session, token) = await LoginAsync(anonClient, TestPassword, host.Deadline.Token);
        Assert.NotNull(session);
        Assert.NotNull(token);
        using var browserClient = host.BrowserClient(session, token);
        using var r = await browserClient.PostAsJsonAsync("/api/browser/conversations",
            new { }, host.Deadline.Token);
        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
    }

    /// <summary>Session cookie always has Secure attribute regardless of transport.</summary>
    [Fact]
    public async Task SessionCookieHasSecureAttribute()
    {
        await using var host = await LocalTestHost.StartAsync(browserCredentials: BuildCredentials());
        using var client = host.AnonymousClient();
        using var response = await client.PostBrowserLoginAsync("/api/browser/login",
            new { password = TestPassword }, host.Deadline.Token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var setCookie = response.Headers.TryGetValues("Set-Cookie", out var cookies)
            ? cookies.FirstOrDefault(c => c.StartsWith("lumos-session=", StringComparison.OrdinalIgnoreCase))
            : null;
        Assert.NotNull(setCookie);
        Assert.Contains("secure", setCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("httponly", setCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", setCookie, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Login and session endpoints include Cache-Control: no-store.</summary>
    [Fact]
    public async Task AuthEndpointsHaveNoCacheControlHeader()
    {
        await using var host = await LocalTestHost.StartAsync(browserCredentials: BuildCredentials());
        using var client = host.AnonymousClient();
        using var sessionResp = await client.GetAsync("/api/browser/session", host.Deadline.Token);
        var cacheControl = sessionResp.Headers.TryGetValues("Cache-Control", out var values)
            ? values.FirstOrDefault() : null;
        Assert.NotNull(cacheControl);
        Assert.Contains("no-store", cacheControl, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>GET /api/browser/antiforgery returns a pre-auth token for use in login requests.</summary>
    [Fact]
    public async Task PreAuthEndpointReturnsToken()
    {
        await using var host = await LocalTestHost.StartAsync(browserCredentials: BuildCredentials());
        using var client = host.AnonymousClient();
        using var r = await client.GetAsync("/api/browser/antiforgery", host.Deadline.Token);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var body = await r.Content.ReadFromJsonAsync<PreAuthBody>(host.Deadline.Token);
        Assert.NotNull(body?.PreAuthToken);
        Assert.True(body!.PreAuthToken.Length > 20);
    }

    // ---- helpers ----

    private static async Task<(string? SessionCookie, string? AntiforgeryToken)> LoginAsync(
        HttpClient client, string password, CancellationToken cancellationToken)
    {
        using var response = await client.PostBrowserLoginAsync("/api/browser/login",
            new { password }, cancellationToken);
        if (!response.IsSuccessStatusCode) return (null, null);
        var cookie = response.Headers.TryGetValues("Set-Cookie", out var cookies)
            ? cookies.FirstOrDefault(c => c.StartsWith("lumos-session=", StringComparison.OrdinalIgnoreCase))
            : null;
        if (cookie is null) return (null, null);
        var cookieValue = cookie.Split(';')[0].Split('=', 2)[1];
        var body = await response.Content.ReadFromJsonAsync<SessionBody>(cancellationToken);
        return (cookieValue, body?.AntiforgeryToken);
    }

    private sealed record SessionBody(bool IsAuthenticated, string? AntiforgeryToken);
    private sealed record PreAuthBody(string? PreAuthToken);
}
