using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Lumos.Persistence;
using Lumos.Persistence.Entities;
using Lumos.Persistence.Repositories;

namespace Lumos.Tests;

/// <summary>Deployment hardening — scheduler replay protection and deploy script safety.</summary>
public sealed class DeploymentHardeningTests
{
    // ---- Scheduler: stale-claim suspension on startup ----

    [Fact]
    public async Task SuspendStaleClaimedTasks_SuspendsStaleAndLeavesRecentAlone()
    {
        using var conn = new SqliteConnection("Data Source=:memory:");
        await conn.OpenAsync();
        var opts = new DbContextOptionsBuilder<LumosDbContext>().UseSqlite(conn).Options;
        await using var ctx = new LumosDbContext(opts);
        await ctx.Database.EnsureCreatedAsync();

        var now = DateTimeOffset.UtcNow;

        // Stale claim (11 min old) — uncertain dispatch outcome → must be suspended.
        var staleTask = new ScheduledTask
        {
            Id = Guid.NewGuid(), Title = "Stale", CapabilityId = "system.info",
            TargetDeviceId = "pc-one", NextFireAtUtc = now.AddMinutes(-15),
            IsActive = true, ClaimedAtUtc = now.AddMinutes(-11),
            CreatedAtUtc = now, UpdatedAtUtc = now
        };
        // Fresh claim (2 min old) — actively executing → must NOT be suspended.
        var freshTask = new ScheduledTask
        {
            Id = Guid.NewGuid(), Title = "Fresh", CapabilityId = "system.info",
            TargetDeviceId = "pc-one", NextFireAtUtc = now.AddMinutes(-1),
            IsActive = true, ClaimedAtUtc = now.AddMinutes(-2),
            CreatedAtUtc = now, UpdatedAtUtc = now
        };
        // Unclaimed — no crash scenario → must NOT be suspended.
        var unclaimedTask = new ScheduledTask
        {
            Id = Guid.NewGuid(), Title = "Unclaimed", CapabilityId = "system.info",
            TargetDeviceId = "pc-one", NextFireAtUtc = now.AddMinutes(-1),
            IsActive = true, ClaimedAtUtc = null,
            CreatedAtUtc = now, UpdatedAtUtc = now
        };

        ctx.ScheduledTasks.AddRange(staleTask, freshTask, unclaimedTask);
        await ctx.SaveChangesAsync();
        ctx.ChangeTracker.Clear();

        var repo = new SchedulerRepository(ctx);
        var suspended = await repo.SuspendStaleClaimedTasksAsync(now);

        Assert.Equal(1, suspended);

        ctx.ChangeTracker.Clear();
        var reloaded = await ctx.ScheduledTasks.ToListAsync();

        var s = reloaded.Single(t => t.Id == staleTask.Id);
        Assert.False(s.IsActive);
        Assert.NotNull(s.SuspendedForReviewSince);
        Assert.Null(s.ClaimedAtUtc);

        var f = reloaded.Single(t => t.Id == freshTask.Id);
        Assert.True(f.IsActive);
        Assert.Null(f.SuspendedForReviewSince);
        Assert.NotNull(f.ClaimedAtUtc);

        var u = reloaded.Single(t => t.Id == unclaimedTask.Id);
        Assert.True(u.IsActive);
        Assert.Null(u.SuspendedForReviewSince);
    }

    [Fact]
    public async Task SuspendStaleClaimedTasks_DoesNotTouchInactiveTasks()
    {
        using var conn = new SqliteConnection("Data Source=:memory:");
        await conn.OpenAsync();
        var opts = new DbContextOptionsBuilder<LumosDbContext>().UseSqlite(conn).Options;
        await using var ctx = new LumosDbContext(opts);
        await ctx.Database.EnsureCreatedAsync();

        var now = DateTimeOffset.UtcNow;
        // Already inactive with stale claim — SuspendStaleClaimedTasksAsync should not double-process.
        var alreadyInactive = new ScheduledTask
        {
            Id = Guid.NewGuid(), Title = "Inactive", CapabilityId = "system.info",
            TargetDeviceId = "pc-one", NextFireAtUtc = now.AddMinutes(-15),
            IsActive = false, ClaimedAtUtc = now.AddMinutes(-11),
            CreatedAtUtc = now, UpdatedAtUtc = now
        };
        ctx.ScheduledTasks.Add(alreadyInactive);
        await ctx.SaveChangesAsync();
        ctx.ChangeTracker.Clear();

        var repo = new SchedulerRepository(ctx);
        var suspended = await repo.SuspendStaleClaimedTasksAsync(now);

        Assert.Equal(0, suspended);
    }

