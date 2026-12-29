using System.Net;
using Lumos.Cloud;
using Lumos.Cloud.Configuration;
using Lumos.Persistence;
using Lumos.Persistence.Entities;
using Lumos.Persistence.Repositories;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Lumos.Tests;

/// <summary>Phase 07 — production infrastructure correction tests.</summary>
public sealed class Phase07Tests
{
    // ---- Production configuration: BrowserGatewayOptions wiring ----

    [Fact]
    public void BrowserGatewayOptions_FromProduction_UsesPublicOriginNotPort()
    {
        var config = new ProductionConfiguration
        {
            PublicOrigin = "https://207-180-224-129.sslip.io:5150",
            TrustedProxies = "127.0.0.1",
            InternalPort = 5140,
            BrowserPort = 0  // Nginx handles TLS; no Kestrel HTTPS port
        };
        var opts = BrowserGatewayOptions.FromProduction(config);
        Assert.Equal(0, opts.BrowserPort);
        Assert.Equal("https://207-180-224-129.sslip.io:5150", opts.PublicOrigin);
        // HasBrowserPort false means auth uses PublicOrigin, not loopback port
        Assert.False(opts.HasBrowserPort);
    }

    // ---- Permissions-Policy microphone ----

    [Fact]
    public async Task HealthEndpoint_PermissionsPolicy_AllowsMicrophoneFromSelf()
    {
        await using var host = await LocalTestHost.StartAsync(enableBrowserTls: false);
        using var client = new HttpClient(LocalTestHost.Handler()) { BaseAddress = host.Address };
        var resp = await client.GetAsync("/health/live");
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        // microphone=(self) allows voice from same origin; camera and geolocation remain disabled.
        var permissionsPolicy = resp.Headers.GetValues("Permissions-Policy").FirstOrDefault() ?? "";
        Assert.Contains("microphone=(self)", permissionsPolicy);
        Assert.Contains("camera=()", permissionsPolicy);
        Assert.Contains("geolocation=()", permissionsPolicy);
        Assert.DoesNotContain("microphone=()", permissionsPolicy.Replace("microphone=(self)", ""));
    }

    // ---- Production configuration field names ----

    [Fact]
    public async Task ProductionConfiguration_CorrectFieldNames_LoadsSuccessfully()
    {
        var json = """
            {
              "publicOrigin": "https://207-180-224-129.sslip.io:5150",
              "trustedProxies": "127.0.0.1",
              "internalPort": 5140,
              "browserPort": 0,
              "requireHttps": true,
              "sessionIdleTimeoutMinutes": 120,
              "sessionAbsoluteLifetimeHours": 24,
              "logLevel": "Information",
              "deploymentVersion": "7.0.0",
              "healthDetailPublic": false,
              "schedulerEnabled": true
            }
            """;
        var tmpPath = Path.GetTempFileName();
        try
        {
            await File.WriteAllTextAsync(tmpPath, json);
            var config = await ProductionConfiguration.LoadAsync(tmpPath, CancellationToken.None);
            Assert.Equal("https://207-180-224-129.sslip.io:5150", config.PublicOrigin);
            Assert.Equal(120, config.SessionIdleTimeoutMinutes);
            Assert.Equal(24, config.SessionAbsoluteLifetimeHours);
            Assert.Equal("7.0.0", config.DeploymentVersion);
        }
        finally { File.Delete(tmpPath); }
    }

    [Fact]
    public void ProductionConfiguration_CommentFields_ThrowsOnUnmappedMember()
    {
        var json = """
            {
              "_comment": "this should not be here",
              "publicOrigin": "https://207-180-224-129.sslip.io:5150",
              "trustedProxies": "127.0.0.1",
              "internalPort": 5140
            }
            """;
        var tmpPath = Path.GetTempFileName();
        try
        {
            File.WriteAllText(tmpPath, json);
            Assert.ThrowsAny<Exception>(() =>
                ProductionConfiguration.LoadAsync(tmpPath, CancellationToken.None).GetAwaiter().GetResult());
        }
        finally { File.Delete(tmpPath); }
    }

    [Fact]
    public void ProductionConfiguration_OldFieldName_ThrowsOnUnmappedMember()
    {
        // sessionTimeoutMinutes (old wrong name from Phase 06 example) must NOT be accepted.
        var json = """
            {
              "publicOrigin": "https://207-180-224-129.sslip.io:5150",
              "sessionTimeoutMinutes": 60,
              "internalPort": 5140
            }
            """;
        var tmpPath = Path.GetTempFileName();
        try
        {
            File.WriteAllText(tmpPath, json);
            Assert.ThrowsAny<Exception>(() =>
                ProductionConfiguration.LoadAsync(tmpPath, CancellationToken.None).GetAwaiter().GetResult());
        }
        finally { File.Delete(tmpPath); }
    }

