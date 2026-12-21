using Lumos.Brain;

namespace Lumos.Tests;

/// <summary>Deterministic provider policy, credentials and accounting tests using synthetic dependencies only.</summary>
public sealed class ProviderInfrastructureTests
{
    /// <summary>Process takes precedence; Windows User fallback is explicit and malformed overrides fail closed.</summary>
    [Theory]
    [InlineData("synthetic-process", "synthetic-user", true, 1, true)]
    [InlineData(null, "synthetic-user", true, 2, true)]
    [InlineData(null, "synthetic-user", false, 1, false)]
    [InlineData(null, null, true, 2, false)]
    [InlineData("bad\nvalue", "synthetic-user", true, 1, false)]
    public async Task CredentialPrecedenceIsExplicit(string? process, string? user, bool allowUser, int reads, bool available)
    {
        var targets = new List<EnvironmentVariableTarget>();
        var store = new EnvironmentSecretStore((_, target) =>
        {
            targets.Add(target);
            return target == EnvironmentVariableTarget.Process ? process : user;
        }, allowUser);
        using var secret = await store.ResolveAsync("SYNTHETIC_KEY_0", CancellationToken.None);
        Assert.Equal(available, secret is not null);
        Assert.Equal(reads, targets.Count);
        Assert.Equal(EnvironmentVariableTarget.Process, targets[0]);
        if (secret is not null) Assert.Equal("[REDACTED]", secret.ToString());
    }

    /// <summary>Only configured provider references reach a store; store failures never leak diagnostics.</summary>
    [Fact]
    public async Task CredentialMappingIsLazyRestrictedAndSanitized()
    {
        var config = ProviderTestData.Configuration();
        var store = new SyntheticSecretStore { Throw = true };
        var resolver = new ProviderCredentialResolver(config, store);
        Assert.Equal(0, store.Calls);
        Assert.Null(await resolver.ResolveAsync("unconfigured-provider", CancellationToken.None));
        Assert.Equal(0, store.Calls);
        Assert.Null(await resolver.ResolveAsync(config.Providers[0].Id, CancellationToken.None));
        Assert.Equal(1, store.Calls);
        var calls = 0;
        var environmental = new EnvironmentSecretStore((_, _) => { calls++; throw new InvalidOperationException("synthetic-sensitive"); }, true);
        Assert.Null(await environmental.ResolveAsync("../not-a-reference", CancellationToken.None));
        Assert.Equal(0, calls);
        Assert.Null(await environmental.ResolveAsync("SYNTHETIC_KEY_0", CancellationToken.None));
    }

    /// <summary>Checked-in configuration contains references only and resolves no environment variables.</summary>
    [Fact]
    public async Task DefaultConfigurationHasOwnerMappingsWithoutReadingKeys()
    {
        var config = await ProviderConfiguration.LoadAsync(Path.Combine(ProviderTestData.RepositoryRoot(), "config/gemini.providers.json"), CancellationToken.None);
        Assert.Equal(new[] { "gemini-primary", "gemini-secondary", "gemini-backup" }, config.Providers.Select(p => p.Id));
        Assert.Equal(new[] { "LUMOS_GEMINI_KEY_01", "LUMOS_GEMINI_KEY_02", "LUMOS_GEMINI_KEY_03" }, config.Providers.Select(p => p.CredentialReference));
        Assert.All(config.Providers, p => Assert.False(p.AllowTransientFailoverTarget));
    }

