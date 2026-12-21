using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using System.Text.Json;
using Lumos.Agent;
using Lumos.Brain;
using Lumos.Contracts;
using Microsoft.Win32.SafeHandles;

namespace Lumos.Tests;

/// <summary>Actual Windows reparse validation plus proposal, configuration and process-boundary regression checks.</summary>
public sealed class CodexSecurityTests
{
    /// <summary>Real non-admin directory junction and its descendants are refused, not just mocked attributes.</summary>
    [Fact]
    public void ActualWindowsJunctionCannotEscapeApprovedWorkspace()
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("Windows acceptance fixture required.");
        using var fixture = new SyntheticCodexWorkspace();
        var target = Path.Combine(fixture.Root, "owned-target");
        Directory.CreateDirectory(Path.Combine(target, "nested"));
        var link = Path.Combine(fixture.Root, "owned-junction");
        CreateJunction(link, target);
        try
        {
            Assert.True((File.GetAttributes(link) & FileAttributes.ReparsePoint) != 0);
            Assert.Null(CodexPathPolicy.Canonical(link, true));
            Assert.Null(CodexPathPolicy.Canonical(Path.Combine(link, "nested"), true));
            Assert.False(CodexWorkspaceRegistry.IsApproved(fixture.Definition));
            Assert.True(Directory.Exists(target));
        }
        finally { RemoveJunction(link, fixture.Root); }
    }

    /// <summary>Strict/optional configuration paths reject extensions safely and preserve an empty disabled capability.</summary>
    [Fact]
    public async Task InvalidOptionalConfigurationFailsClosedWithoutAffectingPingSetup()
    {
        using var fixture = new SyntheticCodexWorkspace();
        var config = Path.Combine(fixture.Root, "codex.invalid.json");
        File.WriteAllText(config, """{"workspaces":[],"enableLive":true,"extraSecret":"synthetic-not-a-key"}""");
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => CodexExecutionOptions.LoadAsync(config, default));
        Assert.DoesNotContain("synthetic-not", error.Message);
        var disabled = await CodexExecutionOptions.LoadOptionalAsync(config, default);
        Assert.Null(disabled.ExecutablePath);
        Assert.Empty(disabled.Workspaces);
        Assert.Throws<InvalidOperationException>(() => new CodexExecutionOptions { QueueCapacity = 9 }.Validate());
        Assert.Throws<InvalidOperationException>(() => new CodexExecutionOptions { RecordCapacity = 0 }.Validate());
        Assert.Throws<InvalidOperationException>(() => new CodexExecutionOptions { Workspaces = [fixture.Definition, fixture.Definition] }.Validate());
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => CodexExecutionOptions.LoadAsync(config, cancelled.Token));
    }

    /// <summary>JSON arguments cannot infer owner approval, source consent, paths, cancellation or CLI options.</summary>
    [Theory]
    [InlineData("codex_review", """{"targetDeviceId":"pc-one","workspaceId":"fixture","instruction":"Review.","approved":true}""")]
    [InlineData("codex_review", """{"targetDeviceId":"pc-one","workspaceId":"fixture","instruction":"Review.","flags":"--sandbox danger-full-access"}""")]
    [InlineData("codex_review", """{"targetDeviceId":"pc-one","workspaceId":"../other","instruction":"Review."}""")]
    [InlineData("codex_review", """{"targetDeviceId":"pc-one","workspaceId":"fixture","instruction":{"command":"run"}}""")]
    [InlineData("codex_status", """{"targetDeviceId":"pc-one","targetDeviceId":"pc-two"}""")]
    [InlineData("codex_task_status", """{"taskId":"00000000-0000-0000-0000-000000000000"}""")]
    [InlineData("codex_task_status", """{"taskId":"not-a-guid"}""")]
    public void AdditionalFieldsAndInvalidCodexArgumentsAreRejected(string name, string arguments)
    {
        using var document = JsonDocument.Parse(arguments);
        Assert.False(ToolRegistry.CreateWithCodex().TryBind(name, document.RootElement, out _));
    }

    /// <summary>Approval and cancellation have no model declaration; proposal policy requires separate explicit opt-in.</summary>
    [Fact]
    public void ModelRegistryCannotAuthorizeOrCancelExecution()
    {
        var registry = ToolRegistry.CreateWithCodex();
        Assert.Equal(6, registry.Definitions.Count);
        Assert.Null(registry.Find("codex_approve"));
        Assert.Null(registry.Find("codex_cancel"));
        Assert.Null(registry.Find("codex_implement"));
        var definition = registry.Find(ToolNames.CodexReview)!;
        Assert.Equal(ToolRisk.ProposalOnly, definition.Risk);
        var context = new ToolExecutionContext("owner", true, Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.UtcNow.AddSeconds(20));
        var policy = new OwnerToolAuthorizationPolicy();
        Assert.False(policy.IsAuthorized(context, definition));
        Assert.True(policy.IsAuthorized(context with { AllowCodexTools = true }, definition));
        Assert.False(policy.IsAuthorized(context with { AllowCodexTools = true, IsAuthenticatedOwner = false }, definition));
        Assert.Throws<InvalidOperationException>(() => new ToolRegistry([definition with { Risk = ToolRisk.ReadOnly }]));
    }

    /// <summary>Raw stdout/stderr/parent exit cannot prove tree termination; only the owned child handle is targeted.</summary>
    [Fact]
    public async Task ParentExitWithoutTreeProofIsUncertainAndAttemptsOwnedCleanup()
    {
        using var fixture = new SyntheticCodexWorkspace();
        var child = new FakeCodexChild("""
            {"type":"thread.started"}
            {"type":"turn.started"}
            {"type":"item.completed","item":{"type":"agent_message","text":"{\"findingCount\":0}"}}
            {"type":"turn.completed"}

            """) { TreeCompletionConfirmed = false, TerminationConfirmed = false };
        var factory = new FakeCodexChildFactory();
        factory.Children.Enqueue(child);
        var result = await new CodexProcessRunner(fixture.Options, new VerifiedFakeCodexIsolation(), factory)
            .ReviewAsync(fixture.Dispatch(), fixture.Definition, default);
        Assert.Equal(CodexTaskState.Uncertain, result.State);
        Assert.Equal(1, child.Terminations);
        Assert.True(child.Disposed);
        Assert.Single(factory.Starts);
    }

    /// <summary>Cancellation is delivered only to the process created by the trusted factory.</summary>
    [Fact]
    public async Task ProcessCancellationUsesOwnedHandleAndConfirmedTermination()
    {
        using var fixture = new SyntheticCodexWorkspace();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var child = new FakeCodexChild("") { WaitBehavior = async ct =>
        { entered.TrySetResult(); await Task.Delay(Timeout.InfiniteTimeSpan, ct); } };
        var foreign = new FakeCodexChild("");
        var factory = new FakeCodexChildFactory();
        factory.Children.Enqueue(child);
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var pending = new CodexProcessRunner(fixture.Options, new VerifiedFakeCodexIsolation(), factory)
            .ReviewAsync(fixture.Dispatch(), fixture.Definition, stop.Token);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(2));
        stop.Cancel();
        var result = await pending.WaitAsync(TimeSpan.FromSeconds(2));
        Assert.Equal(CodexTaskState.Cancelled, result.State);
        Assert.Equal(1, child.Terminations);
        Assert.Equal(0, foreign.Terminations);
        Assert.False(foreign.Disposed);
        foreign.Dispose();
    }

    /// <summary>Both streams, not just final text, have hard limits.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task StreamLimitsRejectStdoutAndStderr(bool stderr)
    {
        using var fixture = new SyntheticCodexWorkspace();
        var huge = new string('x', CodexEventParser.StreamLimit + 1);
        var child = new FakeCodexChild(stderr ? "" : huge, stderr ? huge : "");
        var factory = new FakeCodexChildFactory();
        factory.Children.Enqueue(child);
        var result = await new CodexProcessRunner(fixture.Options, new VerifiedFakeCodexIsolation(), factory)
            .ReviewAsync(fixture.Dispatch(), fixture.Definition, default);
        Assert.Equal(CodexErrorCode.OutputLimitExceeded, result.Code);
        Assert.Equal(CodexTaskState.Failed, result.State);
        Assert.Equal(1, child.Terminations);
    }

    /// <summary>An output violation requests cleanup immediately without waiting for a long-running child.</summary>
    [Fact]
    public async Task OutputViolationDoesNotWaitForProcessExit()
    {
        using var fixture = new SyntheticCodexWorkspace();
        var child = new FakeCodexChild(new string('x', CodexEventParser.LineLimit + 1))
        { WaitBehavior = ct => Task.Delay(Timeout.InfiniteTimeSpan, ct) };
        var factory = new FakeCodexChildFactory();
        factory.Children.Enqueue(child);
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var result = await new CodexProcessRunner(fixture.Options, new VerifiedFakeCodexIsolation(), factory)
            .ReviewAsync(fixture.Dispatch(), fixture.Definition, stop.Token).WaitAsync(TimeSpan.FromSeconds(2));
        Assert.Equal(CodexErrorCode.OutputLimitExceeded, result.Code);
        Assert.Equal(1, child.Terminations);
    }

    /// <summary>Even a trusted runner rechecks approval shape before any child start.</summary>
    [Fact]
    public async Task RunnerRefusesMissingApprovalAndExpiredDispatch()
    {
        using var fixture = new SyntheticCodexWorkspace();
        var factory = new FakeCodexChildFactory { Throw = true };
        var runner = new CodexProcessRunner(fixture.Options, new VerifiedFakeCodexIsolation(), factory);
        var invalid = await runner.ReviewAsync(fixture.Dispatch() with { ApprovalId = Guid.Empty }, fixture.Definition, default);
        Assert.Equal(CodexErrorCode.InvalidRequest, invalid.Code);
        var now = DateTimeOffset.UtcNow;
        var expired = fixture.Dispatch() with { ApprovedAtUtc = now.AddSeconds(-4) };
        expired = expired with { Proposal = expired.Proposal with { CreatedAtUtc = now.AddSeconds(-30),
            ApprovalExpiresAtUtc = now.AddSeconds(-3), ExpiresAtUtc = now.AddSeconds(-1) } };
        var refused = await runner.ReviewAsync(expired, fixture.Definition, default);
        Assert.NotEqual(CodexTaskState.Succeeded, refused.State);
        Assert.Empty(factory.Starts);
    }

    /// <summary>Indirect Git objects and executable Git configuration cannot escape the reviewed fixture boundary.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void GitAlternatesAndExecutableSettingsAreRejected(bool alternate)
    {
        using var fixture = new SyntheticCodexWorkspace();
        if (alternate)
        {
            Directory.CreateDirectory(Path.Combine(fixture.Root, ".git", "objects", "info"));
            File.WriteAllText(Path.Combine(fixture.Root, ".git", "objects", "info", "alternates"), "outside-object-store");
        }
        else File.AppendAllText(Path.Combine(fixture.Root, ".git", "config"), "[core]\npager = unreviewed-command\n");
        Assert.False(CodexWorkspaceRegistry.IsApproved(fixture.Definition));
    }

    [SupportedOSPlatform("windows")]
    private static void CreateJunction(string link, string target)
    {
        // Both paths are owned fixture children. No shell, privilege elevation or external target.
        Directory.CreateDirectory(link);
        var substitute = Encoding.Unicode.GetBytes(@"\??\" + target);
        var print = Encoding.Unicode.GetBytes(target);
        var buffer = new byte[16 + substitute.Length + 2 + print.Length + 2];
        using (var writer = new BinaryWriter(new MemoryStream(buffer)))
        {
            writer.Write(0xA0000003u);
            writer.Write((ushort)(buffer.Length - 8)); writer.Write((ushort)0);
            writer.Write((ushort)0); writer.Write((ushort)substitute.Length);
            writer.Write((ushort)(substitute.Length + 2)); writer.Write((ushort)print.Length);
            writer.Write(substitute); writer.Write((ushort)0); writer.Write(print); writer.Write((ushort)0);
        }
        using var handle = CreateFile(link, 0x40000000, 0, IntPtr.Zero, 3, 0x02200000, IntPtr.Zero);
        if (handle.IsInvalid || !DeviceIoControl(handle, 0x000900A4, buffer, buffer.Length, IntPtr.Zero, 0, out _, IntPtr.Zero))
            throw new InvalidOperationException("Synthetic junction setup failed with Windows code " + Marshal.GetLastWin32Error());
    }

    [DllImport("kernel32.dll", EntryPoint = "CreateFileW", CharSet = CharSet.Unicode, SetLastError = true)]
    [SupportedOSPlatform("windows")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern SafeFileHandle CreateFile(string path, uint access, uint sharing, IntPtr security, uint creation, uint flags, IntPtr template);

    [SupportedOSPlatform("windows")]
    private static void RemoveJunction(string link, string fixtureRoot)
    {
        var boundary = Path.GetFullPath(fixtureRoot) + Path.DirectorySeparatorChar;
        if (!Path.GetFullPath(link).StartsWith(boundary, StringComparison.OrdinalIgnoreCase)
            || (File.GetAttributes(link) & FileAttributes.ReparsePoint) == 0) throw new InvalidOperationException("Owned junction cleanup boundary.");
        using (var handle = CreateFile(link, 0x40000000, 0, IntPtr.Zero, 3, 0x02200000, IntPtr.Zero))
        {
            var header = new byte[8];
            BitConverter.GetBytes(0xA0000003u).CopyTo(header, 0);
            if (handle.IsInvalid || !DeviceIoControl(handle, 0x000900AC, header, header.Length, IntPtr.Zero, 0, out _, IntPtr.Zero))
                throw new InvalidOperationException("Owned junction unlink failed.");
        }
        Directory.Delete(link, false);
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeviceIoControl(SafeFileHandle handle, uint code, byte[] input, int inputLength,
        IntPtr output, int outputLength, out int bytesReturned, IntPtr overlapped);
}
