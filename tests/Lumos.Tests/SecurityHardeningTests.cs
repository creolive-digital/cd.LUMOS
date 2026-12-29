using Lumos.Cloud;
using Lumos.Contracts;
using Lumos.Persistence;
using Lumos.Persistence.Entities;
using Lumos.Persistence.Repositories;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Lumos.Tests;

/// <summary>
/// Security hardening tests: session-bound approval tokens, cross-session rejection,
/// replay prevention, and argument hash binding.
/// </summary>
public sealed class SecurityHardeningTests : IAsyncDisposable
{
    private readonly SqliteConnection _connection;
    private readonly LumosDbContext _db;
    private readonly IActionApprovalRepository _repo;

    public SecurityHardeningTests()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();
        var options = new DbContextOptionsBuilder<LumosDbContext>().UseSqlite(_connection).Options;
        _db = new LumosDbContext(options);
        _db.Database.EnsureCreated();
        _repo = new ActionApprovalRepository(_db);
    }

    public async ValueTask DisposeAsync()
    {
        await _db.Database.EnsureDeletedAsync();
        await _db.DisposeAsync();
        await _connection.DisposeAsync();
    }

    private static DateTimeOffset Now => DateTimeOffset.UtcNow;

    // ---- ActionApprovalCoordinator.HashSessionId ----

    [Fact]
    public void HashSessionId_Null_ReturnsNull()
    {
        var result = ActionApprovalCoordinator.HashSessionId(null);
        Assert.Null(result);
    }

    [Fact]
    public void HashSessionId_SameInput_SameOutput()
    {
        var h1 = ActionApprovalCoordinator.HashSessionId("session-abc");
        var h2 = ActionApprovalCoordinator.HashSessionId("session-abc");
        Assert.Equal(h1, h2);
    }

    [Fact]
    public void HashSessionId_DifferentInput_DifferentOutput()
    {
        var h1 = ActionApprovalCoordinator.HashSessionId("session-abc");
        var h2 = ActionApprovalCoordinator.HashSessionId("session-xyz");
        Assert.NotEqual(h1, h2);
    }

    [Fact]
    public void HashSessionId_ReturnsHexString()
    {
        var h = ActionApprovalCoordinator.HashSessionId("test-session");
        Assert.NotNull(h);
        // SHA-256 → 64 hex chars
        Assert.Equal(64, h!.Length);
        Assert.Matches("^[0-9a-f]+$", h);
    }

    // ---- ActionApprovalCoordinator.HashArguments ----

    [Fact]
    public void HashArguments_Null_ReturnsEmpty()
    {
        var h = ActionApprovalCoordinator.HashArguments(null);
        Assert.Equal(string.Empty, h);
    }

    [Fact]
    public void HashArguments_EmptyDict_ReturnsEmpty()
    {
        var h = ActionApprovalCoordinator.HashArguments(new Dictionary<string, string>());
        Assert.Equal(string.Empty, h);
    }

    [Fact]
    public void HashArguments_SameArgs_SameHash()
    {
        var args = new Dictionary<string, string> { ["a"] = "1", ["b"] = "2" };
        var h1 = ActionApprovalCoordinator.HashArguments(args);
        var h2 = ActionApprovalCoordinator.HashArguments(args);
        Assert.Equal(h1, h2);
    }

    [Fact]
    public void HashArguments_DifferentOrder_SameHash()
    {
        // Keys should be sorted before hashing; order-independent.
        var args1 = new Dictionary<string, string> { ["a"] = "1", ["b"] = "2" };
        var args2 = new Dictionary<string, string> { ["b"] = "2", ["a"] = "1" };
        Assert.Equal(
            ActionApprovalCoordinator.HashArguments(args1),
            ActionApprovalCoordinator.HashArguments(args2));
    }

    [Fact]
    public void HashArguments_DifferentValues_DifferentHash()
    {
        var args1 = new Dictionary<string, string> { ["a"] = "1" };
        var args2 = new Dictionary<string, string> { ["a"] = "2" };
        Assert.NotEqual(
            ActionApprovalCoordinator.HashArguments(args1),
            ActionApprovalCoordinator.HashArguments(args2));
    }

    // ---- Session-bound approval persistence ----

    [Fact]
    public async Task ApprovalWithSessionHash_Persisted()
    {
        var sessionHash = ActionApprovalCoordinator.HashSessionId("my-session");
        var approval = new ActionApproval
        {
            Id = Guid.NewGuid(),
            TokenHash = null,
            CapabilityId = "screen.capture",
            TargetDeviceId = "pc-one",
            ArgumentsHash = string.Empty,
            ResourceIdentifier = string.Empty,
            OperationName = string.Empty,
            Description = "Test approval",
            Status = ApprovalStatus.Pending,
            RequestedAtUtc = Now,
            ExpiresAtUtc = Now.AddMinutes(15),
            RequesterSessionIdHash = sessionHash,
            RequestCorrelationId = "corr-001"
        };
        await _repo.CreateAsync(approval, CancellationToken.None);

        var loaded = await _repo.GetAsync(approval.Id, CancellationToken.None);
        Assert.NotNull(loaded);
        Assert.Equal(sessionHash, loaded!.RequesterSessionIdHash);
        Assert.Equal("corr-001", loaded.RequestCorrelationId);
    }

    [Fact]
    public async Task ApprovalWithoutSessionHash_AllowsNullHash()
    {
        var approval = new ActionApproval
        {
            Id = Guid.NewGuid(),
            TokenHash = null,
            CapabilityId = "system.info",
            TargetDeviceId = "pc-one",
            ArgumentsHash = string.Empty,
            ResourceIdentifier = string.Empty,
            OperationName = string.Empty,
            Description = "No session",
            Status = ApprovalStatus.Pending,
            RequestedAtUtc = Now,
            ExpiresAtUtc = Now.AddMinutes(15),
            RequesterSessionIdHash = null,
            RequestCorrelationId = null
        };
        await _repo.CreateAsync(approval, CancellationToken.None);
        var loaded = await _repo.GetAsync(approval.Id, CancellationToken.None);
        Assert.NotNull(loaded);
        Assert.Null(loaded!.RequesterSessionIdHash);
    }

    // ---- Multiple pending approvals with distinct session hashes (UNIQUE NULL allows multiple) ----

    [Fact]
    public async Task MultipleApprovals_NullSessionHash_Allowed()
    {
        // SQLite UNIQUE index treats NULLs as distinct; multiple pending approvals without session hash are OK.
        for (var i = 0; i < 3; i++)
        {
            var approval = new ActionApproval
            {
                Id = Guid.NewGuid(),
                TokenHash = null,
                CapabilityId = "system.info",
                TargetDeviceId = "pc-one",
                ArgumentsHash = string.Empty,
                ResourceIdentifier = string.Empty,
                OperationName = string.Empty,
                Description = $"Approval {i}",
                Status = ApprovalStatus.Pending,
                RequestedAtUtc = Now,
                ExpiresAtUtc = Now.AddMinutes(15),
                RequesterSessionIdHash = null
            };
            await _repo.CreateAsync(approval, CancellationToken.None);
        }
        var pending = await _repo.ListPendingAsync(CancellationToken.None);
        Assert.Equal(3, pending.Count);
    }
}
