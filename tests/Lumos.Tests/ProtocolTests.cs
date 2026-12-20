using Lumos.Agent;
using Lumos.Cloud;
using Lumos.Contracts;
using TaskStatus = Lumos.Contracts.TaskStatus;

namespace Lumos.Tests;

/// <summary>Boundary validation, bounded idempotency and fail-closed configuration tests.</summary>
public sealed class ProtocolTests
{
    /// <summary>Rejects malformed, unsupported and expired input without any execution.</summary>
    [Theory]
    [InlineData("null", ProtocolErrorCode.InvalidRequest)]
    [InlineData("id", ProtocolErrorCode.InvalidRequest)]
    [InlineData("device", ProtocolErrorCode.InvalidRequest)]
    [InlineData("version", ProtocolErrorCode.UnsupportedProtocol)]
    [InlineData("tool", ProtocolErrorCode.UnsupportedTool)]
    [InlineData("expired", ProtocolErrorCode.Expired)]
    [InlineData("offset", ProtocolErrorCode.InvalidRequest)]
    [InlineData("future", ProtocolErrorCode.InvalidRequest)]
    [InlineData("lifetime", ProtocolErrorCode.InvalidRequest)]
    [InlineData("wrong-device", ProtocolErrorCode.Forbidden)]
    public void AgentRejectsInvalidTasks(string kind, ProtocolErrorCode expected)
    {
        var now = DateTimeOffset.UtcNow;
        TaskRequest? request = new(Guid.NewGuid(), 1, "pc-one", Protocol.Ping, now, now.AddMinutes(1));
        request = kind switch
        {
            "null" => null,
            "id" => request with { TaskId = Guid.Empty },
            "device" => request with { TargetDeviceId = "../unsafe" },
            "version" => request with { ProtocolVersion = 2 },
            "tool" => request with { Tool = "arbitrary.command" },
            "expired" => request with { CreatedAtUtc = now.AddMinutes(-2), ExpiresAtUtc = now.AddMinutes(-1) },
            "offset" => request with { CreatedAtUtc = now.ToOffset(TimeSpan.FromHours(1)) },
            "future" => request with { CreatedAtUtc = now.AddSeconds(10) },
            "lifetime" => request with { ExpiresAtUtc = now.AddMinutes(6) },
            "wrong-device" => request with { TargetDeviceId = "pc-two" },
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };
        var executor = new PingExecutor("pc-one");
        var result = executor.Execute(request, now);
        Assert.Equal(expected, result.ErrorCode);
        Assert.Equal(TaskStatus.Failed, result.Status);
        Assert.Null(result.Output);
        Assert.Equal(0, executor.ExecutionCount);
    }

    /// <summary>Concurrent duplicates execute once; live IDs are never evicted to admit more tasks.</summary>
    [Fact]
    public async Task DeduplicationIsAtomicBoundedAndExpiryAware()
    {
        var now = DateTimeOffset.UtcNow;
        var request = new TaskRequest(Guid.NewGuid(), 1, "pc-one", Protocol.Ping, now, now.AddMinutes(1));
        var executor = new PingExecutor("pc-one", capacity: 1);
        var results = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => Task.Run(() => executor.Execute(request, now))));
        Assert.All(results, result => Assert.Equal(results[0], result));
        Assert.Equal(1, executor.ExecutionCount);
        Assert.Equal(ProtocolErrorCode.DuplicateTask, executor.Execute(request with { ExpiresAtUtc = now.AddMinutes(2) }, now).ErrorCode);
        Assert.Equal(ProtocolErrorCode.CapacityExceeded, executor.Execute(request with { TaskId = Guid.NewGuid() }, now).ErrorCode);
        Assert.Equal(ProtocolErrorCode.Expired, executor.Execute(request, now.AddMinutes(1)).ErrorCode);
        var next = request with { TaskId = Guid.NewGuid(), CreatedAtUtc = now.AddMinutes(1), ExpiresAtUtc = now.AddMinutes(2) };
        Assert.Equal("pong", executor.Execute(next, now.AddMinutes(1)).Output);
        Assert.Equal(2, executor.ExecutionCount);
    }

    /// <summary>Missing, malformed or reused credentials fail closed without exposing their values.</summary>
    [Theory]
    [InlineData("missing")]
    [InlineData("owner")]
    [InlineData("device")]
    [InlineData("duplicate")]
    [InlineData("json")]
    public void CloudRequiresDistinctCredentials(string kind)
    {
        var values = new Dictionary<string, string?>
        {
            ["LUMOS_OWNER_TOKEN"] = LocalTestHost.OwnerToken,
            ["LUMOS_DEVICE_TOKENS"] = System.Text.Json.JsonSerializer.Serialize(new Dictionary<string, string>
            { ["pc-one"] = LocalTestHost.DeviceToken })
        };
        if (kind == "missing") values.Clear();
        if (kind == "owner") values["LUMOS_OWNER_TOKEN"] = "invalid";
        if (kind == "device") values["LUMOS_DEVICE_TOKENS"] = "{}";
        if (kind == "duplicate") values["LUMOS_OWNER_TOKEN"] = LocalTestHost.DeviceToken;
        if (kind == "json") values["LUMOS_DEVICE_TOKENS"] = "{not-json";
        var error = Assert.Throws<InvalidOperationException>(() => LocalCredentials.Load(key => values.GetValueOrDefault(key)));
        Assert.DoesNotContain(LocalTestHost.OwnerToken, error.ToString());
        Assert.DoesNotContain(LocalTestHost.DeviceToken, error.ToString());
    }

    /// <summary>Agent fails closed for absent credentials and rejects non-loopback or credential-bearing URLs.</summary>
    [Theory]
    [InlineData("http://192.0.2.1:5140/")]
    [InlineData("http://127.0.0.1:5140/?access_token=unsafe")]
    [InlineData("http://user:password@127.0.0.1:5140/")]
    [InlineData("http://example.com:5140/")]
    public void AgentConfigurationRejectsUnsafeAddresses(string address)
    {
        Assert.Throws<InvalidOperationException>(() => AgentSettings.Load(_ => null));
        Assert.Throws<InvalidOperationException>(() => new AgentSettings(new Uri(address), "pc-one", LocalTestHost.DeviceToken));
    }
}