    /// <summary>Invalid configuration cannot route secrets to arbitrary names/models or relax bounds.</summary>
    [Theory]
    [InlineData("providers")]
    [InlineData("duplicate-id")]
    [InlineData("duplicate-priority")]
    [InlineData("duplicate-reference")]
    [InlineData("reference")]
    [InlineData("model")]
    [InlineData("name")]
    [InlineData("price")]
    [InlineData("rate")]
    [InlineData("timeout")]
    [InlineData("attempts")]
    public void UnsafeConfigurationIsRejected(string kind)
    {
        var config = ProviderTestData.Configuration();
        var first = config.Providers[0];
        config = kind switch
        {
            "providers" => config with { Providers = [] },
            "duplicate-id" => config with { Providers = [first, first with { Priority = 1, CredentialReference = "SYNTHETIC_KEY_9" }] },
            "duplicate-priority" => config with { Providers = [first, first with { Id = "gemini-another", CredentialReference = "SYNTHETIC_KEY_9" }] },
            "duplicate-reference" => config with { Providers = [first, first with { Id = "gemini-another", Priority = 99 }] },
            "reference" => config with { Providers = [first with { CredentialReference = "not a reference" }] },
            "model" => config with { Providers = [first with { Model = "gemini-model?key=unsafe" }] },
            "name" => config with { Providers = [first with { Id = "untrusted diagnostic" }] },
            "price" => config with { Providers = [first with { InputUsdPerMillion = -1 }] },
            "rate" => config with { Providers = [first with { RequestsPerMinute = 0 }] },
            "timeout" => config with { RequestTimeoutMilliseconds = 0 },
            "attempts" => config with { MaxAttemptsPerProvider = 4 },
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };
        Assert.Throws<InvalidOperationException>(config.Validate);
    }

    /// <summary>Priority is stable and reported token/cost accounting distinguishes known values.</summary>
    [Fact]
    public async Task PriorityAndCostAccountingArePerProvider()
    {
        var config = ProviderTestData.Configuration();
        config = config with { Providers = config.Providers.Reverse().ToArray() };
        var transport = new FakeProviderTransport();
        var manager = ProviderTestData.Manager(config, transport);
        var request = new GenerationRequest("synthetic prompt");
        var first = await manager.GenerateAsync(request, CancellationToken.None);
        var second = await manager.GenerateAsync(request, CancellationToken.None);
        Assert.Equal(GenerationStatus.Succeeded, first.Status);
        Assert.Equal("gemini-provider-0", first.ProviderId);
        Assert.Equal(1, second.Attempts);
        var snapshots = await manager.GetSnapshotsAsync(CancellationToken.None);
        var usage = snapshots[0].Usage;
        Assert.Equal(2, usage.Attempts);
        Assert.Equal(2, usage.Successes);
        Assert.Equal(200, usage.KnownInputTokens);
        Assert.Equal(20, usage.KnownOutputTokens);
        Assert.Equal(10, usage.KnownThoughtTokens);
        Assert.Equal(40, usage.KnownCachedTokens);
        Assert.Equal(230, usage.KnownTotalTokens);
        Assert.Equal(0.00046m, usage.EstimatedCostUsd);
        Assert.Equal(ProviderHealth.Healthy, snapshots[0].Health);
        Assert.All(snapshots.Skip(1), s => Assert.Equal(0, s.Usage.Attempts));
    }

    /// <summary>Missing usage/prices stay unknown instead of reporting zero cost.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task UnknownUsageOrPricesRemainUnknown(bool missingUsage)
    {
        var config = ProviderTestData.Configuration(1);
        if (!missingUsage) config = config with { Providers = [config.Providers[0] with { InputUsdPerMillion = null }] };
        var transport = new FakeProviderTransport();
        if (missingUsage) transport.Replies.Enqueue(new(GenerationStatus.Succeeded, "OK", new()));
        var manager = ProviderTestData.Manager(config, transport);
        await manager.GenerateAsync(new("synthetic"), CancellationToken.None);
        var usage = (await manager.GetSnapshotsAsync(CancellationToken.None))[0].Usage;
        Assert.Null(usage.EstimatedCostUsd);
        Assert.Equal(missingUsage ? 0 : 1, usage.ResponsesWithUsage);
    }

