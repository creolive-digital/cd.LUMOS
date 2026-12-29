using System.Net;
using Lumos.Cloud.Configuration;

namespace Lumos.Tests;

/// <summary>Unit tests for ProductionConfiguration validation and parsing.</summary>
public sealed class ProductionConfigurationTests
{
    // ---- ValidateForProduction ----

    [Fact]
    public void ValidProduction_PassesValidation()
    {
        var config = new ProductionConfiguration
        {
            PublicOrigin = "https://lumos.example.com",
            TrustedProxies = "127.0.0.1",
            InternalPort = 5140
        };
        // Should not throw.
        config.ValidateForProduction();
    }

    [Fact]
    public void MissingPublicOrigin_Throws()
    {
        var config = new ProductionConfiguration { PublicOrigin = null };
        Assert.Throws<InvalidOperationException>(() => config.ValidateForProduction());
    }

    [Fact]
    public void EmptyPublicOrigin_Throws()
    {
        var config = new ProductionConfiguration { PublicOrigin = "   " };
        Assert.Throws<InvalidOperationException>(() => config.ValidateForProduction());
    }

    [Fact]
    public void HttpPublicOrigin_ThrowsWhenRequireHttpsTrue()
    {
        // HTTP rejected when requireHttps=true (default).
        var config = new ProductionConfiguration { PublicOrigin = "http://lumos.example.com" };
        Assert.Throws<InvalidOperationException>(() => config.ValidateForProduction());
    }

    [Fact]
    public void HttpPublicOrigin_AcceptedWhenRequireHttpsFalse()
    {
        // HTTP-only initial deployment: http:// allowed when requireHttps=false.
        var config = new ProductionConfiguration
        {
            PublicOrigin = "http://207.180.224.129:5150",
            RequireHttps = false
        };
        var ex = Record.Exception(() => config.ValidateForProduction());
        Assert.Null(ex);
    }

    [Fact]
    public void HttpsPublicOrigin_AcceptedEvenWhenRequireHttpsFalse()
    {
        // HTTPS is always accepted regardless of requireHttps.
        var config = new ProductionConfiguration
        {
            PublicOrigin = "https://207.180.224.129:5150",
            RequireHttps = false
        };
        var ex = Record.Exception(() => config.ValidateForProduction());
        Assert.Null(ex);
    }

    [Fact]
    public void FtpPublicOrigin_ThrowsRegardlessOfRequireHttps()
    {
        var config = new ProductionConfiguration
        {
            PublicOrigin = "ftp://207.180.224.129:5150",
            RequireHttps = false
        };
        Assert.Throws<InvalidOperationException>(() => config.ValidateForProduction());
    }

    [Fact]
    public void RelativePublicOrigin_Throws()
    {
        var config = new ProductionConfiguration { PublicOrigin = "/relative/path" };
        Assert.Throws<InvalidOperationException>(() => config.ValidateForProduction());
    }

    [Fact]
    public void InvalidInternalPort_Throws()
    {
        var config = new ProductionConfiguration { PublicOrigin = "https://lumos.example.com", InternalPort = 0 };
        Assert.Throws<InvalidOperationException>(() => config.ValidateForProduction());
    }

    [Fact]
    public void SessionIdleTimeoutTooSmall_Throws()
    {
        var config = new ProductionConfiguration
        {
            PublicOrigin = "https://lumos.example.com",
            SessionIdleTimeoutMinutes = 1
        };
        Assert.Throws<InvalidOperationException>(() => config.ValidateForProduction());
    }

    [Fact]
    public void InvalidTrustedProxy_Throws()
    {
        var config = new ProductionConfiguration
        {
            PublicOrigin = "https://lumos.example.com",
            TrustedProxies = "not-an-ip"
        };
        Assert.Throws<InvalidOperationException>(() => config.ValidateForProduction());
    }

    // ---- GetTrustedProxyAddresses ----

    [Fact]
    public void SingleProxy_Parsed()
    {
        var config = new ProductionConfiguration { TrustedProxies = "127.0.0.1" };
        var addrs = config.GetTrustedProxyAddresses();
        Assert.Single(addrs);
        Assert.Equal(IPAddress.Loopback, addrs[0]);
    }

    [Fact]
    public void MultipleProxies_AllParsed()
    {
        var config = new ProductionConfiguration { TrustedProxies = "127.0.0.1,10.0.0.1" };
        var addrs = config.GetTrustedProxyAddresses();
        Assert.Equal(2, addrs.Count);
    }

    [Fact]
    public void ProxyWithSpaces_Trimmed()
    {
        var config = new ProductionConfiguration { TrustedProxies = " 127.0.0.1 , 10.0.0.1 " };
        var addrs = config.GetTrustedProxyAddresses();
        Assert.Equal(2, addrs.Count);
    }

    [Fact]
    public void InvalidProxyEntry_Throws()
    {
        var config = new ProductionConfiguration { TrustedProxies = "127.0.0.1,bad-entry" };
        Assert.Throws<InvalidOperationException>(() => config.GetTrustedProxyAddresses());
    }

    // ---- Defaults ----

    [Fact]
    public void DefaultRequireHttps_IsTrue()
    {
        var config = new ProductionConfiguration();
        Assert.True(config.RequireHttps);
    }

    [Fact]
    public void DefaultSchedulerEnabled_IsTrue()
    {
        var config = new ProductionConfiguration();
        Assert.True(config.SchedulerEnabled);
    }

    [Fact]
    public void DefaultTrustedProxies_IsLoopback()
    {
        var config = new ProductionConfiguration();
        Assert.Equal("127.0.0.1", config.TrustedProxies);
    }

    // ---- LoadAsync ----

    [Fact]
    public async Task LoadAsync_MissingFile_Throws()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await ProductionConfiguration.LoadAsync("/nonexistent/path.json", CancellationToken.None));
    }

    [Fact]
    public async Task LoadAsync_ValidJson_Parses()
    {
        var json = """
            {
              "publicOrigin": "https://lumos.example.com",
              "trustedProxies": "127.0.0.1",
              "internalPort": 5140,
              "schedulerEnabled": false
            }
            """;
        var tmp = Path.GetTempFileName();
        try
        {
            await File.WriteAllTextAsync(tmp, json);
            var config = await ProductionConfiguration.LoadAsync(tmp, CancellationToken.None);
            Assert.Equal("https://lumos.example.com", config.PublicOrigin);
            Assert.False(config.SchedulerEnabled);
        }
        finally { File.Delete(tmp); }
    }

    [Fact]
    public async Task LoadAsync_UnknownProperty_Throws()
    {
        // JsonUnmappedMemberHandling.Disallow: unknown properties fail closed.
        var json = """{"publicOrigin":"https://lumos.example.com","unknownField":true}""";
        var tmp = Path.GetTempFileName();
        try
        {
            await File.WriteAllTextAsync(tmp, json);
            await Assert.ThrowsAnyAsync<Exception>(async () =>
                await ProductionConfiguration.LoadAsync(tmp, CancellationToken.None));
        }
        finally { File.Delete(tmp); }
    }
}
