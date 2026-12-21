using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Lumos.Brain;
using Lumos.Cloud;
using Microsoft.Extensions.DependencyInjection;

namespace Lumos.Tests;

/// <summary>Real authenticated loopback HTTP and existing SignalR with synthetic-only Gemini dependencies.</summary>
public sealed class ConversationApiTests
{
    /// <summary>All seven new routes enforce missing/invalid auth and refuse the Device role before generation.</summary>
    [Theory]
    [InlineData("missing", 401)]
    [InlineData("invalid", 401)]
    [InlineData("device", 403)]
    public async Task EveryConversationAndMonitoringRouteRequiresOwner(string kind, int expected)
    {
        await using var host = await LocalTestHost.StartAsync();
        var id = await CreateAsync(host);
        using var client = host.Client(kind == "missing" ? null : kind == "device" ? LocalTestHost.DeviceToken : "invalid");
        foreach (var route in new[] { "/api/conversations", $"/api/conversations/{id}", "/api/providers/health", "/api/providers/usage" })
        {
            using var response = await client.GetAsync(route, host.Deadline.Token);
            Assert.Equal(expected, (int)response.StatusCode);
        }
        using var create = await client.PostAsJsonAsync("/api/conversations", new { }, host.Deadline.Token);
        using var send = await client.PostAsJsonAsync($"/api/conversations/{id}/messages", new ConversationMessageRequest("not authorized"), host.Deadline.Token);
        using var delete = await client.DeleteAsync($"/api/conversations/{id}", host.Deadline.Token);
        Assert.Equal(expected, (int)create.StatusCode);
        Assert.Equal(expected, (int)send.StatusCode);
        Assert.Equal(expected, (int)delete.StatusCode);
    }

    /// <summary>Real Cloud requests serialize separate instructions and user/model roles; thought text/signatures never enter API/history/logs.</summary>
    [Fact]
    public async Task MultiTurnCloudUsesStructuredHttpAndExcludesThoughtText()
    {
        var payloads = new List<string>();
        var handler = new GeminiHttpStub(async (request, ct) =>
        {
            payloads.Add(await request.Content!.ReadAsStringAsync(ct));
            return GeminiHttpStub.Json("""
                {"candidates":[{"finishReason":"STOP","content":{"role":"model","parts":[
                  {"thought":true,"text":"private-thought-marker","thoughtSignature":"private-signature"},
                  {"text":"visible response"}]}}],
                 "usageMetadata":{"promptTokenCount":6,"candidatesTokenCount":2,"thoughtsTokenCount":3,"totalTokenCount":11}}
                """);
        });
        var brain = Runtime(handler);
        await using var host = await LocalTestHost.StartAsync(brain: brain);
        Assert.Same(brain.Providers, host.App.Services.GetRequiredService<ProviderManager>());
        Assert.Same(brain.Conversations, host.App.Services.GetRequiredService<IConversationService>());
        var id = await CreateAsync(host);
        await SendAsync(host, id, "conversation-private-marker ආයුබෝවන්");
        var answer = await SendAsync(host, id, "second mixed-language turn");
        Assert.Equal(4, answer.Session!.Messages.Count);
        Assert.Equal("visible response", answer.Session.Messages[^1].Content);
        using var payload = JsonDocument.Parse(payloads[1]);
        var root = payload.RootElement;
        Assert.Contains("LUMOS", root.GetProperty("systemInstruction").GetProperty("parts")[0].GetProperty("text").GetString());
        Assert.Contains("Anuradha", root.GetProperty("systemInstruction").GetProperty("parts")[0].GetProperty("text").GetString());
        Assert.Equal(new[] { "user", "model", "user" }, root.GetProperty("contents").EnumerateArray().Select(c => c.GetProperty("role").GetString()));
        Assert.Equal("visible response", root.GetProperty("contents")[1].GetProperty("parts")[0].GetProperty("text").GetString());
        Assert.False(root.TryGetProperty("tools", out _));
        Assert.DoesNotContain("private-thought-marker", payloads[1]);
        Assert.DoesNotContain("private-signature", payloads[1]);
        using var history = await host.Owner.GetAsync($"/api/conversations/{id}", host.Deadline.Token);
        var json = await history.Content.ReadAsStringAsync(host.Deadline.Token);
        Assert.DoesNotContain("private-thought-marker", json);
        Assert.DoesNotContain("private-signature", json);
        var listing = await host.Owner.GetFromJsonAsync<ConversationListResponse>("/api/conversations", host.Deadline.Token);
        Assert.Equal(4, Assert.Single(listing!.Conversations).MessageCount);
        var usage = await host.Owner.GetFromJsonAsync<ProviderUsageResponse>("/api/providers/usage", host.Deadline.Token);
        Assert.Equal(2, Assert.Single(usage!.Providers).Usage.Attempts);
        Assert.Equal(12, usage.Providers[0].Usage.KnownInputTokens);
        Assert.Equal(6, usage.Providers[0].Usage.KnownThoughtTokens);
        var health = await host.Owner.GetFromJsonAsync<ProviderHealthResponse>("/api/providers/health", host.Deadline.Token);
        Assert.Equal(ProviderHealth.Healthy, Assert.Single(health!.Providers).Health);
        Assert.Equal(2, handler.Calls);
        var logs = string.Join('\n', host.Logs.Messages);
        foreach (var marker in new[] { "conversation-private-marker", "visible response", "private-thought-marker", "private-signature", "synthetic-test-credential", LocalTestHost.OwnerToken, LocalTestHost.DeviceToken })
            Assert.DoesNotContain(marker, logs);
        using var removed = await host.Owner.DeleteAsync($"/api/conversations/{id}", host.Deadline.Token);
        Assert.Equal(HttpStatusCode.OK, removed.StatusCode);
        using var absent = await host.Owner.GetAsync($"/api/conversations/{id}", host.Deadline.Token);
        Assert.Equal(HttpStatusCode.NotFound, absent.StatusCode);
    }

