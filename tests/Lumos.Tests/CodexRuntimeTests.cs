using System.Text.Json;
using Lumos.Agent;
using Lumos.Contracts;

namespace Lumos.Tests;

/// <summary>Synthetic-only configuration, strict process plans and bounded event/lifecycle checks.</summary>
public sealed class CodexRuntimeTests
{
    private const string ValidEvents = """
        {"type":"thread.started","thread_id":"synthetic"}
        {"type":"turn.started"}
        {"type":"item.completed","item":{"type":"reasoning","text":"private-reasoning-never-return"}}
        {"type":"item.completed","item":{"type":"agent_message","text":"{\"findingCount\":0}"}}
        {"type":"turn.completed","usage":{"input_tokens":1,"output_tokens":1}}

        """;

    /// <summary>Workspace IDs cannot select arbitrary paths or bypass owner/synthetic approval.</summary>
    [Fact]
    public void WorkspaceRegistryRequiresApprovedCanonicalSyntheticGitIdentity()
    {
        using var fixture = new SyntheticCodexWorkspace();
        Assert.True(CodexWorkspaceRegistry.IsApproved(fixture.Definition));
        var registry = new CodexWorkspaceRegistry(fixture.Options);
        Assert.Equal("fixture", Assert.Single(registry.List()).Id);
        Assert.Null(registry.Find("../outside"));
        foreach (var invalid in new[]
        {
            fixture.Definition with { Approved = false }, fixture.Definition with { Synthetic = false },
            fixture.Definition with { Path = "relative" }, fixture.Definition with { Path = fixture.Root + @"\..\outside" },
            fixture.Definition with { Path = @"\\server\share" }, fixture.Definition with { Path = fixture.Root + ":stream" },
            fixture.Definition with { ExpectedOrigin = "https://example.invalid/another.git" },
            fixture.Definition with { ExpectedOrigin = "https://user:secret@example.invalid/repo" }
        }) Assert.False(CodexWorkspaceRegistry.IsApproved(invalid));
    }

    /// <summary>Unreviewed configuration, skills, instructions, secret filenames and Git includes are refused.</summary>
    [Theory]
    [InlineData("AGENTS.md")]
    [InlineData("SKILL.md")]
    [InlineData(".env")]
    [InlineData("secrets.json")]
    [InlineData("private.pem")]
    [InlineData(".codex")]
    [InlineData(".agents")]
    public void WorkspaceAuditRefusesUnreviewedSurfaces(string name)
    {
        using var fixture = new SyntheticCodexWorkspace();
        File.WriteAllText(Path.Combine(fixture.Root, name), "synthetic non-secret fixture");
        Assert.False(CodexWorkspaceRegistry.IsApproved(fixture.Definition));
    }

    /// <summary>CLI executable is explicitly canonical/native and hash-pinned, never a model-selected shell shim.</summary>
    [Fact]
    public async Task ExecutableValidationFailsClosed()
    {
        using var fixture = new SyntheticCodexWorkspace();
        Assert.True(await CodexPathPolicy.ExecutableAsync(fixture.Options, default));
        Assert.False(await CodexPathPolicy.ExecutableAsync(fixture.Options with { ExecutableSha256 = new string('0', 64) }, default));
        Assert.False(await CodexPathPolicy.ExecutableAsync(fixture.Options with { ExecutablePath = "codex.cmd" }, default));
        Assert.False(await CodexPathPolicy.ExecutableAsync(fixture.Options with { ExecutablePath = fixture.Root + @"\..\codex.exe" }, default));
    }

