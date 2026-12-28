using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Lumos.Cloud;

namespace Lumos.Tests;

/// <summary>Profile endpoint tests: auth enforcement, GET/PUT, field validation.</summary>
public sealed class ProfileTests
{
    private const string TestPassword = "TestProfile_Task0402!";

    private static BrowserCredentials BuildCredentials()
    {
        var (salt, hash) = BrowserCredentials.HashPassword(TestPassword);
        var tmp = Path.Combine(Path.GetTempPath(), $"lumos-profile-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tmp);
        File.WriteAllText(Path.Combine(tmp, "browser-auth.json"),
            $"{{\"version\":1,\"saltBase64\":\"{salt}\",\"hashBase64\":\"{hash}\"}}");
        return BrowserCredentials.Load(tmp)!;
    }

    private static async Task<(string session, string token)> LoginAsync(LocalTestHost host)
    {
        using var anon = host.AnonymousClient();
        var preAuth = await anon.GetFromJsonAsync<JsonElement>("/api/browser/antiforgery", host.Deadline.Token);
        var preAuthToken = preAuth.GetProperty("preAuthToken").GetString()!;
        using var req = new HttpRequestMessage(HttpMethod.Post, "/api/browser/login")
        {
            Content = JsonContent.Create(new { password = TestPassword })
        };
        req.Headers.Add("X-Pre-Auth-Token", preAuthToken);
        using var resp = await anon.SendAsync(req, host.Deadline.Token);
        var body = await resp.Content.ReadFromJsonAsync<JsonElement>(host.Deadline.Token);
        var cookie = resp.Headers.GetValues("Set-Cookie").First();
        var session = cookie.Split(';')[0].Split('=')[1];
        var token = body.GetProperty("antiforgeryToken").GetString()!;
        return (session, token);
    }

    [Fact]
    public async Task ProfileEndpointRequiresAuthentication()
    {
        var (pc, dbPath) = LocalTestHost.CreateTempSqliteConfig();
        try
        {
            await using var host = await LocalTestHost.StartAsync(browserCredentials: BuildCredentials(), persistenceConfig: pc);
            using var client = host.AnonymousClient();
            using var r = await client.GetAsync("/api/browser/profile", host.Deadline.Token);
            Assert.Equal(HttpStatusCode.Unauthorized, r.StatusCode);
        }
        finally { try { File.Delete(dbPath); } catch { } }
    }

    [Fact]
    public async Task ProfileNotFoundReturnsDefaultProfile()
    {
        var (pc, dbPath) = LocalTestHost.CreateTempSqliteConfig();
        try
        {
            await using var host = await LocalTestHost.StartAsync(browserCredentials: BuildCredentials(), persistenceConfig: pc);
            var (session, token) = await LoginAsync(host);
            using var client = host.BrowserClient(session, token);
            using var r = await client.GetAsync("/api/browser/profile", host.Deadline.Token);
            Assert.Equal(HttpStatusCode.OK, r.StatusCode);
            var body = await r.Content.ReadFromJsonAsync<JsonElement>(host.Deadline.Token);
            Assert.True(body.TryGetProperty("displayName", out var dn));
            Assert.Equal("Owner", dn.GetString());
        }
        finally { try { File.Delete(dbPath); } catch { } }
    }

    [Fact]
    public async Task ProfileCanBeUpdated()
    {
        var (pc, dbPath) = LocalTestHost.CreateTempSqliteConfig();
        try
        {
            await using var host = await LocalTestHost.StartAsync(browserCredentials: BuildCredentials(), persistenceConfig: pc);
            var (session, token) = await LoginAsync(host);
            using var client = host.BrowserClient(session, token);
            using var r = await client.PutAsJsonAsync("/api/browser/profile",
                new { displayName = "LUMOS Owner", preferredLanguage = "si", memoryEnabled = false },
                host.Deadline.Token);
            Assert.Equal(HttpStatusCode.OK, r.StatusCode);
            var body = await r.Content.ReadFromJsonAsync<JsonElement>(host.Deadline.Token);
            Assert.Equal("LUMOS Owner", body.GetProperty("displayName").GetString());
            Assert.Equal("si", body.GetProperty("preferredLanguage").GetString());
            Assert.False(body.GetProperty("memoryEnabled").GetBoolean());
        }
        finally { try { File.Delete(dbPath); } catch { } }
    }

    [Fact]
    public async Task ProfilePutWithoutAntiforgeryReturns403()
    {
        var (pc, dbPath) = LocalTestHost.CreateTempSqliteConfig();
        try
        {
            await using var host = await LocalTestHost.StartAsync(browserCredentials: BuildCredentials(), persistenceConfig: pc);
            var (session, _) = await LoginAsync(host);
            using var noTokenClient = host.ClientWithCookie(session);
            using var r = await noTokenClient.PutAsJsonAsync("/api/browser/profile",
                new { displayName = "Injected" }, host.Deadline.Token);
            Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
        }
        finally { try { File.Delete(dbPath); } catch { } }
    }

    [Fact]
    public async Task ProfileEndpointAbsentWhenPersistenceNotConfigured()
    {
        await using var host = await LocalTestHost.StartAsync(browserCredentials: BuildCredentials());
        var (session, token) = await LoginAsync(host);
        using var client = host.BrowserClient(session, token);
        using var r = await client.GetAsync("/api/browser/profile", host.Deadline.Token);
        Assert.Equal(HttpStatusCode.NotFound, r.StatusCode);
    }

    [Fact]
    public async Task ProfileUpdatesArePersisted()
    {
        var (pc, dbPath) = LocalTestHost.CreateTempSqliteConfig();
        try
        {
            await using var host = await LocalTestHost.StartAsync(browserCredentials: BuildCredentials(), persistenceConfig: pc);
            var (session, token) = await LoginAsync(host);
            using var client = host.BrowserClient(session, token);
            await client.PutAsJsonAsync("/api/browser/profile", new { displayName = "Persistent" }, host.Deadline.Token);
            using var r2 = await client.GetAsync("/api/browser/profile", host.Deadline.Token);
            var body = await r2.Content.ReadFromJsonAsync<JsonElement>(host.Deadline.Token);
            Assert.Equal("Persistent", body.GetProperty("displayName").GetString());
        }
        finally { try { File.Delete(dbPath); } catch { } }
    }
}

