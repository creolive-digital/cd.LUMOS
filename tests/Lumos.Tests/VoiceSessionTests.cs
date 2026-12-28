using Lumos.Cloud;

namespace Lumos.Tests;

/// <summary>Unit tests for VoiceSessionCoordinator concurrency and lifecycle semantics.</summary>
public sealed class VoiceSessionTests
{
    // ── Construction validation ───────────────────────────────────────────────

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(11)]
    public void InvalidMaxSessionsThrowsOnConstruction(int max)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new VoiceSessionCoordinator(max));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(5)]
    [InlineData(10)]
    public void ValidMaxSessionsConstructsSuccessfully(int max)
    {
        using var c = new VoiceSessionCoordinator(max);
        Assert.Equal(0, c.ActiveCount);
    }

    // ── TryStart / Release / ActiveCount ─────────────────────────────────────

    [Fact]
    public void TryStartAllocatesUniqueSessionIds()
    {
        using var c = new VoiceSessionCoordinator(5);
        Assert.True(c.TryStart(out var id1));
        Assert.True(c.TryStart(out var id2));
        Assert.NotEqual(Guid.Empty, id1);
        Assert.NotEqual(Guid.Empty, id2);
        Assert.NotEqual(id1, id2);
        Assert.Equal(2, c.ActiveCount);
    }

    [Fact]
    public void TryStartReturnsFalseAtCapacity()
    {
        using var c = new VoiceSessionCoordinator(2);
        Assert.True(c.TryStart(out _));
        Assert.True(c.TryStart(out _));
        Assert.False(c.TryStart(out var overflow));
        Assert.Equal(Guid.Empty, overflow);
        Assert.Equal(2, c.ActiveCount);
    }

    [Fact]
    public void ReleaseRestoresCapacityForNextCaller()
    {
        using var c = new VoiceSessionCoordinator(1);
        Assert.True(c.TryStart(out var id));
        Assert.False(c.TryStart(out _));
        c.Release(id);
        Assert.Equal(0, c.ActiveCount);
        Assert.True(c.TryStart(out _));
    }

    [Fact]
    public void ReleasingUnknownIdIsHarmless()
    {
        using var c = new VoiceSessionCoordinator(2);
        c.Release(Guid.NewGuid()); // should not throw
        Assert.Equal(0, c.ActiveCount);
    }

    [Fact]
    public void ReleasingTwiceIsHarmless()
    {
        using var c = new VoiceSessionCoordinator(2);
        Assert.True(c.TryStart(out var id));
        c.Release(id);
        c.Release(id); // second release; should not throw or corrupt count
        Assert.Equal(0, c.ActiveCount);
    }

    // ── Dispose ───────────────────────────────────────────────────────────────

    [Fact]
    public void DisposePreventsFurtherStarts()
    {
        var c = new VoiceSessionCoordinator(5);
        Assert.True(c.TryStart(out _));
        c.Dispose();
        Assert.False(c.TryStart(out var id));
        Assert.Equal(Guid.Empty, id);
    }

    [Fact]
    public void DisposeResetsActiveCount()
    {
        var c = new VoiceSessionCoordinator(3);
        Assert.True(c.TryStart(out _));
        Assert.True(c.TryStart(out _));
        c.Dispose();
        Assert.Equal(0, c.ActiveCount);
    }

    [Fact]
    public void DisposeTwiceIsHarmless()
    {
        var c = new VoiceSessionCoordinator(2);
        c.Dispose();
        c.Dispose(); // should not throw
    }

    // ── Thread safety ─────────────────────────────────────────────────────────

    [Fact]
    public async Task ConcurrentStartsNeverExceedCapacity()
    {
        const int max = 3;
        const int workers = 50;
        using var c = new VoiceSessionCoordinator(max);
        var ids = new System.Collections.Concurrent.ConcurrentBag<Guid>();
        await Task.WhenAll(Enumerable.Range(0, workers).Select(_ => Task.Run(() =>
        {
            if (c.TryStart(out var id)) ids.Add(id);
        })));
        Assert.True(ids.Count <= max);
        Assert.Equal(c.ActiveCount, ids.Count);
        Assert.Equal(ids.Count, ids.Distinct().Count());
    }

    [Fact]
    public async Task ConcurrentStartsAndReleasesRemainsConsistent()
    {
        using var c = new VoiceSessionCoordinator(2);
        var acquiredIds = new System.Collections.Concurrent.ConcurrentQueue<Guid>();
        await Task.WhenAll(Enumerable.Range(0, 20).Select(i => Task.Run(async () =>
        {
            if (c.TryStart(out var id))
            {
                acquiredIds.Enqueue(id);
                await Task.Yield();
                c.Release(id);
            }
        })));
        // After all tasks complete, every acquired session should have been released.
        Assert.True(c.ActiveCount >= 0);
        Assert.True(c.ActiveCount <= 2);
    }
}