    /// <summary>Only fixed version/help probes; unsupported versions and absent controls cannot claim readiness.</summary>
    [Theory]
    [InlineData("codex-cli 0.179.0", true)]
    [InlineData("codex-cli 99.0.0", false)]
    [InlineData("raw sensitive auth error", false)]
    public async Task AvailabilityChecksKnownVersionAndRequiredControls(string version, bool supported)
    {
        using var fixture = new SyntheticCodexWorkspace();
        var factory = new FakeCodexChildFactory();
        factory.Children.Enqueue(new(version));
        factory.Children.Enqueue(new("--sandbox read-only --json --ephemeral --ignore-user-config --no-subagents stdin"));
        var runner = new CodexProcessRunner(fixture.Options, new UnverifiedCodexIsolationPolicy(), factory);
        var result = await runner.ProbeAsync(default);
        Assert.Equal(supported, result.NonInteractiveSupported);
        Assert.False(result.LiveExecutionEnabled);
        Assert.Equal(supported ? CodexErrorCode.IsolationUnverified : CodexErrorCode.UnsupportedVersion, result.Code);
        Assert.DoesNotContain("raw sensitive", JsonSerializer.Serialize(result));
        Assert.All(factory.Starts, s => Assert.DoesNotContain("-", s.ArgumentList));
    }

    /// <summary>Read-only help is insufficient unless all required automation controls exist.</summary>
    [Fact]
    public async Task MissingSandboxControlsStayUnsupported()
    {
        using var fixture = new SyntheticCodexWorkspace();
        var factory = new FakeCodexChildFactory();
        factory.Children.Enqueue(new("codex-cli 0.179.0"));
        factory.Children.Enqueue(new("--json --ephemeral stdin"));
        var result = await new CodexProcessRunner(fixture.Options, new UnverifiedCodexIsolationPolicy(), factory).ProbeAsync(default);
        Assert.Equal(CodexErrorCode.UnsupportedVersion, result.Code);
        Assert.False(result.LiveExecutionEnabled);
    }

    /// <summary>Production policy cannot be enabled through approved workspace/configuration alone.</summary>
    [Fact]
    public async Task ProductionGateBlocksBeforeAnyProcessStart()
    {
        using var fixture = new SyntheticCodexWorkspace();
        var factory = new FakeCodexChildFactory { Throw = true };
        var result = await new CodexProcessRunner(fixture.Options, new UnverifiedCodexIsolationPolicy(), factory)
            .ReviewAsync(fixture.Dispatch(), fixture.Definition, default);
        Assert.Equal(CodexErrorCode.IsolationUnverified, result.Code);
        Assert.Empty(factory.Starts);
    }

    /// <summary>Prompt injection remains stdin data; no inherited credentials, arbitrary flags, shell interpolation or bypass switches.</summary>
    [Fact]
    public async Task ProcessPlanIsFixedAndChildEnvironmentIsEmptyOfSecrets()
    {
        using var fixture = new SyntheticCodexWorkspace();
        var child = new FakeCodexChild(ValidEvents);
        var factory = new FakeCodexChildFactory();
        factory.Children.Enqueue(child);
        const string injection = "\" --dangerously-bypass-approvals-and-sandbox $(Get-Secret) ; launch-app";
        var result = await new CodexProcessRunner(fixture.Options, new VerifiedFakeCodexIsolation(), factory)
            .ReviewAsync(fixture.Dispatch(injection), fixture.Definition, default);
        Assert.Equal(CodexTaskState.Succeeded, result.State);
        Assert.Equal(0, result.Result!.FindingCount);
        var plan = Assert.Single(factory.Starts);
        Assert.False(plan.UseShellExecute);
        Assert.True(plan.CreateNoWindow);
        Assert.Contains("read-only", plan.ArgumentList);
        Assert.Contains("never", plan.ArgumentList);
        Assert.Contains("--no-daemon", plan.ArgumentList);
        Assert.DoesNotContain(injection, plan.ArgumentList);
        Assert.DoesNotContain("--dangerously-bypass-approvals-and-sandbox", plan.ArgumentList);
        Assert.Contains(injection, child.Stdin.ToString());
        Assert.All(plan.Environment.Keys, key => Assert.Equal("SystemRoot", key));
        Assert.DoesNotContain("private-reasoning", JsonSerializer.Serialize(result));
    }