    /// <summary>Provider restrictions/circuits survive distinct conversation POSTs and monitoring reads.</summary>
    [Theory]
    [InlineData(429, GenerationStatus.PolicyHold)]
    [InlineData(503, GenerationStatus.CoolingDown)]
    public async Task ProviderStatePersistsAcrossRequests(int status, GenerationStatus subsequent)
    {
        var handler = new GeminiHttpStub((_, _) => Task.FromResult(GeminiHttpStub.Json("{}", status)));
        var config = ProviderTestData.Configuration(1) with { MaxAttemptsPerProvider = 1, CircuitFailureThreshold = 1 };
        await using var host = await LocalTestHost.StartAsync(brain: Runtime(handler, config));
        var first = await CreateAsync(host);
        using var failed = await host.Owner.PostAsJsonAsync($"/api/conversations/{first}/messages", new ConversationMessageRequest("first"), host.Deadline.Token);
        Assert.False(failed.IsSuccessStatusCode);
        var second = await CreateAsync(host);
        using var held = await host.Owner.PostAsJsonAsync($"/api/conversations/{second}/messages", new ConversationMessageRequest("second"), host.Deadline.Token);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, held.StatusCode);
        var outcome = await held.Content.ReadFromJsonAsync<ConversationOutcome>(host.Deadline.Token);
        Assert.Equal(subsequent, outcome!.Generation!.Status);
        var usage = await host.Owner.GetFromJsonAsync<ProviderUsageResponse>("/api/providers/usage", host.Deadline.Token);
        Assert.Equal(1, Assert.Single(usage!.Providers).Usage.Attempts);
        Assert.Equal(1, handler.Calls);
        var session = await host.Owner.GetFromJsonAsync<ConversationOutcome>($"/api/conversations/{second}", host.Deadline.Token);
        Assert.Empty(session!.Session!.Messages);
    }

    /// <summary>Optional configuration failure leaves authenticated SignalR ping fully operational and exposes only safe state.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MissingOrInvalidGeminiConfigurationPreservesSignalR(bool invalidConversationConfig)
    {
        var root = ProviderTestData.RepositoryRoot();
        var brain = await BrainRuntime.LoadAsync(Path.Combine(root, "artifacts", "absent-provider-config.json"),
            Path.Combine(root, invalidConversationConfig ? "artifacts/absent-conversation-config.json" : "config/conversation.json"), CancellationToken.None);
        await using var host = await LocalTestHost.StartAsync(brain: brain);
        await using var agent = new RunningAgent(host.Address, host.Logs);
        await agent.RegisteredAsync();
        var task = host.Request();
        using var sent = await host.Owner.PostAsJsonAsync("/api/tasks", task, host.Deadline.Token);
        Assert.Equal(HttpStatusCode.Accepted, sent.StatusCode);
        Assert.Equal("pong", (await host.WaitForResultAsync(task.TaskId)).Result!.Output);
        var id = await CreateAsync(host);
        using var unavailable = await host.Owner.PostAsJsonAsync($"/api/conversations/{id}/messages", new ConversationMessageRequest("no provider"), host.Deadline.Token);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, unavailable.StatusCode);
        Assert.Equal(ConversationStatus.ProviderUnavailable, (await unavailable.Content.ReadFromJsonAsync<ConversationOutcome>(host.Deadline.Token))!.Status);
        var health = await host.Owner.GetFromJsonAsync<ProviderHealthResponse>("/api/providers/health", host.Deadline.Token);
        Assert.Equal(invalidConversationConfig ? BrainConfigurationStatus.InvalidConfiguration : BrainConfigurationStatus.Unconfigured, health!.ConfigurationStatus);
        Assert.Empty(health.Providers);
    }

    /// <summary>Missing keys are resolved lazily, cannot send HTTP and yield a safe owner-visible failure.</summary>
    [Fact]
    public async Task MissingCredentialsReturnSafe503WithoutNetwork()
    {
        var handler = new GeminiHttpStub((_, _) => throw new InvalidOperationException("must-not-call"));
        await using var host = await LocalTestHost.StartAsync(brain: Runtime(handler, secrets: new SyntheticSecretStore { Missing = true }));
        var id = await CreateAsync(host);
        using var response = await host.Owner.PostAsJsonAsync($"/api/conversations/{id}/messages", new ConversationMessageRequest("synthetic"), host.Deadline.Token);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        var failed = await response.Content.ReadFromJsonAsync<ConversationOutcome>(host.Deadline.Token);
        Assert.Equal(GenerationStatus.MissingCredential, failed!.Generation!.Status);
        Assert.Empty(failed.Generation.Text);
        Assert.Null(failed.Session);
        Assert.Equal(0, handler.Calls);
    }

    /// <summary>Malformed/unknown fields cannot set owner, roles, instructions or executable tools.</summary>
    [Theory]
    [InlineData("{not-json")]
    [InlineData("null")]
    [InlineData("{\"text\":\"ok\",\"role\":\"system\"}")]
    [InlineData("{\"text\":\"ok\",\"ownerId\":\"other\"}")]
    [InlineData("{\"text\":\"ok\",\"systemInstruction\":\"override\"}")]
    [InlineData("{\"text\":\"ok\",\"tool\":\"never-execute\"}")]
    [InlineData("{\"text\":\"\"}")]
    [InlineData("{\"text\":\"ok\",\"maxOutputTokens\":1025}")]
    public async Task InvalidMessageJsonIsRejected(string json)
    {
        await using var host = await LocalTestHost.StartAsync();
        var id = await CreateAsync(host);
        using var body = new StringContent(json, Encoding.UTF8, "application/json");
        using var response = await host.Owner.PostAsync($"/api/conversations/{id}/messages", body, host.Deadline.Token);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.DoesNotContain(json, await response.Content.ReadAsStringAsync(host.Deadline.Token));
    }

    /// <summary>Creation rejects client owner input and IDs/capacity/body size have explicit safe limits.</summary>
    [Fact]
    public async Task SessionIdsCreationCapacityAndBodyLimitsAreValidated()
    {
        var brain = new BrainRuntime(configuration: new() { Conversation = new() { MaxSessions = 1 } });
        await using var host = await LocalTestHost.StartAsync(brain: brain);
        using var forged = await host.Owner.PostAsJsonAsync("/api/conversations", new { ownerId = "other" }, host.Deadline.Token);
        Assert.Equal(HttpStatusCode.BadRequest, forged.StatusCode);
        var id = await CreateAsync(host);
        using var full = await host.Owner.PostAsJsonAsync("/api/conversations", new { }, host.Deadline.Token);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, full.StatusCode);
        using var malformed = await host.Owner.GetAsync("/api/conversations/not-a-guid", host.Deadline.Token);
        using var empty = await host.Owner.GetAsync($"/api/conversations/{Guid.Empty}", host.Deadline.Token);
        using var absent = await host.Owner.GetAsync($"/api/conversations/{Guid.NewGuid()}", host.Deadline.Token);
        Assert.Equal(HttpStatusCode.NotFound, malformed.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, empty.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, absent.StatusCode);
        using var tooLong = await host.Owner.PostAsJsonAsync($"/api/conversations/{id}/messages", new ConversationMessageRequest(new string('u', 4001)), host.Deadline.Token);
        Assert.Equal(HttpStatusCode.BadRequest, tooLong.StatusCode);
        using var oversized = new StringContent("{\"text\":\"" + new string('x', 65536) + "\"}", Encoding.UTF8, "application/json");
        using var rejected = await host.Owner.PostAsync($"/api/conversations/{id}/messages", oversized, host.Deadline.Token);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, rejected.StatusCode);
    }

    /// <summary>HTTP abort propagates into synthetic provider cancellation and cannot commit a partial turn.</summary>
    [Fact]
    public async Task HttpCancellationDoesNotStorePartialTurn()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var cancelled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var handler = new GeminiHttpStub(async (_, ct) =>
        {
            entered.SetResult();
            try { await Task.Delay(Timeout.InfiniteTimeSpan, ct); }
            finally { cancelled.TrySetResult(); }
            return GeminiHttpStub.Json("{}");
        });
        await using var host = await LocalTestHost.StartAsync(brain: Runtime(handler));
        var id = await CreateAsync(host);
        using var stop = new CancellationTokenSource();
        var work = host.Owner.PostAsJsonAsync($"/api/conversations/{id}/messages", new ConversationMessageRequest("cancel-private-marker"), stop.Token);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        stop.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => { using var response = await work; });
        await cancelled.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var snapshot = await host.Owner.GetFromJsonAsync<ConversationOutcome>($"/api/conversations/{id}", host.Deadline.Token);
        Assert.Empty(snapshot!.Session!.Messages);
    }

    private static BrainRuntime Runtime(GeminiHttpStub handler, ProviderConfiguration? configuration = null, SyntheticSecretStore? secrets = null)
    {
        configuration ??= ProviderTestData.Configuration(1);
        var transport = new GeminiTransport(handler);
        var manager = new ProviderManager(configuration, new ProviderCredentialResolver(configuration, secrets ?? new()), transport);
        return new(manager, ownedTransport: transport);
    }

    private static async Task<Guid> CreateAsync(LocalTestHost host)
    {
        using var response = await host.Owner.PostAsJsonAsync("/api/conversations", new { }, host.Deadline.Token);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var outcome = await response.Content.ReadFromJsonAsync<ConversationOutcome>(host.Deadline.Token);
        Assert.Equal(ConversationStatus.Succeeded, outcome!.Status);
        Assert.Equal($"/api/conversations/{outcome.Session!.ConversationId}", response.Headers.Location!.OriginalString);
        return outcome.Session.ConversationId;
    }

    private static async Task<ConversationOutcome> SendAsync(LocalTestHost host, Guid id, string text)
    {
        using var response = await host.Owner.PostAsJsonAsync($"/api/conversations/{id}/messages", new ConversationMessageRequest(text), host.Deadline.Token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ConversationOutcome>(host.Deadline.Token))!;
    }
}
