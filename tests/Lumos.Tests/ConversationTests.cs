using Lumos.Brain;

namespace Lumos.Tests;

/// <summary>Synthetic-only session, structured-context, resource and cancellation tests.</summary>
public sealed class ConversationTests
{
    /// <summary>IDs, immutable snapshots, owner isolation and deletion work without model calls.</summary>
    [Fact]
    public async Task LifecycleAndOwnerIsolationAreEnforced()
    {
        var rig = new ConversationRig();
        var first = rig.Service.Create("owner-a").Session!;
        var second = rig.Service.Create("owner-b").Session!;
        Assert.NotEqual(Guid.Empty, first.ConversationId);
        Assert.NotEqual(first.ConversationId, second.ConversationId);
        Assert.Equal(first.ConversationId, Assert.Single(rig.Service.List("owner-a")).ConversationId);
        Assert.Equal(ConversationStatus.NotFound, (await rig.Service.GetAsync("owner-b", first.ConversationId, CancellationToken.None)).Status);
        Assert.Equal(ConversationStatus.NotFound, (await rig.Service.SendAsync("owner-b", first.ConversationId, new("private"), CancellationToken.None)).Status);
        Assert.Equal(ConversationStatus.NotFound, (await rig.Service.DeleteAsync("owner-b", first.ConversationId, CancellationToken.None)).Status);
        Assert.Empty((await rig.Service.GetAsync("owner-a", first.ConversationId, CancellationToken.None)).Session!.Messages);
        Assert.Equal(ConversationStatus.Succeeded, (await rig.Service.DeleteAsync("owner-a", first.ConversationId, CancellationToken.None)).Status);
        Assert.Equal(ConversationStatus.NotFound, (await rig.Service.GetAsync("owner-a", first.ConversationId, CancellationToken.None)).Status);
        Assert.Empty(rig.Transport.Requests);
        Assert.Equal(0, rig.Secrets.Calls);
    }

    /// <summary>Actual typed context retains user/model turns and configured multilingual identity independently of another session.</summary>
    [Fact]
    public async Task MultiTurnContextAndPersonalityAreStructuredAndIsolated()
    {
        var personality = new LumosPersonalityOptions { Name = "LUMOS-Custom", OwnerDisplayName = "TestOwner", SystemInstructions = "Support Sinhala English mixed language. No tools available." };
        var rig = new ConversationRig(personality: personality);
        var one = rig.Service.Create("owner").Session!;
        var two = rig.Service.Create("owner").Session!;
        var first = await rig.Service.SendAsync("owner", one.ConversationId, new("ආයුබෝවන් hello"), CancellationToken.None);
        var second = await rig.Service.SendAsync("owner", one.ConversationId, new("remember this?"), CancellationToken.None);
        await rig.Service.SendAsync("owner", two.ConversationId, new("separate"), CancellationToken.None);
        Assert.Equal(ConversationStatus.Succeeded, second.Status);
        var context = rig.Transport.Requests[1].Context!;
        Assert.Equal(new[] { ConversationRole.User, ConversationRole.Assistant, ConversationRole.User }, context.Messages.Select(m => m.Role));
        Assert.Equal(new[] { "ආයුබෝවන් hello", "visible answer", "remember this?" }, context.Messages.Select(m => m.Text));
        Assert.Contains("LUMOS-Custom", context.SystemInstruction);
        Assert.Contains("TestOwner", context.SystemInstruction);
        Assert.Contains(personality.SystemInstructions, context.SystemInstruction);
        Assert.Single(rig.Transport.Requests[2].Context!.Messages);
        Assert.Equal(2, first.Session!.Messages.Count); // An earlier snapshot is not mutated by a later turn.
        Assert.Equal(4, second.Session!.Messages.Count);
        Assert.Equal(4, second.Session.Messages.Select(m => m.MessageId).Distinct().Count());
        Assert.All(second.Session.Messages, m => Assert.Equal(TimeSpan.Zero, m.CreatedAtUtc.Offset));
        Assert.Empty(second.Generation!.Text);
    }

