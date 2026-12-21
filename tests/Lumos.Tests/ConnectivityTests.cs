using System.Net;
using System.Net.Http.Json;
using System.Text;
using Lumos.Cloud;
using Lumos.Contracts;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;
using Xunit.Abstractions;
using TaskStatus = Lumos.Contracts.TaskStatus;

namespace Lumos.Tests;

/// <summary>Real authenticated HTTP and WebSocket integration tests; no mocked transport.</summary>
/// <param name="output">xUnit evidence output, restricted to IDs/status and safe codes.</param>
public sealed class ConnectivityTests(ITestOutputHelper output)
{
    /// <summary>Owner submits; actual agent receives, acknowledges and reports correlated pong.</summary>
    [Fact]
    public async Task OwnerToAgentPingPongOverRealWebSocket()
    {
        await using var host = await LocalTestHost.StartAsync();
        await using var agent = new RunningAgent(host.Address, host.Logs);
        var registration = await agent.RegisteredAsync();
        Assert.Equal("pc-one", registration.DeviceId);
        var request = host.Request();
        using var response = await host.Owner.PostAsJsonAsync("/api/tasks", request, host.Deadline.Token);
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Equal($"/api/tasks/{request.TaskId}", response.Headers.Location!.OriginalString);
        var completed = await host.WaitForResultAsync(request.TaskId);
        Assert.Equal(TaskStatus.Succeeded, completed.Status);
        Assert.Equal(request.TaskId, completed.Result!.TaskId);
        Assert.Equal("pong", completed.Result.Output);
        Assert.Equal(ProtocolErrorCode.None, completed.Result.ErrorCode);
        var agents = await host.Owner.GetFromJsonAsync<AgentConnectionInfo[]>("/api/agents", host.Deadline.Token);
        Assert.Equal("pc-one", Assert.Single(agents!).DeviceId);
        output.WriteLine($"REAL KESTREL + WEBSOCKET: {request.TaskId} -> pc-one -> pong; result ID {completed.Result.TaskId}; {completed.Status}");
        var logs = string.Join('\n', host.Logs.Messages);
        Assert.DoesNotContain(LocalTestHost.OwnerToken, logs);
        Assert.DoesNotContain(LocalTestHost.DeviceToken, logs);
        Assert.DoesNotContain(LocalTestHost.OtherToken, logs);
    }

    /// <summary>Unauthenticated, invalid-token and wrong-role callers cannot access owner endpoints.</summary>
    [Theory]
    [InlineData("missing", 401)]
    [InlineData("invalid", 401)]
    [InlineData("device", 403)]
    public async Task HttpAuthenticationAndRolesAreEnforced(string kind, int expected)
    {
        await using var host = await LocalTestHost.StartAsync();
        using var client = host.Client(kind == "missing" ? null : kind == "device" ? LocalTestHost.DeviceToken : "invalid");
        foreach (var route in new[] { "/api/agents", $"/api/tasks/{Guid.NewGuid()}" })
        {
            using var response = await client.GetAsync(route, host.Deadline.Token);
            Assert.Equal(expected, (int)response.StatusCode);
        }
        using var submitted = await client.PostAsJsonAsync("/api/tasks", host.Request(), host.Deadline.Token);
        Assert.Equal(expected, (int)submitted.StatusCode);
    }