    /// <summary>Failover needs both per-request authorization and target configuration approval.</summary>
    [Theory]
    [InlineData(false, false, 1)]
    [InlineData(false, true, 1)]
    [InlineData(true, false, 1)]
    [InlineData(true, true, 2)]
    public async Task TransientFailoverRequiresBothGates(bool caller, bool target, int expectedCalls)
    {
        var config = ProviderTestData.Configuration(2, target) with { MaxAttemptsPerProvider = 1 };
        var transport = new FakeProviderTransport();
        transport.Replies.Enqueue(ProviderTestData.Unavailable());
        transport.Replies.Enqueue(ProviderTestData.Success());
        var store = new SyntheticSecretStore();
        var manager = ProviderTestData.Manager(config, transport, store: store);
        var result = await manager.GenerateAsync(new("synthetic", AuthorizeTransientFailover: caller), CancellationToken.None);
        Assert.Equal(expectedCalls, transport.Providers.Count);
        Assert.Equal(Enumerable.Range(0, expectedCalls).Select(i => "SYNTHETIC_KEY_" + i), store.References);
        Assert.Equal(expectedCalls == 2 ? GenerationStatus.Succeeded : GenerationStatus.ServiceUnavailable, result.Status);
        if (expectedCalls == 2) Assert.Equal("gemini-provider-1", result.ProviderId);
    }

    /// <summary>Known quota/billing/policy restrictions stop all automatic routing, including future calls.</summary>
    [Fact]
    public async Task UsageRestrictionCreatesManagerWideHold()
    {
        var clock = new FakeResilienceClock();
        var transport = new FakeProviderTransport();
        transport.Replies.Enqueue(new(GenerationStatus.UsageRestricted, "", new(), TimeSpan.FromMinutes(10)));
        var manager = ProviderTestData.Manager(ProviderTestData.Configuration(), transport, clock);
        var first = await manager.GenerateAsync(new("synthetic", AuthorizeTransientFailover: true), CancellationToken.None);
        clock.Advance(TimeSpan.FromHours(1));
        var second = await manager.GenerateAsync(new("synthetic", AuthorizeTransientFailover: true), CancellationToken.None);
        Assert.Equal(GenerationStatus.UsageRestricted, first.Status);
        Assert.Equal(GenerationStatus.PolicyHold, second.Status);
        Assert.Single(transport.Providers);
        Assert.Equal(ProviderHealth.Restricted, (await manager.GetSnapshotsAsync(CancellationToken.None))[0].Health);
    }

    /// <summary>Nonavailability failures are never retried or sent to alternate projects.</summary>
    [Theory]
    [InlineData(GenerationStatus.AuthenticationFailed)]
    [InlineData(GenerationStatus.InvalidRequest)]
    [InlineData(GenerationStatus.ContentBlocked)]
    [InlineData(GenerationStatus.TransportFailure)]
    [InlineData(GenerationStatus.InvalidResponse)]
    public async Task NoFailoverForUncertainOrNontransientFailures(GenerationStatus status)
    {
        var transport = new FakeProviderTransport();
        transport.Replies.Enqueue(new(status, "", new()));
        var result = await ProviderTestData.Manager(ProviderTestData.Configuration(), transport)
            .GenerateAsync(new("synthetic", AuthorizeTransientFailover: true), CancellationToken.None);
        Assert.Equal(status, result.Status);
        Assert.Equal(1, result.Attempts);
        Assert.Single(transport.Providers);
    }

    /// <summary>Missing credentials fail closed before transport, without silently trying another key.</summary>
    [Fact]
    public async Task MissingCredentialStopsBeforeAnyAttempt()
    {
        var transport = new FakeProviderTransport();
        var manager = ProviderTestData.Manager(ProviderTestData.Configuration(), transport, store: new SyntheticSecretStore { Missing = true });
        var result = await manager.GenerateAsync(new("synthetic", AuthorizeTransientFailover: true), CancellationToken.None);
        Assert.Equal(GenerationStatus.MissingCredential, result.Status);
        Assert.Equal(0, result.Attempts);
        Assert.Empty(transport.Providers);
    }