    [Fact]
    public async Task GetDueTasks_ExcludesSuspendedTasks()
    {
        using var conn = new SqliteConnection("Data Source=:memory:");
        await conn.OpenAsync();
        var opts = new DbContextOptionsBuilder<LumosDbContext>().UseSqlite(conn).Options;
        await using var ctx = new LumosDbContext(opts);
        await ctx.Database.EnsureCreatedAsync();

        var now = DateTimeOffset.UtcNow;
        var suspended = new ScheduledTask
        {
            Id = Guid.NewGuid(), Title = "Suspended", CapabilityId = "system.info",
            TargetDeviceId = "pc-one", NextFireAtUtc = now.AddMinutes(-5),
            IsActive = false, SuspendedForReviewSince = now.AddMinutes(-1),
            CreatedAtUtc = now, UpdatedAtUtc = now
        };
        ctx.ScheduledTasks.Add(suspended);
        await ctx.SaveChangesAsync();
        ctx.ChangeTracker.Clear();

        var repo = new SchedulerRepository(ctx);
        var due = await repo.GetDueTasksAsync(now);
        Assert.DoesNotContain(due, t => t.Id == suspended.Id);
    }

    // ---- Release tag: semver validation ----

    [Theory]
    [InlineData("v1.0.0", true)]
    [InlineData("v1.0.0-beta", false)]   // pre-release rejected
    [InlineData("v1.0", false)]           // missing patch
    [InlineData("1.0.0", false)]          // missing 'v' prefix
    [InlineData("", false)]
    public void ReleaseTag_StableOnly(string tag, bool expected)
    {
        var isStable = System.Text.RegularExpressions.Regex.IsMatch(tag, @"^v\d+\.\d+\.\d+$");
        Assert.Equal(expected, isStable);
    }

    // ---- Deploy helper: artifact path allowlist ----

    [Theory]
    [InlineData("/tmp/lumos-deploy/artifact.tar.gz", true)]
    [InlineData("/tmp/lumos-deploy/sub/artifact.tar.gz", true)]
    [InlineData("/tmp/evil/artifact.tar.gz", false)]
    [InlineData("/opt/lumos/artifact.tar.gz", false)]
    [InlineData("artifact.tar.gz", false)]  // relative path
    public void ArtifactPathAllowlist_RestrictedToStagingDir(string path, bool expected)
    {
        const string stagingDir = "/tmp/lumos-deploy";
        var isAllowed = path.StartsWith(stagingDir + "/", StringComparison.Ordinal);
        Assert.Equal(expected, isAllowed);
    }

    // ---- Archive traversal: unsafe paths ----

    [Theory]
    [InlineData("Lumos.Cloud", false)]
    [InlineData("config/gemini.providers.json", false)]
    [InlineData("wwwroot/index.html", false)]
    [InlineData("../etc/cron.d/evil", true)]
    [InlineData("../../root/.ssh/authorized_keys", true)]
    [InlineData("a/../b", true)]
    public void ArchiveEntry_PathTraversal_Detection(string entry, bool isUnsafe)
    {
        var detected = entry.StartsWith("../") || entry.Contains("/../");
        Assert.Equal(isUnsafe, detected);
    }

    [Theory]
    [InlineData("/etc/cron.d/evil", true)]
    [InlineData("/root/.ssh/authorized_keys", true)]
    [InlineData("Lumos.Cloud", false)]
    public void ArchiveEntry_AbsolutePath_Detection(string entry, bool isAbsolute)
    {
        var detected = entry.StartsWith("/");
        Assert.Equal(isAbsolute, detected);
    }