    /// <summary>Hub refuses missing/invalid credentials and owner credentials with the wrong role.</summary>
    [Theory]
    [InlineData("missing", 401)]
    [InlineData("invalid", 401)]
    [InlineData("owner", 403)]
    public async Task HubAuthenticationAndRolesAreEnforced(string kind, int expected)
    {
        await using var host = await LocalTestHost.StartAsync();
        await using var connection = host.Connection(kind == "missing" ? null : kind == "owner" ? LocalTestHost.OwnerToken : "invalid");
        var error = await Assert.ThrowsAsync<HttpRequestException>(() => connection.StartAsync(host.Deadline.Token));
        Assert.Equal(expected, (int)error.StatusCode!);
        using var response = await host.Owner.GetAsync("/agentHub/negotiate?negotiateVersion=1&access_token=synthetic", host.Deadline.Token);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    /// <summary>Cloud rejects malformed, unsupported and expired task fields before dispatch.</summary>
    [Theory]
    [InlineData("tool", 400, ProtocolErrorCode.UnsupportedTool)]
    [InlineData("version", 400, ProtocolErrorCode.UnsupportedProtocol)]
    [InlineData("id", 400, ProtocolErrorCode.InvalidRequest)]
    [InlineData("expired", 410, ProtocolErrorCode.Expired)]
    public async Task InvalidTasksAreRejected(string kind, int status, ProtocolErrorCode code)
    {
        await using var host = await LocalTestHost.StartAsync();
        var request = host.Request();
        request = kind switch
        {
            "tool" => request with { Tool = "unsupported" },
            "version" => request with { ProtocolVersion = 99 },
            "id" => request with { TaskId = Guid.Empty },
            "expired" => request with { CreatedAtUtc = DateTimeOffset.UtcNow.AddMinutes(-2), ExpiresAtUtc = DateTimeOffset.UtcNow.AddMinutes(-1) },
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };
        using var response = await host.Owner.PostAsJsonAsync("/api/tasks", request, host.Deadline.Token);
        Assert.Equal(status, (int)response.StatusCode);
        Assert.Equal(code, (await response.Content.ReadFromJsonAsync<ProtocolError>(host.Deadline.Token))!.Code);
    }

    /// <summary>Invalid JSON and executable extra fields cannot enter the protocol.</summary>
    [Theory]
    [InlineData("{not-json")]
    [InlineData("null")]
    [InlineData("{\"command\":\"not-executable\"}")]
    public async Task MalformedJsonIsRejected(string json)
    {
        await using var host = await LocalTestHost.StartAsync();
        using var body = new StringContent(json, Encoding.UTF8, "application/json");
        using var response = await host.Owner.PostAsync("/api/tasks", body, host.Deadline.Token);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.DoesNotContain(json, await response.Content.ReadAsStringAsync(host.Deadline.Token));
    }

    /// <summary>Offline is explicit and does not reserve a task ID.</summary>
    [Fact]
    public async Task OfflineDeviceAndUnknownTaskAreExplicit()
    {
        await using var host = await LocalTestHost.StartAsync();
        var request = host.Request();
        using var response = await host.Owner.PostAsJsonAsync("/api/tasks", request, host.Deadline.Token);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal(ProtocolErrorCode.AgentOffline, (await response.Content.ReadFromJsonAsync<ProtocolError>(host.Deadline.Token))!.Code);
        using var lookup = await host.Owner.GetAsync($"/api/tasks/{request.TaskId}", host.Deadline.Token);
        Assert.Equal(HttpStatusCode.NotFound, lookup.StatusCode);
    }

    /// <summary>Concurrent submissions reserve one ID; duplicate delivery reuses the cached result.</summary>
    [Fact]
    public async Task DuplicateSubmissionAndDeliveryDoNotRepeatExecution()
    {
        await using var host = await LocalTestHost.StartAsync();
        await using var agent = new RunningAgent(host.Address, host.Logs);
        await agent.RegisteredAsync();
        var request = host.Request();
        var responses = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => host.Owner.PostAsJsonAsync("/api/tasks", request, host.Deadline.Token)));
        try
        {
            Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Accepted);
            Assert.Equal(7, responses.Count(r => r.StatusCode == HttpStatusCode.Conflict));
        }
        finally { foreach (var response in responses) response.Dispose(); }
        var result = await host.WaitForResultAsync(request.TaskId);
        await host.App.Services.GetRequiredService<IHubContext<AgentHub>>().Clients.All.SendAsync("ReceiveTask", request, host.Deadline.Token);
        // Invoke a roundtrip through the hub to synchronize after server delivery/reporting.
        await WaitUntilAsync(() => host.Logs.Messages.Count(line => line.Contains("report response None", StringComparison.Ordinal)) >= 2, host.Deadline.Token);
        Assert.Equal(1, agent.Runtime.Executor.ExecutionCount);
        Assert.Equal(result, await host.WaitForResultAsync(request.TaskId));
    }

    /// <summary>Assignment, state and terminal replay are enforced using validated connection identities.</summary>
    [Fact]
    public async Task DevicesCannotForgeResultsOrInvalidTransitions()
    {
        await using var host = await LocalTestHost.StartAsync();
        await using var assigned = await host.ConnectAsync();
        await using var other = await host.ConnectAsync(LocalTestHost.OtherToken);
        var received = new TaskCompletionSource<TaskRequest>(TaskCreationOptions.RunContinuationsAsynchronously);
        assigned.On<TaskRequest>("ReceiveTask", task => received.TrySetResult(task));
        var request = host.Request();
        using var response = await host.Owner.PostAsJsonAsync("/api/tasks", request, host.Deadline.Token);
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Equal(request, await received.Task.WaitAsync(host.Deadline.Token));
        var result = new TaskResult(request.TaskId, 1, TaskStatus.Succeeded, "pong", ProtocolErrorCode.None, DateTimeOffset.UtcNow);
        Assert.Equal(ProtocolErrorCode.Forbidden, await other.InvokeAsync<ProtocolErrorCode>("ReportResult", result, host.Deadline.Token));
        Assert.Equal(ProtocolErrorCode.UnknownTask, await assigned.InvokeAsync<ProtocolErrorCode>("ReportResult", result with { TaskId = Guid.NewGuid() }, host.Deadline.Token));
        Assert.Equal(ProtocolErrorCode.InvalidState, await assigned.InvokeAsync<ProtocolErrorCode>("ReportResult", result, host.Deadline.Token));
        Assert.Equal(ProtocolErrorCode.None, await assigned.InvokeAsync<ProtocolErrorCode>("Acknowledge", request.TaskId, host.Deadline.Token));
        Assert.Equal(ProtocolErrorCode.InvalidRequest, await assigned.InvokeAsync<ProtocolErrorCode>("ReportResult", result with { Output = "untrusted-data" }, host.Deadline.Token));
        Assert.Equal(ProtocolErrorCode.None, await assigned.InvokeAsync<ProtocolErrorCode>("ReportResult", result, host.Deadline.Token));
        Assert.Equal(ProtocolErrorCode.None, await assigned.InvokeAsync<ProtocolErrorCode>("ReportResult", result, host.Deadline.Token));
        Assert.Equal(ProtocolErrorCode.InvalidState, await assigned.InvokeAsync<ProtocolErrorCode>("ReportResult", result with { Status = TaskStatus.Failed, Output = null, ErrorCode = ProtocolErrorCode.InvalidRequest }, host.Deadline.Token));
    }

    /// <summary>Clock advancement expires an uncompleted task and rejects late results.</summary>
    [Fact]
    public async Task InFlightExpiryRejectsLateResults()
    {
        var clock = new ManualClock(DateTimeOffset.UtcNow);
        await using var host = await LocalTestHost.StartAsync(clock: clock);
        await using var assigned = await host.ConnectAsync();
        var request = host.Request() with { CreatedAtUtc = clock.Now, ExpiresAtUtc = clock.Now.AddSeconds(10) };
        using var response = await host.Owner.PostAsJsonAsync("/api/tasks", request, host.Deadline.Token);
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        clock.Now = clock.Now.AddSeconds(11);
        var expired = await host.Owner.GetFromJsonAsync<TaskSnapshot>($"/api/tasks/{request.TaskId}", host.Deadline.Token);
        Assert.Equal(TaskStatus.Expired, expired!.Status);
        Assert.Equal(ProtocolErrorCode.Expired, await assigned.InvokeAsync<ProtocolErrorCode>("Acknowledge", request.TaskId, host.Deadline.Token));
        var result = new TaskResult(request.TaskId, 1, TaskStatus.Succeeded, "pong", ProtocolErrorCode.None, clock.Now);
        Assert.Equal(ProtocolErrorCode.Expired, await assigned.InvokeAsync<ProtocolErrorCode>("ReportResult", result, host.Deadline.Token));
    }

    /// <summary>Actual socket disconnect/reconnect permits a new ping without replaying previous execution.</summary>
    [Fact]
    public async Task AgentReconnectsAfterCloudRestartWithoutReexecution()
    {
        var host = await LocalTestHost.StartAsync();
        await using var agent = new RunningAgent(host.Address, host.Logs);
        try
        {
            await agent.RegisteredAsync();
            var first = host.Request();
            using var submitted = await host.Owner.PostAsJsonAsync("/api/tasks", first, host.Deadline.Token);
            Assert.Equal(HttpStatusCode.Accepted, submitted.StatusCode);
            await host.WaitForResultAsync(first.TaskId);
            var port = host.Address.Port;
            await host.DisposeAsync();
            host = await LocalTestHost.StartAsync(port);
            await agent.RegisteredAsync();
            // A queued registration event can belong to a connection draining on the old host.
            // Synchronize with this new server's registry before testing replay acceptance.
            await WaitUntilAsync(() => host.App.Services.GetRequiredService<TaskCoordinator>().Agents().Length == 1, host.Deadline.Token);
            using var lostState = await host.Owner.GetAsync($"/api/tasks/{first.TaskId}", host.Deadline.Token);
            Assert.Equal(HttpStatusCode.NotFound, lostState.StatusCode);
            using var replay = await host.Owner.PostAsJsonAsync("/api/tasks", first, host.Deadline.Token);
            if (!replay.IsSuccessStatusCode)
                output.WriteLine($"Reconnect replay rejected: {(int)replay.StatusCode} / {(await replay.Content.ReadFromJsonAsync<ProtocolError>(host.Deadline.Token))?.Code}");
            Assert.Equal(HttpStatusCode.Accepted, replay.StatusCode);
            Assert.Equal("pong", (await host.WaitForResultAsync(first.TaskId)).Result!.Output);
            Assert.Equal(1, agent.Runtime.Executor.ExecutionCount);
            var next = host.Request();
            using var second = await host.Owner.PostAsJsonAsync("/api/tasks", next, host.Deadline.Token);
            Assert.Equal(HttpStatusCode.Accepted, second.StatusCode);
            Assert.Equal("pong", (await host.WaitForResultAsync(next.TaskId)).Result!.Output);
            Assert.Equal(2, agent.Runtime.Executor.ExecutionCount);
            output.WriteLine("REAL RECONNECT: Cloud socket restarted, agent registered again; old execution count unchanged; new ping succeeded.");
        }
        finally { await host.DisposeAsync(); }
    }

    /// <summary>Cancellation stops a connected worker and removes its registry entry.</summary>
    [Fact]
    public async Task AgentCancellationIsGracefulAndDeviceBecomesOffline()
    {
        await using var host = await LocalTestHost.StartAsync();
        var agent = new RunningAgent(host.Address, host.Logs);
        await agent.RegisteredAsync();
        await agent.DisposeAsync();
        Assert.True(agent.Completion.IsCompletedSuccessfully);
        await WaitUntilAsync(() => host.App.Services.GetRequiredService<TaskCoordinator>().Agents().Length == 0, host.Deadline.Token);
        using var response = await host.Owner.PostAsJsonAsync("/api/tasks", host.Request(), host.Deadline.Token);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }

    /// <summary>Initial connection retry is cancellable while the real server is unavailable.</summary>
    [Fact]
    public async Task InitialConnectionRetryStopsOnCancellation()
    {
        // Reserve then release a real ephemeral port so there is no Cloud listener.
        var listener = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        var logs = new TestLogs();
        var agent = new RunningAgent(new Uri($"http://127.0.0.1:{port}"), logs);
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await WaitUntilAsync(() => logs.Messages.Any(line => line.Contains("retrying", StringComparison.Ordinal)), deadline.Token);
        await agent.DisposeAsync();
        Assert.True(agent.Completion.IsCompletedSuccessfully);
    }

    private static async Task WaitUntilAsync(Func<bool> condition, CancellationToken cancellationToken)
    {
        while (!condition()) await Task.Delay(10, cancellationToken);
    }
}
