using Lumos.Contracts;
using Lumos.Windows.Capabilities;
using Lumos.Windows.System;
using Microsoft.Extensions.Logging.Abstractions;

namespace Lumos.Tests;

/// <summary>Tests for the Windows capability engine: registry, policy, executor, and system info capability.</summary>
public sealed class WindowsCapabilityTests
{
    private static CapabilityRequest MakeRequest(
        string capabilityId,
        string deviceId = "pc-one",
        Dictionary<string, string>? args = null,
        string? approvalToken = null,
        int lifetimeSeconds = 60)
    {
        var now = DateTimeOffset.UtcNow;
        return new CapabilityRequest(
            Guid.NewGuid(),
            Protocol.Version,
            deviceId,
            capabilityId,
            (args as IReadOnlyDictionary<string, string>) ?? new Dictionary<string, string>(),
            approvalToken,
            now,
            now.AddSeconds(lifetimeSeconds));
    }

    // ---- Registry ----

    [Fact]
    public void RegistryGetAllReturnsOrderedCapabilities()
    {
        var cap1 = new StubCapability("b.cap", "Beta", "Z-Category", CapabilityPermissionLevel.L1ReadOnly);
        var cap2 = new StubCapability("a.cap", "Alpha", "A-Category", CapabilityPermissionLevel.L1ReadOnly);
        var registry = new WindowsCapabilityRegistry([cap1, cap2]);
        var all = registry.GetAll();
        // Should be ordered by Category then CapabilityId.
        Assert.Equal("A-Category", all[0].Category);
        Assert.Equal("Z-Category", all[1].Category);
    }

    [Fact]
    public void RegistryGetDescriptorReturnsNullForUnknown()
    {
        var registry = new WindowsCapabilityRegistry([]);
        Assert.Null(registry.GetDescriptor("nonexistent.cap"));
    }

    [Fact]
    public void RegistryGetCapabilityIsCaseInsensitive()
    {
        var cap = new StubCapability("system.info", "System Info", "System", CapabilityPermissionLevel.L1ReadOnly);
        var registry = new WindowsCapabilityRegistry([cap]);
        Assert.NotNull(registry.GetCapability("SYSTEM.INFO"));
        Assert.NotNull(registry.GetCapability("System.Info"));
    }

    [Fact]
    public void RegistryIsAvailableReturnsFalseForUnavailable()
    {
        var cap = new StubCapability("unavail.cap", "Unavailable", "Test", CapabilityPermissionLevel.L1ReadOnly, available: false);
        var registry = new WindowsCapabilityRegistry([cap]);
        Assert.False(registry.IsAvailable("unavail.cap"));
    }

    // ---- Policy ----

    [Fact]
    public async Task PolicyAllowsL1WithNoToken()
    {
        var cap = new StubCapability("system.info", "System Info", "System", CapabilityPermissionLevel.L1ReadOnly);
        var registry = new WindowsCapabilityRegistry([cap]);
        var policy = new WindowsCapabilityPolicy(registry);
        var result = await policy.CheckAsync(MakeRequest("system.info"), CancellationToken.None);
        Assert.Equal(CapabilityErrorCode.None, result);
    }

    [Fact]
    public async Task PolicyAllowsL2WithNoToken()
    {
        var cap = new StubCapability("apps.launch", "Launch App", "Applications", CapabilityPermissionLevel.L2Controlled);
        var registry = new WindowsCapabilityRegistry([cap]);
        var policy = new WindowsCapabilityPolicy(registry);
        var result = await policy.CheckAsync(MakeRequest("apps.launch"), CancellationToken.None);
        Assert.Equal(CapabilityErrorCode.None, result);
    }

    [Fact]
    public async Task PolicyRejectsL3WithoutToken()
    {
        var cap = new StubCapability("screen.capture", "Screen Capture", "Screen", CapabilityPermissionLevel.L3Sensitive);
        var registry = new WindowsCapabilityRegistry([cap]);
        var policy = new WindowsCapabilityPolicy(registry);
        var result = await policy.CheckAsync(MakeRequest("screen.capture"), CancellationToken.None);
        Assert.Equal(CapabilityErrorCode.ApprovalRequired, result);
    }

    [Fact]
    public async Task PolicyAllowsL3WithApprovalToken()
    {
        var cap = new StubCapability("screen.capture", "Screen Capture", "Screen", CapabilityPermissionLevel.L3Sensitive);
        var registry = new WindowsCapabilityRegistry([cap]);
        var policy = new WindowsCapabilityPolicy(registry);
        var result = await policy.CheckAsync(MakeRequest("screen.capture", approvalToken: "valid-token"), CancellationToken.None);
        Assert.Equal(CapabilityErrorCode.None, result);
    }