    // ---- Local credentials token format ----

    [Fact]
    public void LocalCredentials_IsToken_Requires44CharBase64()
    {
        Assert.False(LocalCredentials.IsToken(null));
        Assert.False(LocalCredentials.IsToken(""));
        Assert.False(LocalCredentials.IsToken("short"));
        // openssl rand -base64 32 produces 44 chars; must be canonical base64 of exactly 32 bytes
        var validToken = Convert.ToBase64String(Enumerable.Repeat((byte)0xAB, 32).ToArray());
        Assert.Equal(44, validToken.Length);
        Assert.True(LocalCredentials.IsToken(validToken));
        // Comma-separated format is WRONG for a single token
        Assert.False(LocalCredentials.IsToken("token1,token2"));
    }

    [Fact]
    public void LocalCredentials_DeviceTokens_RequiresJsonObject()
    {
        var validOwner = Convert.ToBase64String(Enumerable.Repeat((byte)1, 32).ToArray());
        var validDevice = Convert.ToBase64String(Enumerable.Repeat((byte)2, 32).ToArray());
        // Correct format: JSON object {"deviceId": "token"}
        var creds = LocalCredentials.Create(validOwner, new Dictionary<string, string> { ["pc-one"] = validDevice });
        Assert.NotNull(creds);
        // Bare string (no JSON object wrapping) must NOT be accepted as LUMOS_DEVICE_TOKENS value
        Assert.Throws<InvalidOperationException>(() =>
            LocalCredentials.Load(key => key == "LUMOS_OWNER_TOKEN" ? validOwner
                : key == "LUMOS_DEVICE_TOKENS" ? validDevice  // plain token, not {"pc-one":"..."}
                : null));
    }

    // ---- Scheduler duplicate-execution protection ----

    [Fact]
    public async Task SchedulerRepository_ClaimTask_PreventsDoubleExecution()
    {
        using var conn = new SqliteConnection("Data Source=:memory:");
        await conn.OpenAsync();
        var opts = new DbContextOptionsBuilder<LumosDbContext>().UseSqlite(conn).Options;
        await using var ctx = new LumosDbContext(opts);
        await ctx.Database.EnsureCreatedAsync();

        var now = DateTimeOffset.UtcNow;
        var task = new ScheduledTask
        {
            Id = Guid.NewGuid(),
            Title = "Test Task",
            CapabilityId = "system.info",
            TargetDeviceId = "pc-one",
            NextFireAtUtc = now.AddMinutes(-1),
            IsActive = true,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };
        ctx.ScheduledTasks.Add(task);
        await ctx.SaveChangesAsync();

        var repo = new SchedulerRepository(ctx);
        // First claim should succeed
        var claimed1 = await repo.ClaimTaskAsync(task.Id, now);
        Assert.True(claimed1);
        // Second claim on same task must fail (already claimed within timeout window)
        var claimed2 = await repo.ClaimTaskAsync(task.Id, now);
        Assert.False(claimed2);
    }

    [Fact]
    public async Task SchedulerRepository_GetDueTasks_ExcludesRecentlyClaimed()
    {
        using var conn = new SqliteConnection("Data Source=:memory:");
        await conn.OpenAsync();
        var opts = new DbContextOptionsBuilder<LumosDbContext>().UseSqlite(conn).Options;
        await using var ctx = new LumosDbContext(opts);
        await ctx.Database.EnsureCreatedAsync();

        var now = DateTimeOffset.UtcNow;
        // Task claimed 2 minutes ago — still within claim timeout (10 min), must be excluded
        var claimedTask = new ScheduledTask
        {
            Id = Guid.NewGuid(),
            Title = "Claimed",
            CapabilityId = "system.info",
            TargetDeviceId = "pc-one",
            NextFireAtUtc = now.AddMinutes(-5),
            IsActive = true,
            ClaimedAtUtc = now.AddMinutes(-2),
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };
        // Task with stale claim (11 minutes ago) — must reappear as due
        var staleTask = new ScheduledTask
        {
            Id = Guid.NewGuid(),
            Title = "Stale Claim",
            CapabilityId = "system.info",
            TargetDeviceId = "pc-one",
            NextFireAtUtc = now.AddMinutes(-5),
            IsActive = true,
            ClaimedAtUtc = now.AddMinutes(-11),
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };
        ctx.ScheduledTasks.AddRange(claimedTask, staleTask);
        await ctx.SaveChangesAsync();

        // Clear tracker so repository re-reads from DB
        ctx.ChangeTracker.Clear();
        var repo = new SchedulerRepository(ctx);
        var due = await repo.GetDueTasksAsync(now);
        Assert.DoesNotContain(due, t => t.Id == claimedTask.Id);
        Assert.Contains(due, t => t.Id == staleTask.Id);
    }

