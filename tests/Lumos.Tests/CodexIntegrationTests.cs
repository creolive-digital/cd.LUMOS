using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Lumos.Agent;
using Lumos.Brain;
using Lumos.Cloud;
using Lumos.Contracts;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;
using Xunit.Abstractions;

namespace Lumos.Tests;

/// <summary>Actual authenticated loopback Cloud/Agent sockets; Codex and Gemini execution are synthetic only.</summary>
public sealed class CodexIntegrationTests(ITestOutputHelper output)
{
    /// <summary>Separate exact approval dispatches once through real SignalR, correlates result and preserves ping.</summary>
    [Fact]
    public async Task ExactOwnerApprovalRunsFakeCodexThroughRealSignalR()
    {
        using var fixture = new SyntheticCodexWorkspace();
        var runner = new FakeCodexRunner();
        var runtime = Runtime(fixture, runner);
        await using var host = await LocalTestHost.StartAsync();
        await using var agent = new RunningAgent(host.Address, host.Logs, runtime);
        await agent.RegisteredAsync();
        var availability = await host.Owner.GetFromJsonAsync<CodexDiscoveryResponse>("/api/codex/pc-one/availability", host.Deadline.Token);
        Assert.True(availability!.Availability!.Installed);
        var workspaces = await host.Owner.GetFromJsonAsync<CodexDiscoveryResponse>("/api/codex/pc-one/workspaces", host.Deadline.Token);
        Assert.Equal("fixture", Assert.Single(workspaces!.Workspaces!).Id);
        var proposal = await ProposeAsync(host);
        Assert.Equal(CodexTaskState.AwaitingApproval, proposal.State);
        Assert.Equal(0, runner.Calls);
        using var mutation = await host.Owner.PostAsJsonAsync($"/api/codex/tasks/{proposal.Proposal.TaskId}/approve",
            new CodexApproveRequest(proposal.Proposal with { Request = proposal.Proposal.Request with { Instruction = "Changed after proposal." } }, true), host.Deadline.Token);
        Assert.Equal(HttpStatusCode.BadRequest, mutation.StatusCode);
        Assert.Equal(0, runner.Calls);
        using var approved = await ApproveAsync(host, proposal);
        Assert.Equal(HttpStatusCode.Accepted, approved.StatusCode);
        var completed = await WaitAsync(host, proposal.Proposal.TaskId, CodexTaskState.Succeeded);
        Assert.NotNull(completed.ApprovalId);
        Assert.Equal(0, completed.Result!.ExitCode);
        Assert.Equal(0, completed.Result.FindingCount);
        Assert.Equal(1, runner.Calls);
        Assert.Equal(proposal.Proposal, (await runner.Entered.Reader.ReadAsync(host.Deadline.Token)).Proposal);
        using var replay = await ApproveAsync(host, proposal);
        Assert.Equal(HttpStatusCode.Conflict, replay.StatusCode);
        var result = await host.Owner.GetFromJsonAsync<CodexResultResponse>($"/api/codex/tasks/{proposal.Proposal.TaskId}/result", host.Deadline.Token);
        Assert.Equal(proposal.Proposal.TaskId, result!.TaskId);
        Assert.Equal(CodexErrorCode.None, result.Code);
        var json = JsonSerializer.Serialize(result);
        Assert.DoesNotContain(fixture.Root, json);
        Assert.DoesNotContain(proposal.Proposal.Request.Instruction, json);
        var ping = host.Request();
        using var sent = await host.Owner.PostAsJsonAsync("/api/tasks", ping, host.Deadline.Token);
        Assert.Equal(HttpStatusCode.Accepted, sent.StatusCode);
        Assert.Equal("pong", (await host.WaitForResultAsync(ping.TaskId)).Result!.Output);
        Assert.Equal(1, agent.Runtime.Executor.ExecutionCount);
        output.WriteLine($"FAKE CODEX + REAL SIGNALR E2E: taskId={completed.Proposal.TaskId} approvalId={completed.ApprovalId} state={completed.State} exitCode={completed.Result.ExitCode} findingCount={completed.Result.FindingCount} runs={runner.Calls}");
    }

