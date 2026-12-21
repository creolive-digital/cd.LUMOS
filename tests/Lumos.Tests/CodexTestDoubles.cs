using System.Diagnostics;
using System.Security.Cryptography;
using System.Threading.Channels;
using Lumos.Agent;
using Lumos.Contracts;

namespace Lumos.Tests;

/// <summary>Owned repository-local synthetic Git fixture; no credentials or real CLI generation.</summary>
internal sealed class SyntheticCodexWorkspace : IDisposable
{
    internal string Root { get; } = Path.Combine(ProviderTestData.RepositoryRoot(), "artifacts", "task0204", "workspaces", Guid.NewGuid().ToString("N"));
    internal CodexWorkspaceDefinition Definition { get; }
    internal CodexExecutionOptions Options { get; }
    internal string FakeExecutable { get; }

    internal SyntheticCodexWorkspace()
    {
        Directory.CreateDirectory(Path.Combine(Root, ".git", "objects"));
        Directory.CreateDirectory(Path.Combine(Root, ".git", "refs", "heads"));
        File.WriteAllText(Path.Combine(Root, ".git", "HEAD"), "ref: refs/heads/main\n");
        File.WriteAllText(Path.Combine(Root, ".git", "config"), "[core]\nrepositoryformatversion = 0\nbare = false\n[remote \"origin\"]\nurl = https://example.invalid/lumos-synthetic.git\n");
        File.WriteAllText(Path.Combine(Root, "Example.cs"), "public static class Example { public static int Add(int a, int b) => a + b; }\n");
        FakeExecutable = Path.Combine(Root, "fake-codex.exe");
        File.WriteAllBytes(FakeExecutable, "MZ_SYNTHETIC_NONEXECUTABLE_FIXTURE"u8.ToArray());
        Definition = new("fixture", "Synthetic review fixture", Root, "https://example.invalid/lumos-synthetic.git", true, true);
        Options = new()
        {
            Workspaces = [Definition], ExecutablePath = FakeExecutable,
            ExecutableSha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(FakeExecutable)))
        };
    }

    internal CodexDispatch Dispatch(string? instruction = null)
    {
        var now = DateTimeOffset.UtcNow;
        return new(CodexProtocol.Version, Guid.NewGuid(),
            new(Guid.NewGuid(), new("pc-one", "fixture", instruction ?? "Review the harmless Add function."),
                now, now.AddMinutes(2), now.AddMinutes(10)), now);
    }

    public void Dispose()
    {
        var boundary = Path.GetFullPath(Path.Combine(ProviderTestData.RepositoryRoot(), "artifacts", "task0204", "workspaces")) + Path.DirectorySeparatorChar;
        var target = Path.GetFullPath(Root);
        if (!target.StartsWith(boundary, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("Fixture cleanup boundary.");
        if (Directory.Exists(target)) Directory.Delete(target, true);
    }
}

/// <summary>Only test constructors inject this fake; production has no enable-isolation toggle.</summary>
internal sealed class VerifiedFakeCodexIsolation : ICodexIsolationPolicy
{
    public CodexErrorCode Check(CodexWorkspaceDefinition workspace) => CodexErrorCode.None;
}

internal sealed class FakeCodexRunner : ICodexProcessRunner
{
    internal int Calls;
    internal int Active;
    internal int MaxActive;
    internal int Probes;
    internal Channel<CodexDispatch> Entered { get; } = Channel.CreateUnbounded<CodexDispatch>();
    internal Func<CodexDispatch, CancellationToken, Task<CodexRunResult>>? Behavior { get; init; }
    public Task<CodexAvailability> ProbeAsync(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        Probes++;
        return Task.FromResult(new CodexAvailability(true, "0.179.0", true, true, true, CodexErrorCode.None));
    }
    public async Task<CodexRunResult> ReviewAsync(CodexDispatch dispatch, CodexWorkspaceDefinition workspace, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        Interlocked.Increment(ref Calls);
        var active = Interlocked.Increment(ref Active);
        MaxActive = Math.Max(MaxActive, active);
        Entered.Writer.TryWrite(dispatch);
        try { return Behavior is null ? new(CodexTaskState.Succeeded, CodexErrorCode.None, new(0, 0, 3)) : await Behavior(dispatch, token); }
        finally { Interlocked.Decrement(ref Active); }
    }
}

internal sealed class CodexRuntimeHarness : IAsyncDisposable
{
    private readonly CancellationTokenSource _stop = new(TimeSpan.FromSeconds(20));
    private readonly Channel<CodexTaskUpdate> _updates = Channel.CreateUnbounded<CodexTaskUpdate>();
    private readonly Task _work;
    internal CodexRuntimeManager Runtime { get; }
    internal CodexRuntimeHarness(SyntheticCodexWorkspace fixture, FakeCodexRunner runner, CodexExecutionOptions? options = null, bool verified = true)
    {
        Runtime = new("pc-one", options ?? fixture.Options, runner, verified ? new VerifiedFakeCodexIsolation() : null);
        _work = Runtime.RunAsync((update, _) => { _updates.Writer.TryWrite(update); return Task.CompletedTask; }, _stop.Token);
    }
    internal async Task<CodexTaskUpdate> WaitAsync(Guid taskId, CodexTaskState state)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        while (true)
        {
            var update = await _updates.Reader.ReadAsync(deadline.Token);
            if (update.TaskId == taskId && update.State == state) return update;
        }
    }
    public async ValueTask DisposeAsync() { _stop.Cancel(); await _work.WaitAsync(TimeSpan.FromSeconds(10)); _stop.Dispose(); }
}

internal sealed class FakeCodexChildFactory : ICodexChildFactory
{
    internal List<ProcessStartInfo> Starts { get; } = [];
    internal Queue<FakeCodexChild> Children { get; } = new();
    internal bool Throw { get; init; }
    public ICodexChildProcess Start(ProcessStartInfo start)
    {
        Starts.Add(start);
        if (Throw) throw new InvalidOperationException("synthetic-sensitive-process-diagnostic");
        return Children.Dequeue();
    }
}

internal sealed class FakeCodexChild(string stdout, string stderr = "", int exit = 0) : ICodexChildProcess
{
    public TextReader Stdout { get; } = new StringReader(stdout);
    public TextReader Stderr { get; } = new StringReader(stderr);
    public TextWriter Stdin { get; } = new StringWriter();
    public int ExitCode => exit;
    public bool TreeCompletionConfirmed { get; init; } = true;
    internal bool TerminationConfirmed { get; init; } = true;
    internal int Terminations;
    internal bool Disposed;
    internal Func<CancellationToken, Task>? WaitBehavior { get; init; }
    public Task WaitAsync(CancellationToken token) => WaitBehavior?.Invoke(token) ?? Task.CompletedTask;
    public Task<bool> TerminateAsync(CancellationToken token) { Terminations++; return Task.FromResult(TerminationConfirmed); }
    public void Dispose() { Disposed = true; }
}