    /// <summary>Physical history and provider context retain complete newest pairs within independent bounds.</summary>
    [Fact]
    public async Task HistoryContextAndCapacityAreBounded()
    {
        var options = new ConversationOptions { MaxSessions = 1, MaxHistoryMessages = 4, MaxMessageCharacters = 100, MaxAssistantCharacters = 100, MaxContextCharacters = 1024 };
        var rig = new ConversationRig(options, new LumosPersonalityOptions { SystemInstructions = "Use concise answers." });
        rig.Transport.Reply = new(GenerationStatus.Succeeded, new string('a', 100), new());
        var session = rig.Service.Create("owner").Session!;
        Assert.Equal(ConversationStatus.CapacityExceeded, rig.Service.Create("other").Status);
        for (var i = 0; i < 6; i++)
        {
            var result = await rig.Service.SendAsync("owner", session.ConversationId, new(i + new string('u', 99)), CancellationToken.None);
            Assert.Equal(ConversationStatus.Succeeded, result.Status);
            Assert.InRange(result.Session!.Messages.Count, 2, 4);
            Assert.Equal(ConversationRole.User, result.Session.Messages[0].Role);
        }
        var history = (await rig.Service.GetAsync("owner", session.ConversationId, CancellationToken.None)).Session!.Messages;
        Assert.StartsWith("4", history[0].Content);
        Assert.StartsWith("5", history[2].Content);
        Assert.All(rig.Transport.Requests, r => Assert.True(r.Context!.SystemInstruction.Length + r.Context.Messages.Sum(m => m.Text.Length) <= 1024));
        await rig.Service.DeleteAsync("owner", session.ConversationId, CancellationToken.None);
        Assert.Equal(ConversationStatus.Succeeded, rig.Service.Create("owner").Status);
    }

    /// <summary>Even a one-turn physical history supplies the prior full pair to the next generation.</summary>
    [Fact]
    public async Task SmallHistoryStillProvidesPreviousTurn()
    {
        var rig = new ConversationRig(new ConversationOptions { MaxHistoryMessages = 2 });
        var id = rig.Service.Create("owner").Session!.ConversationId;
        await rig.Service.SendAsync("owner", id, new("first"), CancellationToken.None);
        var second = await rig.Service.SendAsync("owner", id, new("second"), CancellationToken.None);
        Assert.Equal(3, rig.Transport.Requests[1].Context!.Messages.Count);
        Assert.Equal(2, second.Session!.Messages.Count);
    }