    /// <summary>Every Codex route preserves Owner/Device separation before resource access or approval.</summary>
    [Theory]
    [InlineData("missing", 401)]
    [InlineData("invalid", 401)]
    [InlineData("device", 403)]
    public async Task AllCodexRoutesRequireOwner(string kind, int expected)
    {
        await using var host = await LocalTestHost.StartAsync();
        using var client = host.Client(kind == "missing" ? null : kind == "device" ? LocalTestHost.DeviceToken : "invalid");
        var id = Guid.NewGuid();
        foreach (var route in new[] { "/api/codex/pc-one/availability", "/api/codex/pc-one/workspaces",
            $"/api/codex/tasks/{id}", $"/api/codex/tasks/{id}/result" })
        {
            using var response = await client.GetAsync(route, host.Deadline.Token);
            Assert.Equal(expected, (int)response.StatusCode);
        }
        foreach (var route in new[] { "/api/codex/tasks", $"/api/codex/tasks/{id}/approve",
            $"/api/codex/tasks/{id}/reject", $"/api/codex/tasks/{id}/cancel" })
        {
            using var response = await client.PostAsJsonAsync(route, new { }, host.Deadline.Token);
            Assert.Equal(expected, (int)response.StatusCode);
        }
    }

    /// <summary>Paths, CLI flags, approval inference and malformed review payloads are refused before dispatch.</summary>
    [Theory]
    [InlineData("""{"targetDeviceId":"pc-one","workspaceId":"fixture","instruction":"review","executable":"cmd.exe"}""")]
    [InlineData("""{"targetDeviceId":"pc-one","workspaceId":"fixture","instruction":"review","flags":["--dangerously-bypass-approvals-and-sandbox"]}""")]
    [InlineData("""{"targetDeviceId":"pc-one","workspaceId":"../outside","instruction":"review"}""")]
    [InlineData("""{"targetDeviceId":"pc-one","workspaceId":"fixture","instruction":"","kind":"ReadOnlyReview"}""")]
    [InlineData("""{"targetDeviceId":"pc-one","workspaceId":"fixture","instruction":"review","approved":true}""")]
    [InlineData("""{"targetDeviceId":"pc-one","workspaceId":"fixture","instruction":"review","timeoutSeconds":301}""")]
    [InlineData("""{"targetDeviceId":"pc-one","workspaceId":"fixture","instruction":"review","kind":1}""")]
    public async Task ProposalCannotSupplyPathsFlagsOrAuthorization(string json)
    {
        await using var host = await LocalTestHost.StartAsync();
        using var body = new StringContent(json, Encoding.UTF8, "application/json");
        using var response = await host.Owner.PostAsync("/api/codex/tasks", body, host.Deadline.Token);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.DoesNotContain(json, await response.Content.ReadAsStringAsync(host.Deadline.Token));
    }

    /// <summary>Proposal expiry, rejection and foreign ownership cannot be converted to execution approval.</summary>
    [Fact]
    public async Task ExpiryRejectionAndOwnerIsolationAreEnforced()
    {
        using var fixture = new SyntheticCodexWorkspace();
        var runner = new FakeCodexRunner();
        var clock = new ManualClock(DateTimeOffset.UtcNow);
        await using var host = await LocalTestHost.StartAsync(clock: clock);
        await using var agent = new RunningAgent(host.Address, host.Logs, Runtime(fixture, runner));
        await agent.RegisteredAsync();
        var tasks = host.App.Services.GetRequiredService<CodexTaskCoordinator>();
        var first = await tasks.ProposeAsync("owner-a", new("pc-one", "fixture", "Review safe fixture."), host.Deadline.Token);
        var id = first.Task!.Proposal.TaskId;
        Assert.Equal(CodexErrorCode.NotFound, tasks.Get("owner-b", id).Code);
        Assert.Equal(CodexErrorCode.NotFound, (await tasks.ApproveAsync("owner-b", id, new(first.Task.Proposal, true), host.Deadline.Token)).Code);
        Assert.Equal(CodexTaskState.Rejected, tasks.Reject("owner-a", id).Task!.State);
        Assert.Equal(CodexErrorCode.AlreadyDecided, (await tasks.ApproveAsync("owner-a", id, new(first.Task.Proposal, true), host.Deadline.Token)).Code);
        var expired = await ProposeAsync(host);
        clock.Now = clock.Now.AddMinutes(3);
        using var approve = await ApproveAsync(host, expired);
        Assert.Equal(HttpStatusCode.Conflict, approve.StatusCode);
        Assert.Equal(CodexTaskState.TimedOut, tasks.Get("owner", expired.Proposal.TaskId).Task!.State);
        Assert.Equal(0, runner.Calls);
    }