    // ---- Archive type-char inspection (single-pass tar -tv format) ----

    [Theory]
    [InlineData("-rwxr-xr-x root/root 12345 2026-01-01 00:00 Lumos.Cloud",           false)]
    [InlineData("drwxr-xr-x root/root     0 2026-01-01 00:00 config/",               false)]
    [InlineData("lrwxrwxrwx root/root     0 2026-01-01 00:00 lib -> /usr/lib/x.so",  true)]
    [InlineData("hrw-r--r-- root/root     0 2026-01-01 00:00 file2 link to file1",   true)]
    [InlineData("crw-r----- root/root   260 2026-01-01 00:00 dev/sda",               true)]
    [InlineData("brw-r----- root/root   260 2026-01-01 00:00 dev/sdb",               true)]
    [InlineData("prw-r--r-- root/root     0 2026-01-01 00:00 dev/fifo",              true)]
    public void ArchiveEntry_TypeChar_RejectsUnsafeTypes(string tarVerboseLine, bool shouldReject)
    {
        var typeChar = tarVerboseLine[0];
        var rejected = typeChar is 'l' or 'h' or 'c' or 'b' or 'p';
        Assert.Equal(shouldReject, rejected);
    }

    [Theory]
    [InlineData("abc123  original-name.tar.gz", "staged.tar.gz", "abc123  staged.tar.gz")]
    [InlineData("def456  /full/path/artifact.tar.gz", "artifact.tar.gz", "def456  artifact.tar.gz")]
    public void ChecksumRewrite_AwkReplacesFilename(string sourceLine, string newName, string expected)
    {
        // Mirrors the awk rewrite in deploy-helper.sh:
        //   awk -v name="$ARTIFACT_BASENAME" '{print $1 "  " name}'
        var hash = sourceLine.Split("  ", 2)[0].Trim().Split(' ')[0];
        var rewritten = $"{hash}  {newName}";
        Assert.Equal(expected, rewritten);
    }

    // ---- EF Core migration artifacts exist ----

    [Fact]
    public void EfCoreMigrations_InitialCreate_Exists()
    {
        // The InitialCreate migration must be present in the repository before production deployment.
        var migrationsDir = Path.Combine(
            TestContext.RepoRoot(), "src", "Lumos.Persistence", "Migrations");
        Assert.True(Directory.Exists(migrationsDir),
            $"EF Core migrations directory not found: {migrationsDir}");
        var migrations = Directory.GetFiles(migrationsDir, "*_InitialCreate.cs");
        Assert.True(migrations.Length > 0,
            "No InitialCreate EF Core migration found. Run: dotnet ef migrations add InitialCreate ...");
    }

    // ---- SuspendedForReviewSince: round-trip through EF ----

    [Fact]
    public async Task SuspendedForReviewSince_PersistsAndReloads()
    {
        using var conn = new SqliteConnection("Data Source=:memory:");
        await conn.OpenAsync();
        var opts = new DbContextOptionsBuilder<LumosDbContext>().UseSqlite(conn).Options;
        await using var ctx = new LumosDbContext(opts);
        await ctx.Database.EnsureCreatedAsync();

        var now = DateTimeOffset.UtcNow;
        var task = new ScheduledTask
        {
            Id = Guid.NewGuid(), Title = "T", CapabilityId = "system.info",
            TargetDeviceId = "pc-one", NextFireAtUtc = now,
            IsActive = false, SuspendedForReviewSince = now,
            CreatedAtUtc = now, UpdatedAtUtc = now
        };
        ctx.ScheduledTasks.Add(task);
        await ctx.SaveChangesAsync();
        ctx.ChangeTracker.Clear();

        var loaded = await ctx.ScheduledTasks.FindAsync(task.Id);
        Assert.NotNull(loaded);
        Assert.NotNull(loaded!.SuspendedForReviewSince);
        Assert.False(loaded.IsActive);
    }
}

file static class TestContext
{
    internal static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "Lumos.slnx")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("Cannot locate repo root.");
    }
}
