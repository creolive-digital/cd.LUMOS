using Lumos.Persistence;
using Lumos.Persistence.Entities;
using Lumos.Persistence.Repositories;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Lumos.Tests;

/// <summary>Phase 05 persistence tests: scheduler, reminders, workflows, approvals.</summary>
public sealed class Phase05PersistenceTests : IAsyncDisposable
{
    private readonly SqliteConnection _connection;
    private readonly LumosDbContext _db;
    private readonly ISchedulerRepository _scheduler;
    private readonly IWorkflowRepository _workflows;
    private readonly IActionApprovalRepository _approvals;

    public Phase05PersistenceTests()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();
        var options = new DbContextOptionsBuilder<LumosDbContext>().UseSqlite(_connection).Options;
        _db = new LumosDbContext(options);
        _db.Database.EnsureCreated();
        _scheduler = new SchedulerRepository(_db);
        _workflows = new WorkflowRepository(_db);
        _approvals = new ActionApprovalRepository(_db);
    }

    public async ValueTask DisposeAsync()
    {
        await _db.Database.EnsureDeletedAsync();
        await _db.DisposeAsync();
        await _connection.DisposeAsync();
    }

    private static DateTimeOffset Now => DateTimeOffset.UtcNow;

    // ---- ScheduledTask ----

    [Fact]
    public async Task ScheduledTaskCanBeCreated()
    {
        var task = new ScheduledTask
        {
            Id = Guid.NewGuid(),
            Title = "Morning report",
            CapabilityId = "system.info",
            TargetDeviceId = "pc-one",
            NextFireAtUtc = Now.AddHours(8),
            IsActive = true,
            CreatedAtUtc = Now,
            UpdatedAtUtc = Now
        };
        var saved = await _scheduler.CreateScheduledTaskAsync(task);
        Assert.NotEqual(Guid.Empty, saved.Id);
        Assert.Equal("Morning report", saved.Title);
    }

    [Fact]
    public async Task ScheduledTaskListReturnsAll()
    {
        for (var i = 0; i < 3; i++)
            await _scheduler.CreateScheduledTaskAsync(new ScheduledTask
            {
                Id = Guid.NewGuid(), Title = $"Task {i}", CapabilityId = "system.info",
                TargetDeviceId = "pc-one", NextFireAtUtc = Now.AddHours(i + 1),
                CreatedAtUtc = Now, UpdatedAtUtc = Now
            });
        var list = await _scheduler.ListScheduledTasksAsync();
        Assert.Equal(3, list.Count);
    }

    [Fact]
    public async Task ScheduledTaskActiveOnlyFilter()
    {
        await _scheduler.CreateScheduledTaskAsync(new ScheduledTask
        {
            Id = Guid.NewGuid(), Title = "Active", CapabilityId = "system.info",
            TargetDeviceId = "pc-one", NextFireAtUtc = Now.AddHours(1),
            IsActive = true, CreatedAtUtc = Now, UpdatedAtUtc = Now
        });
        await _scheduler.CreateScheduledTaskAsync(new ScheduledTask
        {
            Id = Guid.NewGuid(), Title = "Inactive", CapabilityId = "system.info",
            TargetDeviceId = "pc-one", NextFireAtUtc = Now.AddHours(2),
            IsActive = false, CreatedAtUtc = Now, UpdatedAtUtc = Now
        });
        var active = await _scheduler.ListScheduledTasksAsync(activeOnly: true);
        Assert.Single(active);
        Assert.Equal("Active", active[0].Title);
    }

    [Fact]
    public async Task ScheduledTaskGetDueTasksReturnsOverdue()
    {
        var past = Now.AddMinutes(-5);
        var future = Now.AddHours(1);
        await _scheduler.CreateScheduledTaskAsync(new ScheduledTask
        {
            Id = Guid.NewGuid(), Title = "Overdue", CapabilityId = "system.info",
            TargetDeviceId = "pc-one", NextFireAtUtc = past, IsActive = true,
            CreatedAtUtc = Now, UpdatedAtUtc = Now
        });
        await _scheduler.CreateScheduledTaskAsync(new ScheduledTask
        {
            Id = Guid.NewGuid(), Title = "Future", CapabilityId = "system.info",
            TargetDeviceId = "pc-one", NextFireAtUtc = future, IsActive = true,
            CreatedAtUtc = Now, UpdatedAtUtc = Now
        });
        var due = await _scheduler.GetDueTasksAsync(Now);
        Assert.Single(due);
        Assert.Equal("Overdue", due[0].Title);
    }

    [Fact]
    public async Task ScheduledTaskDeleteReturnsTrueAndRemoves()
    {
        var task = await _scheduler.CreateScheduledTaskAsync(new ScheduledTask
        {
            Id = Guid.NewGuid(), Title = "Delete me", CapabilityId = "system.info",
            TargetDeviceId = "pc-one", NextFireAtUtc = Now.AddHours(1),
            CreatedAtUtc = Now, UpdatedAtUtc = Now
        });
        var deleted = await _scheduler.DeleteScheduledTaskAsync(task.Id);
        Assert.True(deleted);
        _db.ChangeTracker.Clear(); // ExecuteUpdateAsync (soft-delete) bypasses tracker.
        var list = await _scheduler.ListScheduledTasksAsync();
        Assert.Empty(list);
    }

    [Fact]
    public async Task ScheduledTaskDeleteNonexistentReturnsFalse()
    {
        var deleted = await _scheduler.DeleteScheduledTaskAsync(Guid.NewGuid());
        Assert.False(deleted);
    }

    // ---- Reminder ----

    [Fact]
    public async Task ReminderCanBeCreated()
    {
        var reminder = new Reminder
        {
            Id = Guid.NewGuid(),
            Title = "Call doctor",
            FireAtUtc = Now.AddDays(1),
            IsActive = true,
            CreatedAtUtc = Now,
            UpdatedAtUtc = Now
        };
        var saved = await _scheduler.CreateReminderAsync(reminder);
        Assert.Equal("Call doctor", saved.Title);
        Assert.True(saved.IsActive);
    }

    [Fact]
    public async Task ReminderListReturnsAll()
    {
        for (var i = 0; i < 2; i++)
            await _scheduler.CreateReminderAsync(new Reminder
            {
                Id = Guid.NewGuid(), Title = $"Reminder {i}", FireAtUtc = Now.AddDays(i + 1),
                CreatedAtUtc = Now, UpdatedAtUtc = Now
            });
        var list = await _scheduler.ListRemindersAsync();
        Assert.Equal(2, list.Count);
    }

    [Fact]
    public async Task ReminderGetDueReturnsOverdue()
    {
        // GetDueRemindersAsync queries NextFireAtUtc (not FireAtUtc).
        await _scheduler.CreateReminderAsync(new Reminder
        {
            Id = Guid.NewGuid(), Title = "Past", FireAtUtc = Now.AddMinutes(-10),
            NextFireAtUtc = Now.AddMinutes(-10),   // must be set for due query
            IsActive = true, CreatedAtUtc = Now, UpdatedAtUtc = Now
        });
        await _scheduler.CreateReminderAsync(new Reminder
        {
            Id = Guid.NewGuid(), Title = "Future", FireAtUtc = Now.AddHours(1),
            NextFireAtUtc = Now.AddHours(1),
            IsActive = true, CreatedAtUtc = Now, UpdatedAtUtc = Now
        });
        var due = await _scheduler.GetDueRemindersAsync(Now);
        Assert.Single(due);
        Assert.Equal("Past", due[0].Title);
    }

    [Fact]
    public async Task ReminderDeleteReturnsTrueAndRemoves()
    {
        var r = await _scheduler.CreateReminderAsync(new Reminder
        {
            Id = Guid.NewGuid(), Title = "Delete me", FireAtUtc = Now.AddHours(1),
            CreatedAtUtc = Now, UpdatedAtUtc = Now
        });
        var deleted = await _scheduler.DeleteReminderAsync(r.Id);
        Assert.True(deleted);
        _db.ChangeTracker.Clear();
        var list = await _scheduler.ListRemindersAsync();
        Assert.Empty(list);
    }

    // ---- WorkflowDefinition ----

    [Fact]
    public async Task WorkflowDefinitionCanBeCreated()
    {
        var def = new WorkflowDefinition
        {
            Id = Guid.NewGuid(),
            Name = "Morning routine",
            DefaultTargetDeviceId = "pc-one",
            StepsJson = "[]",
            MaxDurationSeconds = 120,
            IsActive = true,
            CreatedAtUtc = Now,
            UpdatedAtUtc = Now
        };
        var saved = await _workflows.CreateDefinitionAsync(def);
        Assert.Equal("Morning routine", saved.Name);
        Assert.True(saved.IsActive);
    }

    [Fact]
    public async Task WorkflowDefinitionListReturnsAll()
    {
        for (var i = 0; i < 2; i++)
            await _workflows.CreateDefinitionAsync(new WorkflowDefinition
            {
                Id = Guid.NewGuid(), Name = $"WF {i}",
                DefaultTargetDeviceId = "pc-one", StepsJson = "[]",
                CreatedAtUtc = Now, UpdatedAtUtc = Now
            });
        var list = await _workflows.ListDefinitionsAsync();
        Assert.Equal(2, list.Count);
    }

    [Fact]
    public async Task WorkflowDefinitionDeleteReturnsTrueAndRemoves()
    {
        var def = await _workflows.CreateDefinitionAsync(new WorkflowDefinition
        {
            Id = Guid.NewGuid(), Name = "Del me",
            DefaultTargetDeviceId = "pc-one", StepsJson = "[]",
            CreatedAtUtc = Now, UpdatedAtUtc = Now
        });
        var deleted = await _workflows.DeleteDefinitionAsync(def.Id);
        Assert.True(deleted);
        _db.ChangeTracker.Clear();
        var list = await _workflows.ListDefinitionsAsync();
        Assert.Empty(list);
    }

    // ---- ActionApproval ----

    private ActionApproval MakeApproval(DateTimeOffset? expiresAt = null) => new()
    {
        Id = Guid.NewGuid(),
        CapabilityId = "screen.capture",
        TargetDeviceId = "pc-one",
        ArgumentsHash = "abc123",
        ResourceIdentifier = "display:0",
        OperationName = "capture",
        Description = "Capture display 0",
        Status = ApprovalStatus.Pending,
        RequestedAtUtc = Now,
        ExpiresAtUtc = expiresAt ?? Now.AddMinutes(5),
        TokenHash = null // pending state; SQLite UNIQUE index treats NULLs as distinct
    };

    [Fact]
    public async Task ApprovalCanBeCreated()
    {
        var a = await _approvals.CreateAsync(MakeApproval());
        Assert.Equal(ApprovalStatus.Pending, a.Status);
        Assert.NotEqual(Guid.Empty, a.Id);
    }

    [Fact]
    public async Task ApprovalCanBeApproved()
    {
        var a = await _approvals.CreateAsync(MakeApproval());
        var ok = await _approvals.ApproveAsync(a.Id, "hash-of-token", Now, CancellationToken.None);
        Assert.True(ok);
        _db.ChangeTracker.Clear(); // ExecuteUpdateAsync bypasses tracker; clear for fresh read.
        var loaded = await _approvals.GetAsync(a.Id);
        Assert.Equal(ApprovalStatus.Approved, loaded?.Status);
        Assert.Equal("hash-of-token", loaded?.TokenHash);
    }

    [Fact]
    public async Task ApprovalCanBeDenied()
    {
        var a = await _approvals.CreateAsync(MakeApproval());
        var ok = await _approvals.DenyAsync(a.Id, Now, CancellationToken.None);
        Assert.True(ok);
        _db.ChangeTracker.Clear();
        var loaded = await _approvals.GetAsync(a.Id);
        Assert.Equal(ApprovalStatus.Denied, loaded?.Status);
    }

    [Fact]
    public async Task ApprovalCanBeConsumed()
    {
        var a = await _approvals.CreateAsync(MakeApproval());
        await _approvals.ApproveAsync(a.Id, "hash", Now, CancellationToken.None);
        var ok = await _approvals.ConsumeAsync(a.Id, Now, CancellationToken.None);
        Assert.True(ok);
        _db.ChangeTracker.Clear();
        var loaded = await _approvals.GetAsync(a.Id);
        Assert.Equal(ApprovalStatus.Consumed, loaded?.Status);
        Assert.True(loaded?.IsConsumed);
    }

    [Fact]
    public async Task ApprovalDoubleConsumeReturnsFalse()
    {
        var a = await _approvals.CreateAsync(MakeApproval());
        await _approvals.ApproveAsync(a.Id, Guid.NewGuid().ToString("N"), Now, CancellationToken.None);
        await _approvals.ConsumeAsync(a.Id, Now, CancellationToken.None);
        var second = await _approvals.ConsumeAsync(a.Id, Now.AddSeconds(1), CancellationToken.None);
        Assert.False(second); // Single-use enforcement.
    }

    [Fact]
    public async Task ApprovalCannotBeApprovedIfAlreadyDenied()
    {
        var a = await _approvals.CreateAsync(MakeApproval());
        await _approvals.DenyAsync(a.Id, Now, CancellationToken.None);
        // ApproveAsync only transitions from Pending; Denied → Approved should return false.
        var approveResult = await _approvals.ApproveAsync(a.Id, Guid.NewGuid().ToString("N"), Now.AddSeconds(1), CancellationToken.None);
        Assert.False(approveResult); // State machine guard.
    }

    [Fact]
    public async Task ApprovalListPendingExcludesExpired()
    {
        await _approvals.CreateAsync(MakeApproval(Now.AddMinutes(10)));     // future expiry — pending
        await _approvals.CreateAsync(MakeApproval(Now.AddMinutes(-1)));     // already expired
        var pending = await _approvals.ListPendingAsync();
        Assert.Single(pending);
    }

    [Fact]
    public async Task ApprovalExpireStaleTransitionsToExpired()
    {
        var a = await _approvals.CreateAsync(MakeApproval(Now.AddMinutes(-1)));
        await _approvals.ExpireStaleAsync(Now);
        _db.ChangeTracker.Clear();
        var loaded = await _approvals.GetAsync(a.Id);
        Assert.Equal(ApprovalStatus.Expired, loaded?.Status);
    }

    [Fact]
    public async Task ApprovalGetByTokenHashReturnsCorrectRecord()
    {
        var a = await _approvals.CreateAsync(MakeApproval());
        await _approvals.ApproveAsync(a.Id, "unique-token-hash", Now, CancellationToken.None);
        var found = await _approvals.GetByTokenHashAsync("unique-token-hash");
        Assert.NotNull(found);
        Assert.Equal(a.Id, found!.Id);
    }
}