    /// <summary>Approval cannot confirm an altered operation, workspace, target, deadline, ID or instruction.</summary>
    [Theory]
    [InlineData("confirmation")]
    [InlineData("workspace")]
    [InlineData("target")]
    [InlineData("operation")]
    [InlineData("deadline")]
    [InlineData("task")]
    public async Task EveryImmutableApprovalBindingIsEnforced(string field)
    {
        using var fixture = new SyntheticCodexWorkspace();
        var runner = new FakeCodexRunner();
        await using var host = await LocalTestHost.StartAsync();
        await using var agent = new RunningAgent(host.Address, host.Logs, Runtime(fixture, runner));
        await agent.RegisteredAsync();
        var task = await ProposeAsync(host);
        var proposal = field switch
        {
            "workspace" => task.Proposal with { Request = task.Proposal.Request with { WorkspaceId = "other" } },
            "target" => task.Proposal with { Request = task.Proposal.Request with { TargetDeviceId = "pc-two" } },
            "operation" => task.Proposal with { Request = task.Proposal.Request with { Kind = (CodexExecutionKind)999 } },
            "deadline" => task.Proposal with { ExpiresAtUtc = task.Proposal.ExpiresAtUtc.AddSeconds(-1) },
            "task" => task.Proposal with { TaskId = Guid.NewGuid() },
            _ => task.Proposal
        };
        using var refused = await host.Owner.PostAsJsonAsync($"/api/codex/tasks/{task.Proposal.TaskId}/approve",
            new CodexApproveRequest(proposal, field != "confirmation"), host.Deadline.Token);
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Equal(0, runner.Calls);
    }

    /// <summary>Actual device identity and single-use approval correlate state; unrelated/unknown/invalid reports fail.</summary>
    [Fact]
    public async Task UnrelatedDeviceAndInvalidTransitionsCannotForgeResults()
    {
        using var fixture = new SyntheticCodexWorkspace();
        var runner = new FakeCodexRunner();
        await using var host = await LocalTestHost.StartAsync();
        await using var agent = new RunningAgent(host.Address, host.Logs, Runtime(fixture, runner));
        await agent.RegisteredAsync();
        await using var other = await host.ConnectAsync(LocalTestHost.OtherToken);
        var proposal = await ProposeAsync(host);
        using var approved = await ApproveAsync(host, proposal);
        var completed = await WaitAsync(host, proposal.Proposal.TaskId, CodexTaskState.Succeeded);
        var forged = new CodexTaskUpdate(1, completed.Proposal.TaskId, completed.ApprovalId!.Value,
            CodexTaskState.Succeeded, CodexErrorCode.None, new(0, 0, 3), DateTimeOffset.UtcNow);
        Assert.Equal(CodexErrorCode.Forbidden, await other.InvokeAsync<CodexErrorCode>("ReportCodexUpdate", forged, host.Deadline.Token));
        Assert.Equal(CodexErrorCode.NotFound, await other.InvokeAsync<CodexErrorCode>("ReportCodexUpdate", forged with { TaskId = Guid.NewGuid() }, host.Deadline.Token));
        var tasks = host.App.Services.GetRequiredService<CodexTaskCoordinator>();
        var connection = host.App.Services.GetRequiredService<TaskCoordinator>().Connection("pc-one")!;
        Assert.Equal(CodexErrorCode.InvalidRequest, tasks.Report("pc-one", connection, forged with { ApprovalId = Guid.NewGuid() }));
        Assert.Equal(CodexErrorCode.InvalidTransition, tasks.Report("pc-one", connection,
            forged with { State = CodexTaskState.Failed, Code = CodexErrorCode.ProcessStartFailed, Result = null }));
        Assert.Equal(CodexTaskState.Succeeded, tasks.Get("owner", forged.TaskId).Task!.State);
    }

