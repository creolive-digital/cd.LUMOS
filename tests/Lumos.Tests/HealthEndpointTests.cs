using System.Net;
using System.Net.Http.Headers;
using Lumos.Cloud;

namespace Lumos.Tests;

/// <summary>Integration tests for /health/* endpoints.</summary>
public sealed class HealthEndpointTests : IAsyncDisposable
{
    private LocalTestHost? _host;

    public async ValueTask DisposeAsync()
    {
        if (_host is not null) await _host.DisposeAsync();
    }

    private async Task<LocalTestHost> StartHostAsync()
    {
        _host = await LocalTestHost.StartAsync(enableBrowserTls: false);
        return _host;
    }

    // ---- /health/live ----

    [Fact]
    public async Task HealthLive_Anonymous_Returns200()
    {
        var host = await StartHostAsync();
        using var client = new HttpClient(LocalTestHost.Handler()) { BaseAddress = host.Address };
        var response = await client.GetAsync("/health/live");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task HealthLive_ReturnsAliveStatus()
    {
        var host = await StartHostAsync();
        using var client = new HttpClient(LocalTestHost.Handler()) { BaseAddress = host.Address };
        var json = await client.GetStringAsync("/health/live");
        Assert.Contains("alive", json);
    }

    // ---- /health/ready ----

    [Fact]
    public async Task HealthReady_Anonymous_Returns200()
    {
        var host = await StartHostAsync();
        using var client = new HttpClient(LocalTestHost.Handler()) { BaseAddress = host.Address };
        var response = await client.GetAsync("/health/ready");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    // ---- /health/status (Owner auth required) ----

    [Fact]
    public async Task HealthStatus_NoAuth_Returns401()
    {
        var host = await StartHostAsync();
        using var client = new HttpClient(LocalTestHost.Handler()) { BaseAddress = host.Address };
        var response = await client.GetAsync("/health/status");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task HealthStatus_WrongToken_Returns401()
    {
        var host = await StartHostAsync();
        using var client = new HttpClient(LocalTestHost.Handler()) { BaseAddress = host.Address };
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "wrong-token");
        var response = await client.GetAsync("/health/status");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task HealthStatus_OwnerAuth_Returns200()
    {
        var host = await StartHostAsync();
        var response = await host.Owner.GetAsync("/health/status");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task HealthStatus_ContainsVersionAndPersistence()
    {
        var host = await StartHostAsync();
        var json = await host.Owner.GetStringAsync("/health/status");
        Assert.Contains("version", json);
        Assert.Contains("persistenceEnabled", json);
        Assert.Contains("activeAgents", json);
    }

    // ---- /health/db (Owner auth required) ----

    [Fact]
    public async Task HealthDb_NoAuth_Returns401()
    {
        var host = await StartHostAsync();
        using var client = new HttpClient(LocalTestHost.Handler()) { BaseAddress = host.Address };
        var response = await client.GetAsync("/health/db");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task HealthDb_NoPersistence_ReturnsSkipped()
    {
        // No persistenceConfig → "skipped"
        var host = await StartHostAsync();
        var json = await host.Owner.GetStringAsync("/health/db");
        Assert.Contains("skipped", json);
    }

    // ---- Security headers on health responses ----

    [Fact]
    public async Task HealthLive_HasSecurityHeaders()
    {
        var host = await StartHostAsync();
        using var client = new HttpClient(LocalTestHost.Handler()) { BaseAddress = host.Address };
        var response = await client.GetAsync("/health/live");
        Assert.True(response.Headers.Contains("X-Content-Type-Options") ||
                    response.Content.Headers.Contains("X-Content-Type-Options"));
    }
}
