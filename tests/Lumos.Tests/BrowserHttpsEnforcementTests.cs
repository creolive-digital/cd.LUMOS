using System.Net;
using System.Net.Http.Json;
using Lumos.Cloud;

namespace Lumos.Tests;

/// <summary>Verifies that browser surface endpoints and WASM static paths are blocked on the HTTP port when browserPort > 0.</summary>
public sealed class BrowserHttpsEnforcementTests
{
    private static BrowserCredentials BuildCredentials()
    {
        const string password = "TestEnforcement_Task0302!";
        var (salt, hash) = BrowserCredentials.HashPassword(password);
        var tmp = Path.Combine(Path.GetTempPath(), $"lumos-enforce-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tmp);
        File.WriteAllText(Path.Combine(tmp, "browser-auth.json"),
            $"{{\"version\":1,\"saltBase64\":\"{salt}\",\"hashBase64\":\"{hash}\"}}");
        return BrowserCredentials.Load(tmp)!;
    }

    /// <summary>GET /api/browser/session on HTTP port returns 403 when browserPort is configured.</summary>
    [Fact]
    public async Task BrowserSessionBlockedOnHttpWhenBrowserPortConfigured()
    {
        // browserPort = 9999 activates the enforcement middleware; no actual HTTPS listener is added
        // (no dev cert in test environment), so the HTTP port is the only listener.
        // All browser surface requests on HTTP must return 403.
        await using var host = await LocalTestHost.StartAsync(
            browserCredentials: BuildCredentials(), browserPort: 9999);
        using var client = host.AnonymousClient();
        using var r = await client.GetAsync("/api/browser/session", host.Deadline.Token);
        Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
    }

    /// <summary>POST /api/browser/login on HTTP port returns 403 when browserPort is configured.</summary>
    [Fact]
    public async Task BrowserLoginBlockedOnHttpWhenBrowserPortConfigured()
    {
        await using var host = await LocalTestHost.StartAsync(
            browserCredentials: BuildCredentials(), browserPort: 9999);
        using var client = host.AnonymousClient();
        using var r = await client.PostAsJsonAsync("/api/browser/login",
            new { password = "whatever" }, host.Deadline.Token);
        Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
    }

    /// <summary>GET /api/browser/conversations on HTTP port returns 403 when browserPort is configured.</summary>
    [Fact]
    public async Task BrowserConversationsBlockedOnHttpWhenBrowserPortConfigured()
    {
        await using var host = await LocalTestHost.StartAsync(
            browserCredentials: BuildCredentials(), browserPort: 9999);
        using var client = host.AnonymousClient();
        using var r = await client.GetAsync("/api/browser/conversations", host.Deadline.Token);
        Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
    }

    /// <summary>GET /api/browser/antiforgery on HTTP port returns 403 when browserPort is configured.</summary>
    [Fact]
    public async Task PreAuthBlockedOnHttpWhenBrowserPortConfigured()
    {
        await using var host = await LocalTestHost.StartAsync(
            browserCredentials: BuildCredentials(), browserPort: 9999);
        using var client = host.AnonymousClient();
        using var r = await client.GetAsync("/api/browser/antiforgery", host.Deadline.Token);
        Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
    }

    /// <summary>Owner HTTP API endpoints (/api/agents, /api/tasks) are unaffected by browser port configuration.</summary>
    [Fact]
    public async Task OwnerApiUnaffectedByBrowserPortConfiguration()
    {
        await using var host = await LocalTestHost.StartAsync(
            browserCredentials: BuildCredentials(), browserPort: 9999);
        using var ownerClient = host.Client(LocalTestHost.OwnerToken);
        using var r = await ownerClient.GetAsync("/api/agents", host.Deadline.Token);
        // Owner API still accessible on HTTP port — returns 200 (empty list).
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
    }

    /// <summary>Browser endpoints remain accessible (not 403) when browserPort is 0 (HTTPS not configured).</summary>
    [Fact]
    public async Task BrowserEndpointsAccessibleWhenBrowserPortIsZero()
    {
        await using var host = await LocalTestHost.StartAsync(browserCredentials: BuildCredentials());
        using var client = host.AnonymousClient();
        using var r = await client.GetAsync("/api/browser/session", host.Deadline.Token);
        // Not a 403 — HTTPS enforcement is inactive when browserPort = 0.
        Assert.NotEqual(HttpStatusCode.Forbidden, r.StatusCode);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
    }
}