    /// <summary>Retry-After is a minimum and exponential jitter is bounded and deterministic under the fake clock.</summary>
    [Fact]
    public async Task RetryAfterAndJitterAreHonored()
    {
        var clock = new FakeResilienceClock { Jitter = 0.5 };
        var config = ProviderTestData.Configuration(1) with { MaxAttemptsPerProvider = 3, BaseBackoffMilliseconds = 100, CircuitFailureThreshold = 10 };
        var transport = new FakeProviderTransport();
        transport.Replies.Enqueue(ProviderTestData.Unavailable(TimeSpan.FromSeconds(2)));
        transport.Replies.Enqueue(ProviderTestData.Unavailable());
        transport.Replies.Enqueue(ProviderTestData.Success());
        var manager = ProviderTestData.Manager(config, transport, clock);
        var result = await manager.GenerateAsync(new("synthetic"), CancellationToken.None);
        Assert.Equal(3, result.Attempts);
        Assert.Equal(new[] { TimeSpan.FromSeconds(2), TimeSpan.FromMilliseconds(225) }, clock.Delays);
        Assert.Equal(GenerationStatus.Succeeded, result.Status);
        Assert.Null((await manager.GetSnapshotsAsync(CancellationToken.None))[0].Usage.EstimatedCostUsd);
    }

    /// <summary>Long Retry-After does not get shortened to squeeze another request into the deadline.</summary>
    [Fact]
    public async Task RetryAfterBeyondDeadlineStopsWithoutAnotherAttempt()
    {
        var clock = new FakeResilienceClock();
        var transport = new FakeProviderTransport();
        transport.Replies.Enqueue(ProviderTestData.Unavailable(TimeSpan.FromDays(2)));
        var manager = ProviderTestData.Manager(ProviderTestData.Configuration(1), transport, clock);
        var result = await manager.GenerateAsync(new("synthetic"), CancellationToken.None);
        Assert.Equal(GenerationStatus.DeadlineExceeded, result.Status);
        Assert.Single(transport.Providers);
        Assert.Empty(clock.Delays);
        Assert.True((await manager.GetSnapshotsAsync(CancellationToken.None))[0].CooldownUntilUtc > clock.UtcNow.AddDays(1));
    }

    /// <summary>Open circuits refuse premature calls; one recovery probe closes after a success.</summary>
    [Fact]
    public async Task CircuitOpensCoolsDownAndRecovers()
    {
        var config = ProviderTestData.Configuration(1) with { MaxAttemptsPerProvider = 1, CircuitFailureThreshold = 2, CircuitOpenMilliseconds = 1000 };
        var transport = new FakeProviderTransport();
        transport.Replies.Enqueue(ProviderTestData.Unavailable());
        transport.Replies.Enqueue(ProviderTestData.Unavailable());
        transport.Replies.Enqueue(ProviderTestData.Success());
        var clock = new FakeResilienceClock();
        var manager = ProviderTestData.Manager(config, transport, clock);
        await manager.GenerateAsync(new("synthetic"), CancellationToken.None);
        Assert.Equal(GenerationStatus.CoolingDown, (await manager.GenerateAsync(new("synthetic"), CancellationToken.None)).Status);
        clock.Advance(TimeSpan.FromMilliseconds(251));
        await manager.GenerateAsync(new("synthetic"), CancellationToken.None);
        Assert.Equal(CircuitState.Open, (await manager.GetSnapshotsAsync(CancellationToken.None))[0].Circuit);
        Assert.Equal(GenerationStatus.CoolingDown, (await manager.GenerateAsync(new("synthetic"), CancellationToken.None)).Status);
        clock.Advance(TimeSpan.FromMilliseconds(1001));
        Assert.Equal(GenerationStatus.Succeeded, (await manager.GenerateAsync(new("synthetic"), CancellationToken.None)).Status);
        Assert.Equal(CircuitState.Closed, (await manager.GetSnapshotsAsync(CancellationToken.None))[0].Circuit);
        Assert.Equal(3, transport.Providers.Count);
    }

    /// <summary>Local rate limits cannot trigger cross-project routing, even when failover is authorized.</summary>
    [Fact]
    public async Task LocalRateGateNeverRoutesAroundItsLimit()
    {
        var config = ProviderTestData.Configuration(2);
        config = config with { Providers = config.Providers.Select(p => p with { RequestsPerMinute = 1 }).ToArray() };
        var clock = new FakeResilienceClock();
        var transport = new FakeProviderTransport();
        var manager = ProviderTestData.Manager(config, transport, clock);
        await manager.GenerateAsync(new("synthetic"), CancellationToken.None);
        var limited = await manager.GenerateAsync(new("synthetic", AuthorizeTransientFailover: true), CancellationToken.None);
        Assert.Equal(GenerationStatus.LocalRateLimited, limited.Status);
        Assert.Single(transport.Providers);
        clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal(GenerationStatus.Succeeded, (await manager.GenerateAsync(new("synthetic"), CancellationToken.None)).Status);
        Assert.Equal(2, transport.Providers.Count);
    }

