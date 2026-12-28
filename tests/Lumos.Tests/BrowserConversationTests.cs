using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Lumos.Cloud;

namespace Lumos.Tests;

/// <summary>Real loopback browser conversation endpoints: auth enforcement, antiforgery, CRUD and isolation.</summary>
public sealed class BrowserConversationTests
{
    private const string TestPassword = "TestConversation_Task0302!";

    private static BrowserCredentials BuildCredentials()
    {
        var (salt, hash) = BrowserCredentials.HashPassword(TestPassword);
        var tmp = Path.Combine(Path.GetTempPath(), $"lumos-conv-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tmp);
        File.WriteAllText(Path.Combine(tmp, "browser-auth.json"),
            $"{{\"version\":1,\"saltBase64\":\"{salt}\",\"hashBase64\":\"{hash}\"}}");
        return BrowserCredentials.Load(tmp)!;
    }

    /// <summary>Unauthenticated GET /api/browser/conversations returns 401 (no cookie).</summary>
    [Fact]
    public async Task ConversationListRequiresAuthentication()
    {
        await using var host = await LocalTestHost.StartAsync(browserCredentials: BuildCredentials());
        using var client = host.AnonymousClient();
        using var r = await client.GetAsync("/api/browser/conversations", host.Deadline.Token);
        Assert.Equal(HttpStatusCode.Unauthorized, r.StatusCode);
    }

    /// <summary>POST to create a conversation without antiforgery header returns 403.</summary>
    [Fact]
    public async Task CreateConversationWithoutAntiforgeryReturns403()
    {
        await using var host = await LocalTestHost.StartAsync(browserCredentials: BuildCredentials());
        var (session, _) = await LoginAsync(host);
        Assert.NotNull(session);
        using var noTokenClient = host.ClientWithCookie(session);
        using var r = await noTokenClient.PostAsJsonAsync("/api/browser/conversations",
            new { }, host.Deadline.Token);
        Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
    }

    /// <summary>Authenticated browser owner can create a conversation; response has a valid conversation ID.</summary>
    [Fact]
    public async Task BrowserOwnerCanCreateConversation()
    {
        await using var host = await LocalTestHost.StartAsync(browserCredentials: BuildCredentials());
        var (session, token) = await LoginAsync(host);
        Assert.NotNull(session); Assert.NotNull(token);
        using var client = host.BrowserClient(session, token);
        using var r = await client.PostAsJsonAsync("/api/browser/conversations",
            new { }, host.Deadline.Token);
        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        var body = await r.Content.ReadFromJsonAsync<JsonElement>(host.Deadline.Token);
        var id = body.GetProperty("session").GetProperty("conversationId").GetGuid();
        Assert.NotEqual(Guid.Empty, id);
    }

    /// <summary>GET /api/browser/conversations lists created sessions (bounded collection).</summary>
    [Fact]
    public async Task BrowserOwnerCanListConversations()
    {
        await using var host = await LocalTestHost.StartAsync(browserCredentials: BuildCredentials());
        var (session, token) = await LoginAsync(host);
        Assert.NotNull(session); Assert.NotNull(token);
        using var client = host.BrowserClient(session, token);
        await client.PostAsJsonAsync("/api/browser/conversations", new { }, host.Deadline.Token);
        using var r = await client.GetAsync("/api/browser/conversations", host.Deadline.Token);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var body = await r.Content.ReadFromJsonAsync<JsonElement>(host.Deadline.Token);
        var count = body.GetProperty("conversations").GetArrayLength();
        Assert.True(count >= 1, $"Expected at least one conversation, got {count}");
    }

    /// <summary>GET by ID returns the conversation after creation.</summary>
    [Fact]
    public async Task BrowserOwnerCanGetConversationById()
    {
        await using var host = await LocalTestHost.StartAsync(browserCredentials: BuildCredentials());
        var (session, token) = await LoginAsync(host);
        Assert.NotNull(session); Assert.NotNull(token);
        using var client = host.BrowserClient(session, token);
        using var create = await client.PostAsJsonAsync("/api/browser/conversations",
            new { }, host.Deadline.Token);
        var createBody = await create.Content.ReadFromJsonAsync<JsonElement>(host.Deadline.Token);
        var id = createBody.GetProperty("session").GetProperty("conversationId").GetGuid();
        using var r = await client.GetAsync($"/api/browser/conversations/{id}", host.Deadline.Token);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
    }

    /// <summary>GET by unknown ID returns 404.</summary>
    [Fact]
    public async Task GetUnknownConversationReturns404()
    {
        await using var host = await LocalTestHost.StartAsync(browserCredentials: BuildCredentials());
        var (session, token) = await LoginAsync(host);
        Assert.NotNull(session); Assert.NotNull(token);
        using var client = host.BrowserClient(session, token);
        using var r = await client.GetAsync($"/api/browser/conversations/{Guid.NewGuid()}", host.Deadline.Token);
        Assert.Equal(HttpStatusCode.NotFound, r.StatusCode);
    }

    /// <summary>DELETE without antiforgery header returns 403.</summary>
    [Fact]
    public async Task DeleteConversationWithoutAntiforgeryReturns403()
    {
        await using var host = await LocalTestHost.StartAsync(browserCredentials: BuildCredentials());
        var (session, token) = await LoginAsync(host);
        Assert.NotNull(session); Assert.NotNull(token);
        using var client = host.BrowserClient(session, token);
        using var create = await client.PostAsJsonAsync("/api/browser/conversations",
            new { }, host.Deadline.Token);
        var body = await create.Content.ReadFromJsonAsync<JsonElement>(host.Deadline.Token);
        var id = body.GetProperty("session").GetProperty("conversationId").GetGuid();
        // Delete with cookie but no antiforgery token.
        using var noTokenClient = host.ClientWithCookie(session);
        using var r = await noTokenClient.DeleteAsync($"/api/browser/conversations/{id}", host.Deadline.Token);
        Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
    }

    /// <summary>DELETE with valid antiforgery removes the conversation.</summary>
    [Fact]
    public async Task BrowserOwnerCanDeleteConversationWithValidToken()
    {
        await using var host = await LocalTestHost.StartAsync(browserCredentials: BuildCredentials());
        var (session, token) = await LoginAsync(host);
        Assert.NotNull(session); Assert.NotNull(token);
        using var client = host.BrowserClient(session, token);
        using var create = await client.PostAsJsonAsync("/api/browser/conversations",
            new { }, host.Deadline.Token);
        var body = await create.Content.ReadFromJsonAsync<JsonElement>(host.Deadline.Token);
        var id = body.GetProperty("session").GetProperty("conversationId").GetGuid();
        using var r = await client.DeleteAsync($"/api/browser/conversations/{id}", host.Deadline.Token);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        // After delete, GET returns 404.
        using var check = await client.GetAsync($"/api/browser/conversations/{id}", host.Deadline.Token);
        Assert.Equal(HttpStatusCode.NotFound, check.StatusCode);
    }

    /// <summary>GET /api/browser/providers/health requires BrowserOwner; returns provider configuration status.</summary>
    [Fact]
    public async Task BrowserOwnerCanReadProviderHealth()
    {
        await using var host = await LocalTestHost.StartAsync(browserCredentials: BuildCredentials());
        var (session, token) = await LoginAsync(host);
        Assert.NotNull(session); Assert.NotNull(token);
        using var client = host.BrowserClient(session, token);
        using var r = await client.GetAsync("/api/browser/providers/health", host.Deadline.Token);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var body = await r.Content.ReadFromJsonAsync<JsonElement>(host.Deadline.Token);
        Assert.True(body.TryGetProperty("configurationStatus", out _), "Response must include configurationStatus.");
    }

    /// <summary>GET /api/browser/tools returns allowed tool definitions without credentials.</summary>
    [Fact]
    public async Task BrowserOwnerCanDiscoverTools()
    {
        await using var host = await LocalTestHost.StartAsync(browserCredentials: BuildCredentials());
        var (session, token) = await LoginAsync(host);
        Assert.NotNull(session); Assert.NotNull(token);
        using var client = host.BrowserClient(session, token);
        using var r = await client.GetAsync("/api/browser/tools", host.Deadline.Token);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var body = await r.Content.ReadFromJsonAsync<JsonElement>(host.Deadline.Token);
        Assert.Equal(JsonValueKind.Array, body.ValueKind);
    }

    /// <summary>Conversations from one browser session cannot be read by an owner bearer token.</summary>
    [Fact]
    public async Task OwnerBearerCannotReadBrowserConversations()
    {
        await using var host = await LocalTestHost.StartAsync(browserCredentials: BuildCredentials());
        using var ownerClient = host.Client(LocalTestHost.OwnerToken);
        using var r = await ownerClient.GetAsync("/api/browser/conversations", host.Deadline.Token);
        // BrowserOwner policy uses "Browser" scheme; bearer token doesn't satisfy it → 401.
        Assert.Equal(HttpStatusCode.Unauthorized, r.StatusCode);
    }

    // ---- helpers ----

    private static async Task<(string? Session, string? Token)> LoginAsync(LocalTestHost host)
    {
        using var anon = host.AnonymousClient();
        using var response = await anon.PostBrowserLoginAsync("/api/browser/login",
            new { password = TestPassword }, host.Deadline.Token);
        if (!response.IsSuccessStatusCode) return (null, null);
        var cookie = response.Headers.TryGetValues("Set-Cookie", out var cookies)
            ? cookies.FirstOrDefault(c => c.StartsWith("lumos-session=", StringComparison.OrdinalIgnoreCase))
            : null;
        if (cookie is null) return (null, null);
        var cookieValue = cookie.Split(';')[0].Split('=', 2)[1];
        var body = await response.Content.ReadFromJsonAsync<SessionBody>(host.Deadline.Token);
        return (cookieValue, body?.AntiforgeryToken);
    }

    private sealed record SessionBody(bool IsAuthenticated, string? AntiforgeryToken);
}
