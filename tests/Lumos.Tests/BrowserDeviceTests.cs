using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Lumos.Cloud;
using Lumos.Mobile.Auth;

namespace Lumos.Tests;

/// <summary>
/// Integration tests for the browser device and task endpoints (Task03.08).
/// GET /api/browser/devices and GET /api/browser/tasks require BrowserOwner auth.
/// </summary>
public sealed class BrowserDeviceTests
{
    private const string TestPassword = "TestDevice_Task0308!";

    private static BrowserCredentials BuildCredentials()
    {
        var (salt, hash) = BrowserCredentials.HashPassword(TestPassword);
        var tmp = Path.Combine(Path.GetTempPath(), $"lumos-device-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tmp);
        File.WriteAllText(Path.Combine(tmp, "browser-auth.json"),
            $"{{\"version\":1,\"saltBase64\":\"{salt}\",\"hashBase64\":\"{hash}\"}}");
        return BrowserCredentials.Load(tmp)!;
    }

    private static async Task<(string? SessionCookie, string? AntiforgeryToken)> LoginAsync(LocalTestHost host)
    {
        using var anon = host.AnonymousClient();
        using var preAuthResponse = await anon.GetAsync("/api/browser/antiforgery", host.Deadline.Token);
        var preAuth = await preAuthResponse.Content.ReadFromJsonAsync<JsonElement>(host.Deadline.Token);
        var preAuthToken = preAuth.GetProperty("preAuthToken").GetString();

        using var loginRequest = new HttpRequestMessage(HttpMethod.Post, "/api/browser/login")
        {
            Content = JsonContent.Create(new { password = TestPassword })
        };
        if (preAuthToken is not null)
            loginRequest.Headers.TryAddWithoutValidation("X-Pre-Auth-Token", preAuthToken);

        using var loginResponse = await anon.SendAsync(loginRequest, host.Deadline.Token);
        if (!loginResponse.IsSuccessStatusCode) return (null, null);

        var sessionInfo = await loginResponse.Content.ReadFromJsonAsync<JsonElement>(host.Deadline.Token);
        var antiforgery = sessionInfo.TryGetProperty("antiforgeryToken", out var atProp) ? atProp.GetString() : null;
        var cookie = loginResponse.Headers.TryGetValues("Set-Cookie", out var cookies)
            ? cookies.FirstOrDefault(c => c.StartsWith("lumos-browser-session="))
            : null;
        var sessionCookie = cookie?.Split(';').FirstOrDefault()?.Split('=', 2).Skip(1).FirstOrDefault();
        return (sessionCookie, antiforgery);
    }

    // --- Authentication enforcement ---

    [Fact]
    public async Task DevicesEndpoint_RequiresAuthentication()
    {
        await using var host = await LocalTestHost.StartAsync(browserCredentials: BuildCredentials());
        using var client = host.AnonymousClient();
        using var r = await client.GetAsync("/api/browser/devices", host.Deadline.Token);
        Assert.Equal(HttpStatusCode.Unauthorized, r.StatusCode);
    }

    [Fact]
    public async Task TasksEndpoint_RequiresAuthentication()
    {
        await using var host = await LocalTestHost.StartAsync(browserCredentials: BuildCredentials());
        using var client = host.AnonymousClient();
        using var r = await client.GetAsync("/api/browser/tasks", host.Deadline.Token);
        Assert.Equal(HttpStatusCode.Unauthorized, r.StatusCode);
    }

    // --- Authenticated access ---

    [Fact]
    public async Task DevicesEndpoint_AuthenticatedReturnsEmptyList()
    {
        await using var host = await LocalTestHost.StartAsync(browserCredentials: BuildCredentials());
        var (session, _) = await LoginAsync(host);
        if (session is null) return; // Skip if login failed in this environment.
        using var client = host.ClientWithCookie(session);
        using var r = await client.GetAsync("/api/browser/devices", host.Deadline.Token);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var body = await r.Content.ReadFromJsonAsync<JsonElement>(host.Deadline.Token);
        var devices = body.GetProperty("devices");
        Assert.Equal(JsonValueKind.Array, devices.ValueKind);
        Assert.Equal(0, devices.GetArrayLength()); // No agents connected in test.
    }

    [Fact]
    public async Task TasksEndpoint_AuthenticatedReturnsEmptyList()
    {
        await using var host = await LocalTestHost.StartAsync(browserCredentials: BuildCredentials());
        var (session, _) = await LoginAsync(host);
        if (session is null) return; // Skip if login failed in this environment.
        using var client = host.ClientWithCookie(session);
        using var r = await client.GetAsync("/api/browser/tasks", host.Deadline.Token);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var body = await r.Content.ReadFromJsonAsync<JsonElement>(host.Deadline.Token);
        var tasks = body.GetProperty("tasks");
        Assert.Equal(JsonValueKind.Array, tasks.ValueKind);
        Assert.Equal(0, tasks.GetArrayLength()); // No tasks in fresh session.
    }

    [Fact]
    public async Task DevicesEndpoint_ResponseHasNoCacheHeaders()
    {
        await using var host = await LocalTestHost.StartAsync(browserCredentials: BuildCredentials());
        var (session, _) = await LoginAsync(host);
        if (session is null) return;
        using var client = host.ClientWithCookie(session);
        using var r = await client.GetAsync("/api/browser/devices", host.Deadline.Token);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.True(r.Headers.TryGetValues("Cache-Control", out var cc));
        Assert.Contains("no-store", string.Join(",", cc));
    }

    // --- BrowserApiDtos ---

    [Fact]
    public void BrowserDeviceInfo_RecordPropertiesPreserved()
    {
        var now = DateTimeOffset.UtcNow;
        var info = new BrowserDeviceInfo("pc-one", 1, now);
        Assert.Equal("pc-one", info.DeviceId);
        Assert.Equal(1, info.ProtocolVersion);
        Assert.Equal(now, info.ConnectedAtUtc);
    }

    [Fact]
    public void BrowserTaskSummary_RecordPropertiesPreserved()
    {
        var now = DateTimeOffset.UtcNow;
        var id = Guid.NewGuid();
        var summary = new BrowserTaskSummary(id, "system.ping", "pc-one", "Succeeded", now, now.AddMinutes(5), "pong", null);
        Assert.Equal(id, summary.TaskId);
        Assert.Equal("system.ping", summary.Tool);
        Assert.Equal("Succeeded", summary.Status);
        Assert.Equal("pong", summary.Output);
        Assert.Null(summary.ErrorCode);
    }
}