    /// <summary>Concurrent requests serialize complete turns; a full per-session queue refuses extra work.</summary>
    [Fact]
    public async Task ConcurrentTurnsAreOrderedAndQueueIsBounded()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var rig = new ConversationRig(new ConversationOptions { MaxPendingPerSession = 2 });
        rig.Transport.Behavior = async (_, ct) => { entered.TrySetResult(); await release.Task.WaitAsync(ct); return rig.Transport.Reply; };
        var id = rig.Service.Create("owner").Session!.ConversationId;
        var first = rig.Service.SendAsync("owner", id, new("first"), CancellationToken.None);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var second = rig.Service.SendAsync("owner", id, new("second"), CancellationToken.None);
        var extra = await rig.Service.SendAsync("owner", id, new("extra"), CancellationToken.None);
        Assert.Equal(ConversationStatus.Busy, extra.Status);
        Assert.Single(rig.Transport.Requests);
        release.SetResult();
        var results = await Task.WhenAll(first, second).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.All(results, r => Assert.Equal(ConversationStatus.Succeeded, r.Status));
        Assert.Equal(new[] { "first", "visible answer", "second" }, rig.Transport.Requests[1].Context!.Messages.Select(m => m.Text));
        Assert.Equal(4, results[1].Session!.Messages.Count);
    }

    /// <summary>Expiration prevents an in-flight commit, while its retained capacity slot prevents orphan-work growth.</summary>
    [Fact]
    public async Task AbsoluteExpirationPreventsLateCommitAndReclaimsCapacity()
    {
        var clock = new ManualClock(new DateTimeOffset(2026, 12, 21, 0, 0, 0, TimeSpan.Zero));
        var rig = new ConversationRig(new ConversationOptions { MaxSessions = 1, SessionLifetimeMinutes = 1 }, clock: clock);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        rig.Transport.Behavior = async (_, ct) => { entered.SetResult(); await release.Task.WaitAsync(ct); return rig.Transport.Reply; };
        var id = rig.Service.Create("owner").Session!.ConversationId;
        var work = rig.Service.SendAsync("owner", id, new("pending"), CancellationToken.None);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        clock.Now = clock.Now.AddMinutes(2);
        Assert.Empty(rig.Service.List("owner"));
        Assert.Equal(ConversationStatus.CapacityExceeded, rig.Service.Create("owner").Status);
        release.SetResult();
        Assert.Equal(ConversationStatus.NotFound, (await work.WaitAsync(TimeSpan.FromSeconds(5))).Status);
        Assert.Equal(ConversationStatus.NotFound, (await rig.Service.GetAsync("owner", id, CancellationToken.None)).Status);
        Assert.Equal(ConversationStatus.Succeeded, rig.Service.Create("owner").Status);
    }

    /// <summary>Failure statuses never append a partial user turn or expose provider text.</summary>
    [Theory]
    [InlineData(GenerationStatus.AuthenticationFailed)]
    [InlineData(GenerationStatus.UsageRestricted)]
    [InlineData(GenerationStatus.ContentBlocked)]
    [InlineData(GenerationStatus.TransportFailure)]
    [InlineData(GenerationStatus.OutputLimited)]
    public async Task FailedGenerationLeavesHistoryUnchanged(GenerationStatus status)
    {
        var rig = new ConversationRig();
        rig.Transport.Reply = new(status, "synthetic-raw-error-must-not-escape", new());
        var id = rig.Service.Create("owner").Session!.ConversationId;
        var failed = await rig.Service.SendAsync("owner", id, new("uncommitted"), CancellationToken.None);
        Assert.Equal(ConversationStatus.ProviderFailed, failed.Status);
        Assert.Null(failed.Session);
        Assert.Empty(failed.Generation!.Text);
        Assert.Empty((await rig.Service.GetAsync("owner", id, CancellationToken.None)).Session!.Messages);
    }

    /// <summary>Missing credentials fail lazily without a transport attempt or stored partial turn.</summary>
    [Fact]
    public async Task MissingCredentialsFailBeforeTransport()
    {
        var rig = new ConversationRig(secrets: new SyntheticSecretStore { Missing = true });
        var id = rig.Service.Create("owner").Session!.ConversationId;
        var result = await rig.Service.SendAsync("owner", id, new("synthetic"), CancellationToken.None);
        Assert.Equal(GenerationStatus.MissingCredential, result.Generation!.Status);
        Assert.Empty(rig.Transport.Requests);
        Assert.Empty((await rig.Service.GetAsync("owner", id, CancellationToken.None)).Session!.Messages);
    }

    /// <summary>Caller and whole-service deadline cancellation discard partial turns and release session gates.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CancellationAndDeadlineDoNotCommit(bool callerCancels)
    {
        var rig = new ConversationRig(new ConversationOptions { RequestTimeoutMilliseconds = callerCancels ? 5000 : 100 });
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        rig.Transport.Behavior = async (_, ct) => { entered.SetResult(); await Task.Delay(Timeout.InfiniteTimeSpan, ct); return rig.Transport.Reply; };
        var id = rig.Service.Create("owner").Session!.ConversationId;
        using var stop = new CancellationTokenSource();
        var work = rig.Service.SendAsync("owner", id, new("not stored"), stop.Token);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        if (callerCancels) stop.Cancel();
        var result = await work.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(callerCancels ? ConversationStatus.Cancelled : ConversationStatus.DeadlineExceeded, result.Status);
        Assert.Null(result.Session);
        Assert.Empty((await rig.Service.GetAsync("owner", id, CancellationToken.None)).Session!.Messages);
    }

    /// <summary>Text/output/identifier/owner validation precedes any credential resolution.</summary>
    [Theory]
    [InlineData("", 256)]
    [InlineData("   ", 256)]
    [InlineData("hello", 0)]
    [InlineData("hello", 1025)]
    [InlineData("unsafe\0", 256)]
    public async Task InvalidInputDoesNotResolveCredentials(string text, int tokens)
    {
        var rig = new ConversationRig();
        var id = rig.Service.Create("owner").Session!.ConversationId;
        Assert.Equal(ConversationStatus.InvalidRequest, (await rig.Service.SendAsync("owner", id, new(text, tokens), CancellationToken.None)).Status);
        Assert.Equal(ConversationStatus.InvalidRequest, (await rig.Service.GetAsync("owner", Guid.Empty, CancellationToken.None)).Status);
        Assert.Equal(ConversationStatus.InvalidRequest, rig.Service.Create("invalid owner").Status);
        Assert.Equal(0, rig.Secrets.Calls);
    }

    /// <summary>Invalid configuration cannot loosen resource limits or inject multiline display labels.</summary>
    [Theory]
    [InlineData("capacity")]
    [InlineData("history")]
    [InlineData("context")]
    [InlineData("lifetime")]
    [InlineData("queue")]
    [InlineData("deadline")]
    [InlineData("name")]
    public void ConfigurationBoundsAreEnforced(string kind)
    {
        var options = kind switch
        {
            "capacity" => new ConversationOptions { MaxSessions = 0 },
            "history" => new ConversationOptions { MaxHistoryMessages = 3 },
            "context" => new ConversationOptions { MaxContextCharacters = 1024 },
            "lifetime" => new ConversationOptions { SessionLifetimeMinutes = 0 },
            "queue" => new ConversationOptions { MaxPendingPerSession = 17 },
            "deadline" => new ConversationOptions { RequestTimeoutMilliseconds = 120001 },
            _ => new ConversationOptions()
        };
        var personality = kind == "name" ? new LumosPersonalityOptions { Name = "bad\nname" } : new();
        Assert.Throws<InvalidOperationException>(() => new PromptContextBuilder(options, personality));
    }

    /// <summary>Character-budget trimming removes oldest whole pairs without erasing stored history.</summary>
    [Fact]
    public async Task ContextCharacterBudgetTrimsCompletePairs()
    {
        var options = new ConversationOptions { MaxMessageCharacters = 200, MaxAssistantCharacters = 200, MaxContextCharacters = 1024 };
        var rig = new ConversationRig(options, new LumosPersonalityOptions { SystemInstructions = "Respond briefly." });
        rig.Transport.Reply = new(GenerationStatus.Succeeded, new string('a', 200), new());
        var id = rig.Service.Create("owner").Session!.ConversationId;
        for (var i = 0; i < 5; i++)
            Assert.Equal(ConversationStatus.Succeeded, (await rig.Service.SendAsync("owner", id, new(i + new string('u', 199)), CancellationToken.None)).Status);
        var context = rig.Transport.Requests[^1].Context!;
        Assert.Equal(3, context.Messages.Count);
        Assert.StartsWith("3", context.Messages[0].Text);
        Assert.StartsWith("4", context.Messages[^1].Text);
        Assert.True(context.SystemInstruction.Length + context.Messages.Sum(m => m.Text.Length) <= 1024);
        Assert.Equal(10, (await rig.Service.GetAsync("owner", id, CancellationToken.None)).Session!.Messages.Count);
    }

    /// <summary>Queued cancellation returns capacity and deletion waits for an active successful turn.</summary>
    [Fact]
    public async Task QueuedCancellationReleasesCapacityAndDeleteSerializes()
    {
        var rig = new ConversationRig(new ConversationOptions { MaxPendingPerSession = 2 });
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        rig.Transport.Behavior = async (_, ct) => { entered.TrySetResult(); await release.Task.WaitAsync(ct); return rig.Transport.Reply; };
        var id = rig.Service.Create("owner").Session!.ConversationId;
        var active = rig.Service.SendAsync("owner", id, new("active"), CancellationToken.None);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        using var stop = new CancellationTokenSource();
        var queued = rig.Service.SendAsync("owner", id, new("cancelled waiter"), stop.Token);
        stop.Cancel();
        Assert.Equal(ConversationStatus.Cancelled, (await queued.WaitAsync(TimeSpan.FromSeconds(5))).Status);
        var deletion = rig.Service.DeleteAsync("owner", id, CancellationToken.None);
        Assert.False(deletion.IsCompleted);
        release.SetResult();
        Assert.Equal(ConversationStatus.Succeeded, (await active.WaitAsync(TimeSpan.FromSeconds(5))).Status);
        Assert.Equal(ConversationStatus.Succeeded, (await deletion.WaitAsync(TimeSpan.FromSeconds(5))).Status);
        Assert.Equal(ConversationStatus.NotFound, (await rig.Service.GetAsync("owner", id, CancellationToken.None)).Status);
        Assert.Single(rig.Transport.Requests);
    }

    /// <summary>An oversized visible provider answer is rejected instead of being stored or silently truncated.</summary>
    [Fact]
    public async Task OversizedAssistantAnswerDoesNotCommit()
    {
        var rig = new ConversationRig(new ConversationOptions { MaxAssistantCharacters = 8 });
        var id = rig.Service.Create("owner").Session!.ConversationId;
        var outcome = await rig.Service.SendAsync("owner", id, new("hello"), CancellationToken.None);
        Assert.Equal(ConversationStatus.ProviderFailed, outcome.Status);
        Assert.Equal(GenerationStatus.InvalidResponse, outcome.Generation!.Status);
        Assert.Empty((await rig.Service.GetAsync("owner", id, CancellationToken.None)).Session!.Messages);
    }

    /// <summary>Checked-in personality/policies load without resolving any credential.</summary>
    [Fact]
    public async Task NonsecretConversationConfigurationLoads()
    {
        var config = await ConversationConfiguration.LoadAsync(Path.Combine(ProviderTestData.RepositoryRoot(), "config/conversation.json"), CancellationToken.None);
        Assert.Equal("LUMOS", config.Personality.Name);
        Assert.Equal("Anuradha", config.Personality.OwnerDisplayName);
        Assert.Contains("Sinhala", config.Personality.SystemInstructions);
        Assert.Contains("Never claim", config.Personality.SystemInstructions);
        Assert.Equal(64, config.Conversation.MaxSessions);
    }
}