    // ---- Release tag format validation ----

    [Theory]
    [InlineData("v1.0.0", true)]
    [InlineData("v7.3.14", true)]
    [InlineData("v0.0.1", true)]
    [InlineData("v1.0.0-beta", false)]   // pre-release not accepted for production
    [InlineData("v1.0", false)]           // missing patch segment
    [InlineData("1.0.0", false)]          // missing 'v' prefix
    [InlineData("", false)]
    [InlineData("main", false)]
    [InlineData("feature/x", false)]
    public void ReleaseTag_Validation_StableOnlyAccepted(string tag, bool expected)
    {
        var isStable = System.Text.RegularExpressions.Regex.IsMatch(tag, @"^v\d+\.\d+\.\d+$");
        Assert.Equal(expected, isStable);
    }

    // ---- sslip.io hostname derivation for IP-based HTTPS ----

    [Theory]
    [InlineData("207.180.224.129", "207-180-224-129.sslip.io")]
    [InlineData("1.2.3.4", "1-2-3-4.sslip.io")]
    [InlineData("10.0.0.1", "10-0-0-1.sslip.io")]
    public void SlipIo_HostnameDerivation_ReplacesDotsWithDashes(string ip, string expected)
    {
        var hostname = ip.Replace('.', '-') + ".sslip.io";
        Assert.Equal(expected, hostname);
    }

    // ---- Production origin validation with IP-based URL ----

    [Fact]
    public void ProductionConfiguration_ValidateForProduction_AcceptsIpBasedOrigin()
    {
        // https://IP:PORT is a valid publicOrigin for IP-based deployment
        var config = new ProductionConfiguration
        {
            PublicOrigin = "https://207.180.224.129:5150",
            TrustedProxies = "127.0.0.1",
            InternalPort = 5140
        };
        var ex = Record.Exception(() => config.ValidateForProduction());
        Assert.Null(ex);
    }

    [Fact]
    public void ProductionConfiguration_ValidateForProduction_AcceptsSlipIoOrigin()
    {
        var config = new ProductionConfiguration
        {
            PublicOrigin = "https://207-180-224-129.sslip.io:5150",
            TrustedProxies = "127.0.0.1",
            InternalPort = 5140
        };
        var ex = Record.Exception(() => config.ValidateForProduction());
        Assert.Null(ex);
    }

    [Fact]
    public void ProductionConfiguration_ValidateForProduction_AcceptsHttpOriginWhenRequireHttpsFalse()
    {
        // HTTP-only initial deployment — http://IP:PORT accepted when requireHttps=false.
        var config = new ProductionConfiguration
        {
            PublicOrigin = "http://207.180.224.129:5150",
            TrustedProxies = "127.0.0.1",
            InternalPort = 5140,
            RequireHttps = false
        };
        var ex = Record.Exception(() => config.ValidateForProduction());
        Assert.Null(ex);
    }

    [Fact]
    public async Task ProductionConfiguration_HttpDeployment_LoadsCorrectly()
    {
        var json = """
            {
              "publicOrigin": "http://207.180.224.129:5150",
              "trustedProxies": "127.0.0.1",
              "internalPort": 5140,
              "browserPort": 0,
              "requireHttps": false,
              "sessionIdleTimeoutMinutes": 120,
              "sessionAbsoluteLifetimeHours": 24,
              "logLevel": "Information",
              "deploymentVersion": "1.0.0",
              "healthDetailPublic": false,
              "schedulerEnabled": true
            }
            """;
        var tmpPath = Path.GetTempFileName();
        try
        {
            await File.WriteAllTextAsync(tmpPath, json);
            var config = await ProductionConfiguration.LoadAsync(tmpPath, CancellationToken.None);
            Assert.Equal("http://207.180.224.129:5150", config.PublicOrigin);
            Assert.False(config.RequireHttps);
            var ex = Record.Exception(() => config.ValidateForProduction());
            Assert.Null(ex);
        }
        finally { File.Delete(tmpPath); }
    }
}