    [Fact]
    public async Task PolicyBlocksL4Always()
    {
        var cap = new StubCapability("shell.exec", "Shell Exec", "Shell", CapabilityPermissionLevel.L4Restricted);
        var registry = new WindowsCapabilityRegistry([cap]);
        var policy = new WindowsCapabilityPolicy(registry);
        var result = await policy.CheckAsync(MakeRequest("shell.exec", approvalToken: "token"), CancellationToken.None);
        Assert.Equal(CapabilityErrorCode.PolicyDisabled, result);
    }

    [Fact]
    public async Task PolicyRejectsUnregisteredCapability()
    {
        var registry = new WindowsCapabilityRegistry([]);
        var policy = new WindowsCapabilityPolicy(registry);
        var result = await policy.CheckAsync(MakeRequest("unknown.cap"), CancellationToken.None);
        Assert.Equal(CapabilityErrorCode.CapabilityNotFound, result);
    }

    [Fact]
    public async Task PolicyRejectsUnavailableCapability()
    {
        var cap = new StubCapability("hw.cap", "HW Cap", "HW", CapabilityPermissionLevel.L1ReadOnly, available: false);
        var registry = new WindowsCapabilityRegistry([cap]);
        var policy = new WindowsCapabilityPolicy(registry);
        var result = await policy.CheckAsync(MakeRequest("hw.cap"), CancellationToken.None);
        Assert.Equal(CapabilityErrorCode.HardwareUnavailable, result);
    }

    [Fact]
    public async Task PolicyRejectsExpiredRequest()
    {
        var cap = new StubCapability("system.info", "System Info", "System", CapabilityPermissionLevel.L1ReadOnly);
        var registry = new WindowsCapabilityRegistry([cap]);
        var policy = new WindowsCapabilityPolicy(registry);
        var now = DateTimeOffset.UtcNow;
        var expired = new CapabilityRequest(
            Guid.NewGuid(), Protocol.Version, "pc-one", "system.info",
            new Dictionary<string, string>(), null,
            now.AddSeconds(-120), now.AddSeconds(-60)); // already expired
        var result = await policy.CheckAsync(expired, CancellationToken.None);
        Assert.Equal(CapabilityErrorCode.ApprovalExpired, result);
    }

    // ---- Executor ----

    [Fact]
    public async Task ExecutorSucceedsForValidL1Request()
    {
        var cap = new StubCapability("system.info", "System Info", "System", CapabilityPermissionLevel.L1ReadOnly, payload: "{\"ok\":true}");
        var registry = new WindowsCapabilityRegistry([cap]);
        var policy = new WindowsCapabilityPolicy(registry);
        var executor = new WindowsCapabilityExecutor(registry, policy, NullLogger<WindowsCapabilityExecutor>.Instance);
        var result = await executor.ExecuteAsync(MakeRequest("system.info"));
        Assert.Equal(CapabilityStatus.Succeeded, result.Status);
        Assert.Equal("{\"ok\":true}", result.Payload);
    }

    [Fact]
    public async Task ExecutorFailsForUnregisteredCapability()
    {
        var registry = new WindowsCapabilityRegistry([]);
        var policy = new WindowsCapabilityPolicy(registry);
        var executor = new WindowsCapabilityExecutor(registry, policy, NullLogger<WindowsCapabilityExecutor>.Instance);
        var result = await executor.ExecuteAsync(MakeRequest("unknown.cap"));
        Assert.Equal(CapabilityStatus.Failed, result.Status);
        Assert.Equal(CapabilityErrorCode.CapabilityNotFound, result.ErrorCode);
    }

    [Fact]
    public async Task ExecutorFailsForL3WithoutToken()
    {
        var cap = new StubCapability("screen.capture", "Screen", "Screen", CapabilityPermissionLevel.L3Sensitive);
        var registry = new WindowsCapabilityRegistry([cap]);
        var policy = new WindowsCapabilityPolicy(registry);
        var executor = new WindowsCapabilityExecutor(registry, policy, NullLogger<WindowsCapabilityExecutor>.Instance);
        var result = await executor.ExecuteAsync(MakeRequest("screen.capture"));
        Assert.Equal(CapabilityStatus.Failed, result.Status);
        Assert.Equal(CapabilityErrorCode.ApprovalRequired, result.ErrorCode);
    }

    [Fact]
    public async Task ExecutorHandlesCapabilityException()
    {
        var cap = new ThrowingCapability("bad.cap", CapabilityErrorCode.ResourceNotAllowed);
        var registry = new WindowsCapabilityRegistry([cap]);
        var policy = new WindowsCapabilityPolicy(registry);
        var executor = new WindowsCapabilityExecutor(registry, policy, NullLogger<WindowsCapabilityExecutor>.Instance);
        var result = await executor.ExecuteAsync(MakeRequest("bad.cap"));
        Assert.Equal(CapabilityStatus.Failed, result.Status);
        Assert.Equal(CapabilityErrorCode.ResourceNotAllowed, result.ErrorCode);
    }