    /// <summary>Owner cancellation is a separate authenticated action and waits for real fake-runner termination evidence.</summary>
    [Fact]
    public async Task DedicatedOwnerCancellationStopsOnlyOwnedTask()
    {
        using var fixture = new SyntheticCodexWorkspace();
        var runner = new FakeCodexRunner { Behavior = async (_, ct) =>
        {
            try { await Task.Delay(Timeout.InfiniteTimeSpan, ct); }
            catch (OperationCanceledException) { return new(CodexTaskState.Cancelled, CodexErrorCode.Cancelled); }
            throw new InvalidOperationException();
        } };
        await using var host = await LocalTestHost.StartAsync();
        await using var agent = new RunningAgent(host.Address, host.Logs, Runtime(fixture, runner));
        await agent.RegisteredAsync();
        var proposal = await ProposeAsync(host);
        using var approved = await ApproveAsync(host, proposal);
        await WaitAsync(host, proposal.Proposal.TaskId, CodexTaskState.Running);
        using var cancelled = await host.Owner.PostAsJsonAsync($"/api/codex/tasks/{proposal.Proposal.TaskId}/cancel", new { }, host.Deadline.Token);
        Assert.Equal(HttpStatusCode.Accepted, cancelled.StatusCode);
        var terminal = await WaitAsync(host, proposal.Proposal.TaskId, CodexTaskState.Cancelled);
        Assert.True(terminal.CancellationRequested);
        Assert.Equal(1, runner.Calls);
        Assert.Equal(0, runner.Active);
    }

    /// <summary>Production isolation remains a hard gate even after exact owner approval on an approved synthetic fixture.</summary>
    [Fact]
    public async Task ApprovalDoesNotBypassProductionIsolation()
    {
        using var fixture = new SyntheticCodexWorkspace();
        var runner = new FakeCodexRunner();
        await using var host = await LocalTestHost.StartAsync();
        await using var agent = new RunningAgent(host.Address, host.Logs, new CodexRuntimeManager("pc-one", fixture.Options, runner));
        await agent.RegisteredAsync();
        var info = await host.Owner.GetFromJsonAsync<CodexDiscoveryResponse>("/api/codex/pc-one/availability", host.Deadline.Token);
        Assert.False(info!.Availability!.LiveExecutionEnabled);
        var proposal = await ProposeAsync(host);
        using var approved = await ApproveAsync(host, proposal);
        var failed = await WaitAsync(host, proposal.Proposal.TaskId, CodexTaskState.Failed);
        Assert.Equal(CodexErrorCode.IsolationUnverified, failed.Code);
        Assert.Equal(0, runner.Calls);
    }

