using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Lumos.Cloud;

namespace Lumos.Tests;

/// <summary>
/// Integration tests for user account registration (Milestone 2+).
/// GET /api/browser/registration-status and POST /api/browser/register.
/// </summary>
public sealed class BrowserUserAccountTests
{
    private const string TestPassword = "TestUserRegister_Task!";

    private static BrowserCredentials BuildCredentials()
    {
        var (salt, hash) = BrowserCredentials.HashPassword(TestPassword);
        var tmp = Path.Combine(Path.GetTempPath(), $"lumos-useracc-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tmp);
        File.WriteAllText(Path.Combine(tmp, "browser-auth.json"),
            $"{{\"version\":1,\"saltBase64\":\"{salt}\",\"hashBase64\":\"{hash}\"}}");
        return BrowserCredentials.Load(tmp)!;
    }

    // ── Registration status ──

    [Fact]
    public async Task RegistrationStatus_OpenWhenNoAccountsExist()
    {
        var (config, dbPath) = LocalTestHost.CreateTempSqliteConfig();
        try
        {
            await using var host = await LocalTestHost.StartAsync(
                browserCredentials: BuildCredentials(), persistenceConfig: config);
            using var client = host.AnonymousClient();
            using var r = await client.GetAsync("/api/browser/registration-status", host.Deadline.Token);
            Assert.Equal(HttpStatusCode.OK, r.StatusCode);
            var body = await r.Content.ReadFromJsonAsync<JsonElement>(host.Deadline.Token);
            Assert.True(body.GetProperty("registrationOpen").GetBoolean());
            Assert.False(body.GetProperty("usersExist").GetBoolean());
        }
        finally { TryDelete(dbPath); }
    }

    [Fact]
    public async Task RegistrationStatus_ClosedAfterFirstAccount()
    {
        var (config, dbPath) = LocalTestHost.CreateTempSqliteConfig();
        try
        {
            await using var host = await LocalTestHost.StartAsync(
                browserCredentials: BuildCredentials(), persistenceConfig: config);
            using var client = host.AnonymousClient();

            // Register the first account.
            await RegisterFirstUserAsync(client, host.Deadline.Token);

            // Status should now say closed.
            using var r2 = await client.GetAsync("/api/browser/registration-status", host.Deadline.Token);
            var body2 = await r2.Content.ReadFromJsonAsync<JsonElement>(host.Deadline.Token);
            Assert.False(body2.GetProperty("registrationOpen").GetBoolean());
            Assert.True(body2.GetProperty("usersExist").GetBoolean());
        }
        finally { TryDelete(dbPath); }
    }

    // ── Registration ──

    [Fact]
    public async Task Register_CreatesFirstAccountAsOwner_AndAutoLogsIn()
    {
        var (config, dbPath) = LocalTestHost.CreateTempSqliteConfig();
        try
        {
            await using var host = await LocalTestHost.StartAsync(
                browserCredentials: BuildCredentials(), persistenceConfig: config);
            using var client = host.AnonymousClient();

            var preAuth = await GetPreAuthTokenAsync(client, host.Deadline.Token);
            using var req = new HttpRequestMessage(HttpMethod.Post, "/api/browser/register")
            {
                Content = JsonContent.Create(new { email = "owner@example.com", displayName = "Test Owner", password = "TestPass123!" })
            };
            if (preAuth is not null) req.Headers.TryAddWithoutValidation("X-Pre-Auth-Token", preAuth);
            using var r = await client.SendAsync(req, host.Deadline.Token);

            Assert.Equal(HttpStatusCode.OK, r.StatusCode);
            var body = await r.Content.ReadFromJsonAsync<JsonElement>(host.Deadline.Token);
            Assert.True(body.GetProperty("isAuthenticated").GetBoolean());
            Assert.NotNull(body.GetProperty("antiforgeryToken").GetString());
            Assert.True(body.GetProperty("isOwner").GetBoolean());

            // The session cookie should be set so a subsequent session check succeeds.
            var cookie = r.Headers.TryGetValues("Set-Cookie", out var cookies)
                ? cookies.FirstOrDefault(c => c.StartsWith("lumos-session=", StringComparison.OrdinalIgnoreCase))
                : null;
            Assert.NotNull(cookie);
        }
        finally { TryDelete(dbPath); }
    }

    [Fact]
    public async Task Register_SecondRegistration_Returns409()
    {
        var (config, dbPath) = LocalTestHost.CreateTempSqliteConfig();
        try
        {
            await using var host = await LocalTestHost.StartAsync(
                browserCredentials: BuildCredentials(), persistenceConfig: config);
            using var client = host.AnonymousClient();

            await RegisterFirstUserAsync(client, host.Deadline.Token);

            // Second registration attempt.
            var preAuth2 = await GetPreAuthTokenAsync(client, host.Deadline.Token);
            using var req2 = new HttpRequestMessage(HttpMethod.Post, "/api/browser/register")
            {
                Content = JsonContent.Create(new { email = "other@example.com", displayName = "Other", password = "TestPass456!" })
            };
            if (preAuth2 is not null) req2.Headers.TryAddWithoutValidation("X-Pre-Auth-Token", preAuth2);
            using var r2 = await client.SendAsync(req2, host.Deadline.Token);
            Assert.Equal(HttpStatusCode.Conflict, r2.StatusCode);
        }
        finally { TryDelete(dbPath); }
    }

    [Fact]
    public async Task Register_InvalidEmail_Returns400()
    {
        var (config, dbPath) = LocalTestHost.CreateTempSqliteConfig();
        try
        {
            await using var host = await LocalTestHost.StartAsync(
                browserCredentials: BuildCredentials(), persistenceConfig: config);
            using var client = host.AnonymousClient();

            var preAuth = await GetPreAuthTokenAsync(client, host.Deadline.Token);
            using var req = new HttpRequestMessage(HttpMethod.Post, "/api/browser/register")
            {
                Content = JsonContent.Create(new { email = "not-an-email", displayName = "Test", password = "TestPass123!" })
            };
            if (preAuth is not null) req.Headers.TryAddWithoutValidation("X-Pre-Auth-Token", preAuth);
            using var r = await client.SendAsync(req, host.Deadline.Token);
            Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
        }
        finally { TryDelete(dbPath); }
    }

    // ── Email + password login via DB ──

    [Fact]
    public async Task Login_WithEmailAndPassword_AuthenticatesViaDb()
    {
        var (config, dbPath) = LocalTestHost.CreateTempSqliteConfig();
        try
        {
            await using var host = await LocalTestHost.StartAsync(
                browserCredentials: BuildCredentials(), persistenceConfig: config);
            using var client = host.AnonymousClient();

            await RegisterFirstUserAsync(client, host.Deadline.Token);

            // Now log in with the email+password via /api/browser/login.
            var preAuth = await GetPreAuthTokenAsync(client, host.Deadline.Token);
            using var loginReq = new HttpRequestMessage(HttpMethod.Post, "/api/browser/login")
            {
                Content = JsonContent.Create(new { email = "owner@example.com", password = "TestPass123!" })
            };
            if (preAuth is not null) loginReq.Headers.TryAddWithoutValidation("X-Pre-Auth-Token", preAuth);
            using var loginResp = await client.SendAsync(loginReq, host.Deadline.Token);

            Assert.Equal(HttpStatusCode.OK, loginResp.StatusCode);
            var body = await loginResp.Content.ReadFromJsonAsync<JsonElement>(host.Deadline.Token);
            Assert.True(body.GetProperty("isAuthenticated").GetBoolean());
        }
        finally { TryDelete(dbPath); }
    }

    [Fact]
    public async Task Login_WithWrongPasswordForDbUser_Returns401()
    {
        var (config, dbPath) = LocalTestHost.CreateTempSqliteConfig();
        try
        {
            await using var host = await LocalTestHost.StartAsync(
                browserCredentials: BuildCredentials(), persistenceConfig: config);
            using var client = host.AnonymousClient();

            await RegisterFirstUserAsync(client, host.Deadline.Token);

            var preAuth = await GetPreAuthTokenAsync(client, host.Deadline.Token);
            using var req = new HttpRequestMessage(HttpMethod.Post, "/api/browser/login")
            {
                Content = JsonContent.Create(new { email = "owner@example.com", password = "WrongPassword!" })
            };
            if (preAuth is not null) req.Headers.TryAddWithoutValidation("X-Pre-Auth-Token", preAuth);
            using var r = await client.SendAsync(req, host.Deadline.Token);
            Assert.Equal(HttpStatusCode.Unauthorized, r.StatusCode);
        }
        finally { TryDelete(dbPath); }
    }

    // ── Helpers ──

    private static async Task<string?> GetPreAuthTokenAsync(HttpClient client, CancellationToken ct)
    {
        try
        {
            using var r = await client.GetAsync("/api/browser/antiforgery", ct);
            if (!r.IsSuccessStatusCode) return null;
            var body = await r.Content.ReadFromJsonAsync<JsonElement>(ct);
            return body.GetProperty("preAuthToken").GetString();
        }
        catch { return null; }
    }

    private static async Task RegisterFirstUserAsync(HttpClient client, CancellationToken ct)
    {
        var preAuth = await GetPreAuthTokenAsync(client, ct);
        using var req = new HttpRequestMessage(HttpMethod.Post, "/api/browser/register")
        {
            Content = JsonContent.Create(new { email = "owner@example.com", displayName = "Owner", password = "TestPass123!" })
        };
        if (preAuth is not null) req.Headers.TryAddWithoutValidation("X-Pre-Auth-Token", preAuth);
        using var r = await client.SendAsync(req, ct);
        r.EnsureSuccessStatusCode();
    }

    private static void TryDelete(string? path)
    {
        if (path is null) return;
        try { File.Delete(path); } catch { }
    }
}