    /// <summary>Caller cancellation and real deadline terminate a cooperative mock without retry/failover.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CancellationAndDeadlinesAreBounded(bool callerCancels)
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var transport = new FakeProviderTransport { Behavior = async ct =>
        {
            entered.TrySetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, ct);
            return ProviderTestData.Success();
        } };
        var config = ProviderTestData.Configuration() with { RequestTimeoutMilliseconds = callerCancels ? 5000 : 100 };
        var manager = ProviderTestData.Manager(config, transport);
        using var stop = new CancellationTokenSource();
        var work = manager.GenerateAsync(new("synthetic", AuthorizeTransientFailover: true), stop.Token);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        if (callerCancels) stop.Cancel();
        var result = await work.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(callerCancels ? GenerationStatus.Cancelled : GenerationStatus.DeadlineExceeded, result.Status);
        Assert.Single(transport.Providers);
        Assert.Equal(1, (await manager.GetSnapshotsAsync(CancellationToken.None))[0].Usage.Failures);
    }

    /// <summary>Invalid generation input is rejected before credential lookup or transport.</summary>
    [Theory]
    [InlineData("", 10)]
    [InlineData(" ", 10)]
    [InlineData("synthetic", 0)]
    [InlineData("synthetic", 1025)]
    public async Task RequestValidationPrecedesSecrets(string prompt, int tokens)
    {
        var store = new SyntheticSecretStore();
        var transport = new FakeProviderTransport();
        var manager = ProviderTestData.Manager(ProviderTestData.Configuration(), transport, store: store);
        Assert.Equal(GenerationStatus.InvalidRequest, (await manager.GenerateAsync(new(prompt, tokens), CancellationToken.None)).Status);
        Assert.Equal(0, store.Calls);
        Assert.Empty(transport.Providers);
    }

    /// <summary>Unacknowledged smoke testing fails before a credential lookup or provider call.</summary>
    [Fact]
    public async Task SmokeRequiresExplicitChargeAcknowledgment()
    {
        var store = new SyntheticSecretStore();
        var transport = new FakeProviderTransport();
        var verifier = new ProviderSmokeVerifier(store, transport);
        await Assert.ThrowsAsync<InvalidOperationException>(() => verifier.VerifyAsync(ProviderTestData.Configuration(), false, CancellationToken.None));
        Assert.Equal(0, store.Calls);
        Assert.Empty(transport.Providers);
    }

    /// <summary>Owner diagnostic checks are independent, one attempt each, even if policy/retry flags allow more.</summary>
    [Fact]
    public async Task MockedSmokeProbesEachProviderAtMostOnce()
    {
        var store = new SyntheticSecretStore();
        var transport = new FakeProviderTransport();
        transport.Replies.Enqueue(new(GenerationStatus.UsageRestricted, "", new()));
        transport.Replies.Enqueue(ProviderTestData.Unavailable());
        transport.Replies.Enqueue(ProviderTestData.Success());
        var config = ProviderTestData.Configuration() with { MaxAttemptsPerProvider = 3 };
        var results = await new ProviderSmokeVerifier(store, transport).VerifyAsync(config, true, CancellationToken.None);
        Assert.Equal(3, results.Count);
        Assert.Equal(config.Providers.Select(p => p.Id), transport.Providers);
        Assert.Equal(new[] { "SYNTHETIC_KEY_0", "SYNTHETIC_KEY_1", "SYNTHETIC_KEY_2" }, store.References);
        Assert.Equal(new[] { GenerationStatus.UsageRestricted, GenerationStatus.ServiceUnavailable, GenerationStatus.Succeeded }, results.Select(r => r.Status));
        Assert.All(results, result => Assert.True(result.ElapsedMilliseconds >= 0));
    }
}
