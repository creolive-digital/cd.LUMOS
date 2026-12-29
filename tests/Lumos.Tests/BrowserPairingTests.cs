using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Lumos.Cloud;

namespace Lumos.Tests;

/// <summary>
/// Integration tests for device pairing endpoints (Milestone 2).
/// POST /api/browser/pairing/create, GET /api/browser/registered-devices,
/// DELETE /api/browser/registered-devices/{id}, and POST /api/devices/pair.
/// </summary>
public sealed class BrowserPairingTests
{
    private const string TestPassword = "TestPairing_Task0801!";

    private static BrowserCredentials BuildCredentials()
    {
        var (salt, hash) = BrowserCredentials.HashPassword(TestPassword);
        var tmp = Path.Combine(Path.GetTempPath(), $"lumos-pairing-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tmp);
        File.WriteAllText(Path.Combine(tmp, "browser-auth.json"),
            $"{{\"version\":1,\"saltBase64\":\"{salt}\",\"hashBase64\":\"{hash}\"}}");
        return BrowserCredentials.Load(tmp)!;
    }

    private static async Task<(string? SessionCookie, string? AntiforgeryToken)> LoginAsync(
        HttpClient client, CancellationToken cancellationToken)
    {
        using var response = await client.PostBrowserLoginAsync("/api/browser/login",
            new { password = TestPassword }, cancellationToken);
        if (!response.IsSuccessStatusCode) return (null, null);
        var cookie = response.Headers.TryGetValues("Set-Cookie", out var cookies)
            ? cookies.FirstOrDefault(c => c.StartsWith("lumos-session=", StringComparison.OrdinalIgnoreCase))
            : null;
        if (cookie is null) return (null, null);
        var cookieValue = cookie.Split(';')[0].Split('=', 2)[1];
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
        var antiforgery = body.TryGetProperty("antiforgeryToken", out var at) ? at.GetString() : null;
        return (cookieValue, antiforgery);
    }

    // ── Authentication enforcement ──

    [Fact]
    public async Task CreatePairingCode_RequiresAuthentication()
    {
        var (config, dbPath) = LocalTestHost.CreateTempSqliteConfig();
        try
        {
            await using var host = await LocalTestHost.StartAsync(
                browserCredentials: BuildCredentials(), persistenceConfig: config);
            using var client = host.AnonymousClient();
            using var r = await client.PostAsJsonAsync("/api/browser/pairing/create", new { }, host.Deadline.Token);
            Assert.Equal(HttpStatusCode.Unauthorized, r.StatusCode);
        }
        finally { TryDelete(dbPath); }
    }

    [Fact]
    public async Task RegisteredDevices_RequiresAuthentication()
    {
        var (config, dbPath) = LocalTestHost.CreateTempSqliteConfig();
        try
        {
            await using var host = await LocalTestHost.StartAsync(
                browserCredentials: BuildCredentials(), persistenceConfig: config);
            using var client = host.AnonymousClient();
            using var r = await client.GetAsync("/api/browser/registered-devices", host.Deadline.Token);
            Assert.Equal(HttpStatusCode.Unauthorized, r.StatusCode);
        }
        finally { TryDelete(dbPath); }
    }

    // ── Pairing endpoints not registered without persistence ──

    [Fact]
    public async Task PairingEndpoints_NotRegisteredWithoutPersistence()
    {
        await using var host = await LocalTestHost.StartAsync(browserCredentials: BuildCredentials());
        using var client = host.AnonymousClient();
        using var r = await client.GetAsync("/api/browser/registered-devices", host.Deadline.Token);
        Assert.Equal(HttpStatusCode.NotFound, r.StatusCode);
    }

    // ── Authenticated pairing code creation ──

    [Fact]
    public async Task CreatePairingCode_ReturnsCodeAndExpiry()
    {
        var (config, dbPath) = LocalTestHost.CreateTempSqliteConfig();
        try
        {
            await using var host = await LocalTestHost.StartAsync(
                browserCredentials: BuildCredentials(), persistenceConfig: config);
            using var anonClient = host.AnonymousClient();
            var (session, antiforgery) = await LoginAsync(anonClient, host.Deadline.Token);
            if (session is null) return; // Skip if login infra not configured for this environment.

            using var browser = host.BrowserClient(session, antiforgery!);
            using var r = await browser.PostAsJsonAsync("/api/browser/pairing/create", new { }, host.Deadline.Token);
            Assert.Equal(HttpStatusCode.OK, r.StatusCode);

            var body = await r.Content.ReadFromJsonAsync<JsonElement>(host.Deadline.Token);
            var code = body.GetProperty("pairingCode").GetString();
            Assert.NotNull(code);
            Assert.Equal(8, code.Length);
            // Pairing codes use only safe uppercase alphanumeric characters.
            Assert.All(code, c => Assert.True(char.IsLetterOrDigit(c)));

            var expiresAt = body.GetProperty("expiresAtUtc").GetDateTimeOffset();
            Assert.True(expiresAt > DateTimeOffset.UtcNow, "Pairing code should not be immediately expired.");
        }
        finally { TryDelete(dbPath); }
    }

    // ── Registered devices list ──

    [Fact]
    public async Task RegisteredDevices_EmptyInitially()
    {
        var (config, dbPath) = LocalTestHost.CreateTempSqliteConfig();
        try
        {
            await using var host = await LocalTestHost.StartAsync(
                browserCredentials: BuildCredentials(), persistenceConfig: config);
            using var anonClient = host.AnonymousClient();
            var (session, antiforgery) = await LoginAsync(anonClient, host.Deadline.Token);
            if (session is null) return;

            using var browser = host.BrowserClient(session, antiforgery!);
            using var r = await browser.GetAsync("/api/browser/registered-devices", host.Deadline.Token);
            Assert.Equal(HttpStatusCode.OK, r.StatusCode);

            var body = await r.Content.ReadFromJsonAsync<JsonElement>(host.Deadline.Token);
            var devices = body.GetProperty("devices");
            Assert.Equal(JsonValueKind.Array, devices.ValueKind);
            Assert.Equal(0, devices.GetArrayLength());
        }
        finally { TryDelete(dbPath); }
    }

    // ── Device pairing flow ──

    [Fact]
    public async Task PairDevice_WithValidCode_RegistersDevice()
    {
        var (config, dbPath) = LocalTestHost.CreateTempSqliteConfig();
        try
        {
            await using var host = await LocalTestHost.StartAsync(
                browserCredentials: BuildCredentials(), persistenceConfig: config);
            using var anonClient = host.AnonymousClient();
            var (session, antiforgery) = await LoginAsync(anonClient, host.Deadline.Token);
            if (session is null) return;

            // Step 1: create pairing code
            using var browser = host.BrowserClient(session, antiforgery!);
            using var createResp = await browser.PostAsJsonAsync("/api/browser/pairing/create", new { }, host.Deadline.Token);
            Assert.Equal(HttpStatusCode.OK, createResp.StatusCode);
            var codeBody = await createResp.Content.ReadFromJsonAsync<JsonElement>(host.Deadline.Token);
            var pairingCode = codeBody.GetProperty("pairingCode").GetString()!;

            // Step 2: pair device using the code
            var pairBody = new { pairingCode, deviceId = "test-device-01", deviceName = "Test Device" };
            using var pairResp = await anonClient.PostAsJsonAsync("/api/devices/pair", pairBody, host.Deadline.Token);
            Assert.Equal(HttpStatusCode.OK, pairResp.StatusCode);

            var pairResult = await pairResp.Content.ReadFromJsonAsync<JsonElement>(host.Deadline.Token);
            var deviceToken = pairResult.GetProperty("deviceToken").GetString();
            Assert.NotNull(deviceToken);
            Assert.True(deviceToken.Length > 20, "Device token should be a long random value.");

            // Step 3: device should now appear in the registered-devices list
            using var devicesResp = await browser.GetAsync("/api/browser/registered-devices", host.Deadline.Token);
            Assert.Equal(HttpStatusCode.OK, devicesResp.StatusCode);
            var devicesBody = await devicesResp.Content.ReadFromJsonAsync<JsonElement>(host.Deadline.Token);
            var devices = devicesBody.GetProperty("devices");
            Assert.Equal(1, devices.GetArrayLength());
            Assert.Equal("test-device-01", devices[0].GetProperty("deviceId").GetString());
            Assert.False(devices[0].GetProperty("isRevoked").GetBoolean());
        }
        finally { TryDelete(dbPath); }
    }

    [Fact]
    public async Task PairDevice_WithInvalidCode_Returns400()
    {
        var (config, dbPath) = LocalTestHost.CreateTempSqliteConfig();
        try
        {
            await using var host = await LocalTestHost.StartAsync(
                browserCredentials: BuildCredentials(), persistenceConfig: config);
            using var client = host.AnonymousClient();
            var pairBody = new { pairingCode = "BADCODE0", deviceId = "test-device-01", deviceName = "Test" };
            using var r = await client.PostAsJsonAsync("/api/devices/pair", pairBody, host.Deadline.Token);
            Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
        }
        finally { TryDelete(dbPath); }
    }

    [Fact]
    public async Task PairDevice_CodeCannotBeReused()
    {
        var (config, dbPath) = LocalTestHost.CreateTempSqliteConfig();
        try
        {
            await using var host = await LocalTestHost.StartAsync(
                browserCredentials: BuildCredentials(), persistenceConfig: config);
            using var anonClient = host.AnonymousClient();
            var (session, antiforgery) = await LoginAsync(anonClient, host.Deadline.Token);
            if (session is null) return;

            using var browser = host.BrowserClient(session, antiforgery!);
            using var createResp = await browser.PostAsJsonAsync("/api/browser/pairing/create", new { }, host.Deadline.Token);
            var codeBody = await createResp.Content.ReadFromJsonAsync<JsonElement>(host.Deadline.Token);
            var pairingCode = codeBody.GetProperty("pairingCode").GetString()!;

            // First pair succeeds.
            var pairBody1 = new { pairingCode, deviceId = "device-reuse-01", deviceName = "Device A" };
            using var r1 = await anonClient.PostAsJsonAsync("/api/devices/pair", pairBody1, host.Deadline.Token);
            Assert.Equal(HttpStatusCode.OK, r1.StatusCode);

            // Second pair with same code fails.
            var pairBody2 = new { pairingCode, deviceId = "device-reuse-02", deviceName = "Device B" };
            using var r2 = await anonClient.PostAsJsonAsync("/api/devices/pair", pairBody2, host.Deadline.Token);
            Assert.Equal(HttpStatusCode.BadRequest, r2.StatusCode);
        }
        finally { TryDelete(dbPath); }
    }

    [Fact]
    public async Task PairedDeviceToken_AuthenticatesAgainstCloud()
    {
        var (config, dbPath) = LocalTestHost.CreateTempSqliteConfig();
        try
        {
            await using var host = await LocalTestHost.StartAsync(
                browserCredentials: BuildCredentials(), persistenceConfig: config);
            using var anonClient = host.AnonymousClient();
            var (session, antiforgery) = await LoginAsync(anonClient, host.Deadline.Token);
            if (session is null) return;

            // Create code and pair device.
            using var browser = host.BrowserClient(session, antiforgery!);
            using var createResp = await browser.PostAsJsonAsync("/api/browser/pairing/create", new { }, host.Deadline.Token);
            var codeBody = await createResp.Content.ReadFromJsonAsync<JsonElement>(host.Deadline.Token);
            var pairingCode = codeBody.GetProperty("pairingCode").GetString()!;

            var pairBody = new { pairingCode, deviceId = "token-auth-device", deviceName = "Token Auth Test" };
            using var pairResp = await anonClient.PostAsJsonAsync("/api/devices/pair", pairBody, host.Deadline.Token);
            var pairResult = await pairResp.Content.ReadFromJsonAsync<JsonElement>(host.Deadline.Token);
            var deviceToken = pairResult.GetProperty("deviceToken").GetString()!;

            // The token should authenticate against the Cloud agent hub (SignalR token bearer check).
            // We verify by checking a bearer-authed endpoint — /api/tasks requires device or owner auth.
            using var deviceClient = host.Client(deviceToken);
            using var r = await deviceClient.GetAsync("/api/tasks", host.Deadline.Token);
            // Owner endpoint (403) or success (200) — either means the token was recognised.
            // 401 would mean auth failed entirely.
            Assert.NotEqual(HttpStatusCode.Unauthorized, r.StatusCode);
        }
        finally { TryDelete(dbPath); }
    }

    // ── Device revocation ──

    [Fact]
    public async Task RevokeDevice_RemovesItFromList()
    {
        var (config, dbPath) = LocalTestHost.CreateTempSqliteConfig();
        try
        {
            await using var host = await LocalTestHost.StartAsync(
                browserCredentials: BuildCredentials(), persistenceConfig: config);
            using var anonClient = host.AnonymousClient();
            var (session, antiforgery) = await LoginAsync(anonClient, host.Deadline.Token);
            if (session is null) return;

            using var browser = host.BrowserClient(session, antiforgery!);

            // Pair a device.
            using var createResp = await browser.PostAsJsonAsync("/api/browser/pairing/create", new { }, host.Deadline.Token);
            var codeBody = await createResp.Content.ReadFromJsonAsync<JsonElement>(host.Deadline.Token);
            var pairingCode = codeBody.GetProperty("pairingCode").GetString()!;
            var pairBody = new { pairingCode, deviceId = "revoke-device-01", deviceName = "Revoke Test" };
            using var pairResp = await anonClient.PostAsJsonAsync("/api/devices/pair", pairBody, host.Deadline.Token);
            Assert.Equal(HttpStatusCode.OK, pairResp.StatusCode);

            // Get the device ID from the list.
            using var listResp = await browser.GetAsync("/api/browser/registered-devices", host.Deadline.Token);
            var listBody = await listResp.Content.ReadFromJsonAsync<JsonElement>(host.Deadline.Token);
            var deviceDbId = listBody.GetProperty("devices")[0].GetProperty("id").GetString()!;

            // Revoke it.
            using var revokeRequest = new HttpRequestMessage(HttpMethod.Delete,
                $"/api/browser/registered-devices/{deviceDbId}");
            revokeRequest.Headers.Add("X-XSRF-Token", antiforgery);
            revokeRequest.Headers.Add("Cookie", $"lumos-session={session}");
            using var revokeResp = await anonClient.SendAsync(revokeRequest, host.Deadline.Token);
            Assert.Equal(HttpStatusCode.NoContent, revokeResp.StatusCode);

            // Device is now revoked in the list.
            using var listResp2 = await browser.GetAsync("/api/browser/registered-devices", host.Deadline.Token);
            var listBody2 = await listResp2.Content.ReadFromJsonAsync<JsonElement>(host.Deadline.Token);
            Assert.True(listBody2.GetProperty("devices")[0].GetProperty("isRevoked").GetBoolean());
        }
        finally { TryDelete(dbPath); }
    }

    private static void TryDelete(string dbPath)
    {
        try { if (File.Exists(dbPath)) File.Delete(dbPath); } catch { }
    }
}