    [Fact]
    public async Task ExecutorHandlesUnexpectedExceptionAsAgentError()
    {
        var cap = new ThrowingCapability("crash.cap", null);
        var registry = new WindowsCapabilityRegistry([cap]);
        var policy = new WindowsCapabilityPolicy(registry);
        var executor = new WindowsCapabilityExecutor(registry, policy, NullLogger<WindowsCapabilityExecutor>.Instance);
        var result = await executor.ExecuteAsync(MakeRequest("crash.cap"));
        Assert.Equal(CapabilityStatus.Failed, result.Status);
        Assert.Equal(CapabilityErrorCode.AgentError, result.ErrorCode);
    }

    [Fact]
    public void ExecutorGetDescriptorsReturnsRegisteredCapabilities()
    {
        var cap = new StubCapability("system.info", "System Info", "System", CapabilityPermissionLevel.L1ReadOnly);
        var registry = new WindowsCapabilityRegistry([cap]);
        var policy = new WindowsCapabilityPolicy(registry);
        var executor = new WindowsCapabilityExecutor(registry, policy, NullLogger<WindowsCapabilityExecutor>.Instance);
        var descriptors = executor.GetDescriptors();
        Assert.Single(descriptors);
        Assert.Equal("system.info", descriptors[0].CapabilityId);
    }

    // ---- SystemInfo capability (non-Windows: should report unavailable on non-Windows) ----

    [Fact]
    public void SystemInfoCapabilityHasCorrectPermissionLevel()
    {
        var cap = new SystemInfoCapability();
        Assert.Equal(CapabilityPermissionLevel.L1ReadOnly, cap.PermissionLevel);
        Assert.Equal("system.info", cap.CapabilityId);
    }

    // ---- CapabilityProtocol validation ----

    [Fact]
    public void ProtocolValidateRejectsEmptyRequestId()
    {
        var now = DateTimeOffset.UtcNow;
        var req = new CapabilityRequest(Guid.Empty, Protocol.Version, "pc-one", "system.info",
            new Dictionary<string, string>(), null, now, now.AddMinutes(1));
        Assert.Equal(CapabilityErrorCode.InvalidArguments, CapabilityProtocol.Validate(req, now));
    }

    [Fact]
    public void ProtocolValidateRejectsNullRequest()
    {
        Assert.Equal(CapabilityErrorCode.InvalidArguments, CapabilityProtocol.Validate(null, DateTimeOffset.UtcNow));
    }

    [Fact]
    public void ProtocolValidateRejectsExcessiveLifetime()
    {
        var now = DateTimeOffset.UtcNow;
        var req = new CapabilityRequest(Guid.NewGuid(), Protocol.Version, "pc-one", "system.info",
            new Dictionary<string, string>(), null, now, now.AddMinutes(15)); // exceeds 10min
        Assert.Equal(CapabilityErrorCode.InvalidArguments, CapabilityProtocol.Validate(req, now));
    }

    [Fact]
    public void ProtocolValidateAcceptsValidRequest()
    {
        var now = DateTimeOffset.UtcNow;
        var req = new CapabilityRequest(Guid.NewGuid(), Protocol.Version, "pc-one", "system.info",
            new Dictionary<string, string>(), null, now, now.AddMinutes(5));
        Assert.Equal(CapabilityErrorCode.None, CapabilityProtocol.Validate(req, now));
    }

    // ---- Helpers ----

    private sealed class StubCapability(
        string id,
        string displayName,
        string category,
        CapabilityPermissionLevel level,
        bool available = true,
        string payload = "{}") : IWindowsCapability
    {
        public string CapabilityId => id;
        public string DisplayName => displayName;
        public string Category => category;
        public CapabilityPermissionLevel PermissionLevel => level;
        public bool IsAvailable => available;
        public string? UnavailableReason => available ? null : "Not available in test.";

        public Task<string> ExecuteAsync(IReadOnlyDictionary<string, string> arguments, CapabilityExecutionContext context, CancellationToken cancellationToken)
            => Task.FromResult(payload);
    }

    private sealed class ThrowingCapability(string id, CapabilityErrorCode? errorCode) : IWindowsCapability
    {
        public string CapabilityId => id;
        public string DisplayName => "Thrower";
        public string Category => "Test";
        public CapabilityPermissionLevel PermissionLevel => CapabilityPermissionLevel.L1ReadOnly;
        public bool IsAvailable => true;
        public string? UnavailableReason => null;

        public Task<string> ExecuteAsync(IReadOnlyDictionary<string, string> arguments, CapabilityExecutionContext context, CancellationToken cancellationToken)
        {
            if (errorCode.HasValue)
                throw new CapabilityException(errorCode.Value, "Test error.");
            throw new InvalidOperationException("Unexpected crash.");
        }
    }
}
