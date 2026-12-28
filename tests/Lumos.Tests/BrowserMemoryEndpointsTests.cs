using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Lumos.Cloud;

namespace Lumos.Tests;

/// <summary>Memory endpoint tests: auth, CRUD, suggestion workflow, search, export.</summary>
public sealed class BrowserMemoryEndpointsTests
{
    private const string TestPassword = "TestMemory_Task0404!";

    private static BrowserCredentials BuildCredentials()
    {
        var (salt, hash) = BrowserCredentials.HashPassword(TestPassword);
        var tmp = Path.Combine(Path.GetTempPath(), $"lumos-memory-test-{Guid.NewGuid():N}");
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

    // Auth enforcement -------------------------------------------------------

    [Fact]
    public async Task MemoryListRequiresAuthentication()
    {
        var (pc, dbPath) = LocalTestHost.CreateTempSqliteConfig();
        try
        {
            await using var host = await LocalTestHost.StartAsync(browserCredentials: BuildCredentials(), persistenceConfig: pc);
            using var client = host.AnonymousClient();
            using var r = await client.GetAsync("/api/browser/memory", host.Deadline.Token);
            Assert.Equal(HttpStatusCode.Unauthorized, r.StatusCode);
        }
        finally { try { File.Delete(dbPath); } catch { } }
    }

    [Fact]
    public async Task MemoryCreateWithoutAntiforgeryReturns403()
    {
        var (pc, dbPath) = LocalTestHost.CreateTempSqliteConfig();
        try
        {
            await using var host = await LocalTestHost.StartAsync(browserCredentials: BuildCredentials(), persistenceConfig: pc);
            var (session, _) = await LoginAsync(host);
            using var noTokenClient = host.ClientWithCookie(session);
            using var r = await noTokenClient.PostAsJsonAsync("/api/browser/memory",
                new { category = "fact", content = "injected" }, host.Deadline.Token);
            Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
        }
        finally { try { File.Delete(dbPath); } catch { } }
    }

    // CRUD -------------------------------------------------------------------

    [Fact]
    public async Task BrowserOwnerCanCreateMemoryRecord()
    {
        var (pc, dbPath) = LocalTestHost.CreateTempSqliteConfig();
        try
        {
            await using var host = await LocalTestHost.StartAsync(browserCredentials: BuildCredentials(), persistenceConfig: pc);
            var (session, token) = await LoginAsync(host);
            using var client = host.BrowserClient(session, token);
            using var r = await client.PostAsJsonAsync("/api/browser/memory",
                new { category = "preference", content = "I prefer dark mode" }, host.Deadline.Token);
            Assert.Equal(HttpStatusCode.Created, r.StatusCode);
            var body = await r.Content.ReadFromJsonAsync<JsonElement>(host.Deadline.Token);
            Assert.Equal("preference", body.GetProperty("category").GetString());
            Assert.Equal("I prefer dark mode", body.GetProperty("content").GetString());
            Assert.True(body.GetProperty("isOwnerConfirmed").GetBoolean());
        }
        finally { try { File.Delete(dbPath); } catch { } }
    }

    [Fact]
    public async Task BrowserOwnerCanListMemories()
    {
        var (pc, dbPath) = LocalTestHost.CreateTempSqliteConfig();
        try
        {
            await using var host = await LocalTestHost.StartAsync(browserCredentials: BuildCredentials(), persistenceConfig: pc);
            var (session, token) = await LoginAsync(host);
            using var client = host.BrowserClient(session, token);
            await client.PostAsJsonAsync("/api/browser/memory", new { category = "fact", content = "Alpha" }, host.Deadline.Token);
            await client.PostAsJsonAsync("/api/browser/memory", new { category = "fact", content = "Beta" }, host.Deadline.Token);
            using var r = await client.GetAsync("/api/browser/memory", host.Deadline.Token);
            Assert.Equal(HttpStatusCode.OK, r.StatusCode);
            var body = await r.Content.ReadFromJsonAsync<JsonElement>(host.Deadline.Token);
            Assert.True(body.GetProperty("totalCount").GetInt32() >= 2);
        }
        finally { try { File.Delete(dbPath); } catch { } }
    }

    [Fact]
    public async Task BrowserOwnerCanGetMemoryById()
    {
        var (pc, dbPath) = LocalTestHost.CreateTempSqliteConfig();
        try
        {
            await using var host = await LocalTestHost.StartAsync(browserCredentials: BuildCredentials(), persistenceConfig: pc);
            var (session, token) = await LoginAsync(host);
            using var client = host.BrowserClient(session, token);
            using var create = await client.PostAsJsonAsync("/api/browser/memory",
                new { category = "goal", content = "Learn F#" }, host.Deadline.Token);
            var created = await create.Content.ReadFromJsonAsync<JsonElement>(host.Deadline.Token);
            var id = created.GetProperty("id").GetGuid();
            using var r = await client.GetAsync($"/api/browser/memory/{id}", host.Deadline.Token);
            Assert.Equal(HttpStatusCode.OK, r.StatusCode);
            var body = await r.Content.ReadFromJsonAsync<JsonElement>(host.Deadline.Token);
            Assert.Equal("Learn F#", body.GetProperty("content").GetString());
        }
        finally { try { File.Delete(dbPath); } catch { } }
    }

    [Fact]
    public async Task MemoryGetUnknownIdReturns404()
    {
        var (pc, dbPath) = LocalTestHost.CreateTempSqliteConfig();
        try
        {
            await using var host = await LocalTestHost.StartAsync(browserCredentials: BuildCredentials(), persistenceConfig: pc);
            var (session, token) = await LoginAsync(host);
            using var client = host.BrowserClient(session, token);
            using var r = await client.GetAsync($"/api/browser/memory/{Guid.NewGuid()}", host.Deadline.Token);
            Assert.Equal(HttpStatusCode.NotFound, r.StatusCode);
        }
        finally { try { File.Delete(dbPath); } catch { } }
    }

    [Fact]
    public async Task BrowserOwnerCanDeleteMemory()
    {
        var (pc, dbPath) = LocalTestHost.CreateTempSqliteConfig();
        try
        {
            await using var host = await LocalTestHost.StartAsync(browserCredentials: BuildCredentials(), persistenceConfig: pc);
            var (session, token) = await LoginAsync(host);
            using var client = host.BrowserClient(session, token);
            using var create = await client.PostAsJsonAsync("/api/browser/memory",
                new { category = "fact", content = "Delete me" }, host.Deadline.Token);
            var created = await create.Content.ReadFromJsonAsync<JsonElement>(host.Deadline.Token);
            var id = created.GetProperty("id").GetGuid();
            using var del = await client.DeleteAsync($"/api/browser/memory/{id}", host.Deadline.Token);
            Assert.Equal(HttpStatusCode.NoContent, del.StatusCode);
            using var check = await client.GetAsync($"/api/browser/memory/{id}", host.Deadline.Token);
            Assert.Equal(HttpStatusCode.NotFound, check.StatusCode);
        }
        finally { try { File.Delete(dbPath); } catch { } }
    }

    [Fact]
    public async Task MemoryDeleteWithoutAntiforgeryReturns403()
    {
        var (pc, dbPath) = LocalTestHost.CreateTempSqliteConfig();
        try
        {
            await using var host = await LocalTestHost.StartAsync(browserCredentials: BuildCredentials(), persistenceConfig: pc);
            var (session, token) = await LoginAsync(host);
            using var client = host.BrowserClient(session, token);
            using var create = await client.PostAsJsonAsync("/api/browser/memory",
                new { category = "fact", content = "protected" }, host.Deadline.Token);
            var created = await create.Content.ReadFromJsonAsync<JsonElement>(host.Deadline.Token);
            var id = created.GetProperty("id").GetGuid();
            using var noTokenClient = host.ClientWithCookie(session);
            using var del = await noTokenClient.DeleteAsync($"/api/browser/memory/{id}", host.Deadline.Token);
            Assert.Equal(HttpStatusCode.Forbidden, del.StatusCode);
        }
        finally { try { File.Delete(dbPath); } catch { } }
    }

    // Memory search ----------------------------------------------------------

    [Fact]
    public async Task MemorySearchByKeyword()
    {
        var (pc, dbPath) = LocalTestHost.CreateTempSqliteConfig();
        try
        {
            await using var host = await LocalTestHost.StartAsync(browserCredentials: BuildCredentials(), persistenceConfig: pc);
            var (session, token) = await LoginAsync(host);
            using var client = host.BrowserClient(session, token);
            await client.PostAsJsonAsync("/api/browser/memory", new { category = "fact", content = "Owner loves TypeScript" }, host.Deadline.Token);
            using var r = await client.GetAsync("/api/browser/memory/search?q=TypeScript", host.Deadline.Token);
            Assert.Equal(HttpStatusCode.OK, r.StatusCode);
            var body = await r.Content.ReadFromJsonAsync<JsonElement>(host.Deadline.Token);
            Assert.Equal(JsonValueKind.Array, body.ValueKind);
            Assert.True(body.GetArrayLength() >= 1);
        }
        finally { try { File.Delete(dbPath); } catch { } }
    }

    // Memory count -----------------------------------------------------------

    [Fact]
    public async Task MemoryCountEndpointReturnsCount()
    {
        var (pc, dbPath) = LocalTestHost.CreateTempSqliteConfig();
        try
        {
            await using var host = await LocalTestHost.StartAsync(browserCredentials: BuildCredentials(), persistenceConfig: pc);
            var (session, token) = await LoginAsync(host);
            using var client = host.BrowserClient(session, token);
            await client.PostAsJsonAsync("/api/browser/memory", new { category = "fact", content = "Count test" }, host.Deadline.Token);
            using var r = await client.GetAsync("/api/browser/memory/count", host.Deadline.Token);
            Assert.Equal(HttpStatusCode.OK, r.StatusCode);
            var body = await r.Content.ReadFromJsonAsync<JsonElement>(host.Deadline.Token);
            Assert.True(body.GetProperty("count").GetInt32() >= 1);
        }
        finally { try { File.Delete(dbPath); } catch { } }
    }

    // Memory endpoints absent without persistence ----------------------------

    [Fact]
    public async Task MemoryEndpointsAbsentWhenPersistenceNotConfigured()
    {
        await using var host = await LocalTestHost.StartAsync(browserCredentials: BuildCredentials());
        var (session, token) = await LoginAsync(host);
        using var client = host.BrowserClient(session, token);
        using var r = await client.GetAsync("/api/browser/memory", host.Deadline.Token);
        Assert.Equal(HttpStatusCode.NotFound, r.StatusCode);
    }
}