    /// <summary>Structured completion and exit code are both mandatory; malformed/oversized output is not success.</summary>
    [Theory]
    [InlineData("malformed")]
    [InlineData("no-completion")]
    [InlineData("nonzero")]
    [InlineData("overflow")]
    [InlineData("source-injection")]
    public async Task InvalidProcessOutputCannotBecomeSuccess(string kind)
    {
        using var fixture = new SyntheticCodexWorkspace();
        var events = kind switch
        {
            "malformed" => "{not-json\n",
            "no-completion" => "{\"type\":\"thread.started\"}\n{\"type\":\"turn.started\"}\n",
            "overflow" => new string('x', CodexEventParser.LineLimit + 1),
            "source-injection" => "{\"type\":\"thread.started\"}\n{\"type\":\"turn.started\"}\n{\"type\":\"item.completed\",\"item\":{\"type\":\"agent_message\",\"text\":\"{\\\"findingCount\\\":0,\\\"source\\\":\\\"secret\\\"}\"}}\n{\"type\":\"turn.completed\"}\n",
            _ => ValidEvents
        };
        var factory = new FakeCodexChildFactory();
        var child = new FakeCodexChild(events, exit: kind == "nonzero" ? 2 : 0);
        factory.Children.Enqueue(child);
        var result = await new CodexProcessRunner(fixture.Options, new VerifiedFakeCodexIsolation(), factory)
            .ReviewAsync(fixture.Dispatch(), fixture.Definition, default);
        Assert.Equal(CodexTaskState.Failed, result.State);
        Assert.Null(result.Result);
        if (kind is "malformed" or "overflow") Assert.Equal(1, child.Terminations);
    }

    /// <summary>Start errors are sanitized; uncertain complete-tree termination is explicitly uncertain.</summary>
    [Fact]
    public async Task ProcessStartAndUnconfirmedTreeHaveSafeOutcomes()
    {
        using var fixture = new SyntheticCodexWorkspace();
        var throwing = new FakeCodexChildFactory { Throw = true };
        var failed = await new CodexProcessRunner(fixture.Options, new VerifiedFakeCodexIsolation(), throwing)
            .ReviewAsync(fixture.Dispatch(), fixture.Definition, default);
        Assert.Equal(CodexErrorCode.ProcessStartFailed, failed.Code);
        Assert.DoesNotContain("synthetic-sensitive", JsonSerializer.Serialize(failed));
        var factory = new FakeCodexChildFactory();
        var child = new FakeCodexChild("malformed", exit: 1) { TerminationConfirmed = false };
        factory.Children.Enqueue(child);
        var uncertain = await new CodexProcessRunner(fixture.Options, new VerifiedFakeCodexIsolation(), factory)
            .ReviewAsync(fixture.Dispatch(), fixture.Definition, default);
        Assert.Equal(CodexTaskState.Uncertain, uncertain.State);
        Assert.Equal(CodexErrorCode.TerminationUncertain, uncertain.Code);
        Assert.Equal(1, child.Terminations);
        Assert.True(child.Disposed);
    }

    /// <summary>Event/line/count limits and thought filtering hold independently of process transport.</summary>
    [Fact]
    public async Task ParserBoundsEventsAndRequiresValidatedNumericFinalResult()
    {
        var parser = new CodexEventParser();
        await parser.ReadAsync(new StringReader(ValidEvents), default);
        Assert.NotNull(parser.Result(0));
        Assert.Null(parser.Result(1));
        var overflow = new CodexEventParser();
        await Assert.ThrowsAsync<CodexOutputException>(() => overflow.ReadAsync(
            new StringReader("{\"type\":\"thread.started\"}\n{\"type\":\"turn.started\"}\n" + string.Concat(Enumerable.Repeat("{\"type\":\"item.started\"}\n", 129))), default));
        Assert.False(CodexOutputSanitizer.TryParse("{\"findingCount\":0,\"prompt\":\"private\"}", out _));
        Assert.False(CodexOutputSanitizer.TryParse("{\"findingCount\":-1}", out _));
        Assert.False(CodexOutputSanitizer.TryParse("{\"findingCount\":\"0\"}", out _));
    }