    /// <summary>Bounded task records and explicit offline discovery prevent uncontrolled proposals.</summary>
    [Fact]
    public async Task CapacityAndOfflineAreExplicit()
    {
        await using var host = await LocalTestHost.StartAsync(codexOptions: new(Capacity: 1));
        using var offline = await host.Owner.GetAsync("/api/codex/pc-one/availability", host.Deadline.Token);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, offline.StatusCode);
        Assert.Equal(CodexErrorCode.AgentOffline, (await offline.Content.ReadFromJsonAsync<CodexDiscoveryResponse>(host.Deadline.Token))!.Code);
        using var fixture = new SyntheticCodexWorkspace();
        await using var agent = new RunningAgent(host.Address, host.Logs, Runtime(fixture, new FakeCodexRunner()));
        await agent.RegisteredAsync();
        await ProposeAsync(host);
        using var capacity = await host.Owner.PostAsJsonAsync("/api/codex/tasks", new CodexReviewRequest("pc-one", "fixture", "Review."), host.Deadline.Token);
        Assert.Equal(HttpStatusCode.TooManyRequests, capacity.StatusCode);
    }

    /// <summary>Cloud restart discards volatile task state; Agent reconciles cached metadata without reexecuting.</summary>
    [Fact]
    public async Task ReconnectNeverReplaysCodexExecution()
    {
        using var fixture = new SyntheticCodexWorkspace();
        var runner = new FakeCodexRunner();
        var host = await LocalTestHost.StartAsync();
        await using var agent = new RunningAgent(host.Address, host.Logs, Runtime(fixture, runner));
        try
        {
            await agent.RegisteredAsync();
            var proposal = await ProposeAsync(host);
            using var approved = await ApproveAsync(host, proposal);
            await WaitAsync(host, proposal.Proposal.TaskId, CodexTaskState.Succeeded);
            var port = host.Address.Port;
            await host.DisposeAsync();
            host = await LocalTestHost.StartAsync(port);
            await agent.RegisteredAsync();
            while (host.App.Services.GetRequiredService<TaskCoordinator>().Agents().Length == 0)
                await Task.Delay(10, host.Deadline.Token);
            using var unknown = await host.Owner.GetAsync($"/api/codex/tasks/{proposal.Proposal.TaskId}", host.Deadline.Token);
            Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
            Assert.Equal(1, runner.Calls);
            output.WriteLine("CODEX RECONNECT: real Cloud socket restart; cached state only, runs=1, no recovery/replay.");
        }
        finally { await host.DisposeAsync(); }
    }

    /// <summary>Model can create only a proposal; separate opt-in and Owner API approval remain required.</summary>
    [Fact]
    public async Task GeminiProposalCannotApproveOrReceiveRepositoryContent()
    {
        using var fixture = new SyntheticCodexWorkspace();
        var runner = new FakeCodexRunner();
        var payloads = new List<string>();
        var handler = new GeminiHttpStub(async (request, ct) =>
        {
            payloads.Add(await request.Content!.ReadAsStringAsync(ct));
            return GeminiHttpStub.Json(payloads.Count == 1 ? """
                {"candidates":[{"finishReason":"STOP","content":{"parts":[{"functionCall":{"name":"codex_review",
                "args":{"targetDeviceId":"pc-one","workspaceId":"fixture","instruction":"Review the harmless fixture."},"id":"proposal"}}]}}]}
                """ : """
                {"candidates":[{"finishReason":"STOP","content":{"parts":[{"text":"Awaiting separate Owner approval."}]}}]}
                """);
        });
        var config = ProviderTestData.Configuration(1);
        var transport = new GeminiTransport(handler);
        var brain = new BrainRuntime(new ProviderManager(config, new ProviderCredentialResolver(config, new SyntheticSecretStore()), transport), ownedTransport: transport);
        await using var host = await LocalTestHost.StartAsync(brain: brain);
        await using var agent = new RunningAgent(host.Address, host.Logs, Runtime(fixture, runner));
        await agent.RegisteredAsync();
        using var create = await host.Owner.PostAsJsonAsync("/api/conversations", new { }, host.Deadline.Token);
        var id = (await create.Content.ReadFromJsonAsync<ConversationOutcome>(host.Deadline.Token))!.Session!.ConversationId;
        using var response = await host.Owner.PostAsJsonAsync($"/api/conversations/{id}/messages",
            new ConversationMessageRequest("Prepare a read-only review proposal.", 64) { EnableTools = true, EnableCodexTools = true }, host.Deadline.Token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = (await response.Content.ReadFromJsonAsync<ConversationOutcome>(host.Deadline.Token))!;
        var evidence = Assert.Single(result.Executions);
        Assert.Equal(ToolExecutionStatus.AwaitingApproval, evidence.Status);
        Assert.Equal(ToolResultCode.CodexProposalCreated, evidence.Code);
        var task = await host.Owner.GetFromJsonAsync<CodexTaskOutcome>($"/api/codex/tasks/{evidence.TaskId}", host.Deadline.Token);
        Assert.Equal(CodexTaskState.AwaitingApproval, task!.Task!.State);
        Assert.Equal(0, runner.Calls);
        using var initial = JsonDocument.Parse(payloads[0]);
        var names = initial.RootElement.GetProperty("tools")[0].GetProperty("functionDeclarations").EnumerateArray()
            .Select(d => d.GetProperty("name").GetString()).ToArray();
        Assert.Equal(6, names.Length);
        Assert.DoesNotContain("codex_approve", names);
        Assert.DoesNotContain("codex_cancel", names);
        using var continuation = JsonDocument.Parse(payloads[1]);
        var function = continuation.RootElement.GetProperty("contents")[2].GetProperty("parts")[0].GetProperty("functionResponse").GetProperty("response");
        var metadata = function.GetProperty("codex").GetProperty("task");
        Assert.False(metadata.TryGetProperty("instruction", out _));
        Assert.False(metadata.TryGetProperty("proposal", out _));
        Assert.False(metadata.TryGetProperty("result", out _));
        Assert.All(payloads, p => { Assert.DoesNotContain(fixture.Root, p); Assert.DoesNotContain("public static class Example", p); });
        var logs = string.Join('\n', host.Logs.Messages);
        Assert.DoesNotContain("Review the harmless fixture", logs);
        Assert.DoesNotContain("synthetic-test-credential", logs);
    }

    /// <summary>Existing two-tool opt-in does not implicitly permit Codex proposal/status capabilities.</summary>
    [Fact]
    public async Task ExistingToolOptInDoesNotEnableCodex()
    {
        var handler = new GeminiHttpStub((_, _) => Task.FromResult(GeminiHttpStub.Json("""
            {"candidates":[{"finishReason":"STOP","content":{"parts":[{"functionCall":{"name":"codex_review",
            "args":{"targetDeviceId":"pc-one","workspaceId":"fixture","instruction":"Review."}}}]}}]}
            """)));
        var config = ProviderTestData.Configuration(1);
        var transport = new GeminiTransport(handler);
        await using var host = await LocalTestHost.StartAsync(brain: new BrainRuntime(new ProviderManager(config,
            new ProviderCredentialResolver(config, new SyntheticSecretStore()), transport), ownedTransport: transport));
        using var create = await host.Owner.PostAsJsonAsync("/api/conversations", new { }, host.Deadline.Token);
        var id = (await create.Content.ReadFromJsonAsync<ConversationOutcome>(host.Deadline.Token))!.Session!.ConversationId;
        using var response = await host.Owner.PostAsJsonAsync($"/api/conversations/{id}/messages",
            new ConversationMessageRequest("Propose a review") { EnableTools = true }, host.Deadline.Token);
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        var outcome = await response.Content.ReadFromJsonAsync<ConversationOutcome>(host.Deadline.Token);
        Assert.Equal(ToolResultCode.Unauthorized, Assert.Single(outcome!.Executions).Code);
        using var definitions = await host.Owner.GetAsync("/api/tools", host.Deadline.Token);
        Assert.Equal(2, (await definitions.Content.ReadFromJsonAsync<ToolDefinition[]>(host.Deadline.Token))!.Length);
        using var expanded = await host.Owner.GetAsync("/api/tools?includeCodex=true", host.Deadline.Token);
        Assert.Equal(6, (await expanded.Content.ReadFromJsonAsync<ToolDefinition[]>(host.Deadline.Token))!.Length);
    }

    private static CodexRuntimeManager Runtime(SyntheticCodexWorkspace fixture, FakeCodexRunner runner) =>
        new("pc-one", fixture.Options, runner, new VerifiedFakeCodexIsolation());

    private static async Task<CodexTaskSnapshot> ProposeAsync(LocalTestHost host)
    {
        using var response = await host.Owner.PostAsJsonAsync("/api/codex/tasks",
            new CodexReviewRequest("pc-one", "fixture", "Review the harmless Add function."), host.Deadline.Token);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<CodexTaskOutcome>(host.Deadline.Token))!.Task!;
    }

    private static Task<HttpResponseMessage> ApproveAsync(LocalTestHost host, CodexTaskSnapshot task) =>
        host.Owner.PostAsJsonAsync($"/api/codex/tasks/{task.Proposal.TaskId}/approve",
            new CodexApproveRequest(task.Proposal, true), host.Deadline.Token);

    private static async Task<CodexTaskSnapshot> WaitAsync(LocalTestHost host, Guid taskId, CodexTaskState state)
    {
        while (true)
        {
            var result = await host.Owner.GetFromJsonAsync<CodexTaskOutcome>($"/api/codex/tasks/{taskId}", host.Deadline.Token);
            if (result?.Task?.State == state) return result.Task;
            if (result?.Task is { } task && CodexRules.IsTerminal(task.State)) throw new InvalidOperationException($"Unexpected safe task outcome: {task.State}/{task.Code}");
            await Task.Delay(10, host.Deadline.Token);
        }
    }
}