/// <summary>Deterministic conversation dependencies; never constructs a real environment reader or network client.</summary>
internal sealed class ConversationRig
{
    internal readonly ConversationTransport Transport = new();
    internal SyntheticSecretStore Secrets { get; }
    internal ConversationService Service { get; }
    internal ProviderManager Providers { get; }

    internal ConversationRig(ConversationOptions? options = null, LumosPersonalityOptions? personality = null,
        TimeProvider? clock = null, SyntheticSecretStore? secrets = null)
    {
        options ??= new();
        Secrets = secrets ?? new();
        var config = ProviderTestData.Configuration(1) with { RequestTimeoutMilliseconds = 5000 };
        Providers = new(config, new ProviderCredentialResolver(config, Secrets), Transport);
        Service = new(new InMemoryConversationStore(options, clock), Providers, options,
            new PromptContextBuilder(options, personality ?? new()), clock);
    }
}

/// <summary>Records only synthetic context for assertions and supports deterministic blocking/failure.</summary>
internal sealed class ConversationTransport : IProviderTransport
{
    internal List<GenerationRequest> Requests { get; } = [];
    internal ProviderReply Reply { get; set; } = new(GenerationStatus.Succeeded, "visible answer", new(6, 2, 8));
    internal Func<GenerationRequest, CancellationToken, Task<ProviderReply>>? Behavior { get; set; }
    /// <inheritdoc />
    public Task<ProviderReply> GenerateAsync(ProviderSettings provider, SecretValue secret, GenerationRequest request, CancellationToken cancellationToken)
    {
        Requests.Add(request);
        return Behavior?.Invoke(request, cancellationToken) ?? Task.FromResult(Reply);
    }
}