    /// <summary>Out-of-order, duplicate-field or trailing events cannot invent completion.</summary>
    [Theory]
    [InlineData("{\"type\":\"turn.completed\"}\n")]
    [InlineData("{\"type\":\"thread.started\",\"type\":\"turn.completed\"}\n")]
    public async Task ParserRejectsInvalidEventOrderAndDuplicateFields(string json) =>
        await Assert.ThrowsAsync<CodexOutputException>(() => new CodexEventParser().ReadAsync(new StringReader(json), default));

    /// <summary>One active run, one waiting slot and retained IDs prevent duplicate/reconnect execution.</summary>
    [Fact]
    public async Task QueueCapacityConcurrencyAndDeduplicationAreEnforced()
    {
        using var fixture = new SyntheticCodexWorkspace();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var runner = new FakeCodexRunner { Behavior = async (_, ct) => { await release.Task.WaitAsync(ct); return new(CodexTaskState.Succeeded, CodexErrorCode.None, new(0, 0, 3)); } };
        await using var harness = new CodexRuntimeHarness(fixture, runner, fixture.Options with { QueueCapacity = 1 });
        var first = fixture.Dispatch();
        var second = fixture.Dispatch();
        Assert.Equal(CodexErrorCode.None, await harness.Runtime.EnqueueAsync(first, default));
        await runner.Entered.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2));
        Assert.Equal(CodexErrorCode.None, await harness.Runtime.EnqueueAsync(second, default));
        Assert.Equal(CodexErrorCode.CapacityExceeded, await harness.Runtime.EnqueueAsync(fixture.Dispatch(), default));
        Assert.Equal(CodexErrorCode.DuplicateTask, await harness.Runtime.EnqueueAsync(first, default));
        Assert.Equal(CodexErrorCode.InvalidRequest, await harness.Runtime.EnqueueAsync(first with { ApprovalId = Guid.NewGuid() }, default));
        release.SetResult();
        await harness.WaitAsync(first.Proposal.TaskId, CodexTaskState.Succeeded);
        await harness.WaitAsync(second.Proposal.TaskId, CodexTaskState.Succeeded);
        Assert.Equal(2, runner.Calls);
        Assert.Equal(1, runner.MaxActive);
        Assert.Equal(CodexErrorCode.DuplicateTask, await harness.Runtime.EnqueueAsync(first, default));
        Assert.Equal(2, runner.Calls);
    }

    /// <summary>Wrong identity/protocol/approval cannot reach the process runner.</summary>
    [Theory]
    [InlineData("device")]
    [InlineData("protocol")]
    [InlineData("approval")]
    public async Task UnauthorizedDispatchNeverExecutes(string kind)
    {
        using var fixture = new SyntheticCodexWorkspace();
        var runner = new FakeCodexRunner();
        await using var harness = new CodexRuntimeHarness(fixture, runner);
        var request = fixture.Dispatch();
        request = kind switch
        {
            "device" => request with { Proposal = request.Proposal with { Request = request.Proposal.Request with { TargetDeviceId = "pc-two" } } },
            "protocol" => request with { ProtocolVersion = 999 },
            _ => request with { ApprovalId = Guid.Empty }
        };
        Assert.NotEqual(CodexErrorCode.None, await harness.Runtime.EnqueueAsync(request, default));
        Assert.Equal(0, runner.Calls);
    }

    /// <summary>Cancellation and deadline are cooperative but never inferred from mere signal delivery.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CancellationAndDeadlineReachTheOwnedRunner(bool timeout)
    {
        using var fixture = new SyntheticCodexWorkspace();
        var runner = new FakeCodexRunner { Behavior = async (_, ct) =>
        {
            try { await Task.Delay(Timeout.InfiniteTimeSpan, ct); }
            catch (OperationCanceledException) { return new(CodexTaskState.Cancelled, CodexErrorCode.Cancelled); }
            throw new InvalidOperationException();
        } };
        await using var harness = new CodexRuntimeHarness(fixture, runner);
        var dispatch = fixture.Dispatch();
        if (timeout)
        {
            var now = DateTimeOffset.UtcNow;
            dispatch = dispatch with { ApprovedAtUtc = now.AddSeconds(-2),
                Proposal = dispatch.Proposal with { CreatedAtUtc = now.AddSeconds(-30), ApprovalExpiresAtUtc = now.AddSeconds(-1), ExpiresAtUtc = now.AddMilliseconds(300) } };
        }
        await harness.Runtime.EnqueueAsync(dispatch, default);
        await runner.Entered.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2));
        if (!timeout) await harness.Runtime.CancelAsync(new(CodexProtocol.Version, dispatch.Proposal.TaskId, dispatch.ApprovalId), default);
        var result = await harness.WaitAsync(dispatch.Proposal.TaskId, timeout ? CodexTaskState.TimedOut : CodexTaskState.Cancelled);
        Assert.Null(result.Result);
        Assert.Equal(1, runner.Calls);
    }

    /// <summary>Expiry during final policy validation cannot crash the worker or launch a late process.</summary>
    [Fact]
    public async Task DeadlineCrossingDuringValidationDoesNotStartProcess()
    {
        using var fixture = new SyntheticCodexWorkspace();
        var now = DateTimeOffset.UtcNow;
        var clock = new ManualClock(now);
        var runner = new FakeCodexRunner();
        var runtime = new CodexRuntimeManager("pc-one", fixture.Options, runner, new AdvancingIsolation(clock), clock);
        var completed = new TaskCompletionSource<CodexTaskUpdate>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        var worker = runtime.RunAsync((update, _) => { if (update.State == CodexTaskState.TimedOut) completed.TrySetResult(update); return Task.CompletedTask; }, stop.Token);
        var dispatch = fixture.Dispatch() with { ApprovedAtUtc = now.AddSeconds(-2) };
        dispatch = dispatch with { Proposal = dispatch.Proposal with { CreatedAtUtc = now.AddSeconds(-30),
            ApprovalExpiresAtUtc = now.AddSeconds(-1), ExpiresAtUtc = now.AddMilliseconds(100) } };
        await runtime.EnqueueAsync(dispatch, stop.Token);
        var result = await completed.Task.WaitAsync(TimeSpan.FromSeconds(2));
        Assert.Equal(CodexErrorCode.Expired, result.Code);
        Assert.Equal(0, runner.Calls);
        stop.Cancel();
        await worker.WaitAsync(TimeSpan.FromSeconds(2));
    }

    private sealed class AdvancingIsolation(ManualClock clock) : ICodexIsolationPolicy
    {
        public CodexErrorCode Check(CodexWorkspaceDefinition workspace)
        { clock.Now = clock.Now.AddSeconds(1); return CodexErrorCode.None; }
    }

    /// <summary>Uncertain termination quarantines future execution, preserving at-most-one active process.</summary>
    [Fact]
    public async Task UncertainRuntimeCannotStartAnotherTask()
    {
        using var fixture = new SyntheticCodexWorkspace();
        var runner = new FakeCodexRunner { Behavior = (_, _) => Task.FromResult(new CodexRunResult(CodexTaskState.Uncertain, CodexErrorCode.TerminationUncertain)) };
        await using var harness = new CodexRuntimeHarness(fixture, runner);
        var dispatch = fixture.Dispatch();
        await harness.Runtime.EnqueueAsync(dispatch, default);
        await harness.WaitAsync(dispatch.Proposal.TaskId, CodexTaskState.Uncertain);
        Assert.False((await harness.Runtime.GetInfoAsync(default)).Availability.LiveExecutionEnabled);
        Assert.Equal(CodexErrorCode.TerminationUncertain, await harness.Runtime.EnqueueAsync(fixture.Dispatch(), default));
        Assert.Equal(1, runner.Calls);
    }
}
