using System.Text.Json;
using Lumos.Brain;
using Lumos.Contracts;

namespace Lumos.Tests;

/// <summary>GenerateContent structured parts, continuation isolation and provider policy regression checks.</summary>
public sealed class FunctionProtocolTests
{
    /// <summary>Malformed or parallel structured calls cannot be mistaken for an executable single request.</summary>
    [Theory]
    [InlineData("""{"role":"user","parts":[{"functionCall":{"name":"system_ping","args":{}}}]}""", GenerationStatus.InvalidFunctionCall)]
    [InlineData("""{"parts":[{"functionCall":{"name":42,"args":{}}}]}""", GenerationStatus.InvalidFunctionCall)]
    [InlineData("""{"parts":[{"functionCall":{"name":"system_ping","args":[]}}]}""", GenerationStatus.InvalidFunctionCall)]
    [InlineData("""{"parts":[{"functionCall":{"name":"system_ping","args":{},"code":"run"}}]}""", GenerationStatus.InvalidFunctionCall)]
    [InlineData("""{"parts":[{"functionCall":{"name":"system_ping","name":"other","args":{}}}]}""", GenerationStatus.InvalidFunctionCall)]
    [InlineData("""{"parts":[{"thought":true,"functionCall":{"name":"system_ping","args":{}}}]}""", GenerationStatus.InvalidFunctionCall)]
    [InlineData("""{"parts":[{"text":"ambiguous","functionCall":{"name":"system_ping","args":{}}}]}""", GenerationStatus.InvalidFunctionCall)]
    [InlineData("""{"parts":[{"functionCall":{"name":"system_ping","args":{}},"thoughtSignature":4}]}""", GenerationStatus.InvalidFunctionCall)]
    [InlineData("""{"parts":[{"functionCall":{"name":"list_connected_devices"}},{"functionCall":{"name":"system_ping"}}]}""", GenerationStatus.ParallelFunctionCalls)]
    [InlineData("""{"parts":[{"functionResponse":{"name":"system_ping","response":{}}}]}""", GenerationStatus.InvalidFunctionCall)]
    public void MalformedCallsFailClosed(string json, GenerationStatus expected)
    {
        using var document = JsonDocument.Parse(json);
        var result = ProviderFunctionTurn.Parse(document.RootElement);
        Assert.Equal(expected, result.Status);
        Assert.Null(result.Turn);
    }

    /// <summary>Optional IDs and arguments support discovery; private metadata never serializes from a turn/result record.</summary>
    [Fact]
    public void OpaqueContinuationIsInternalAndHasNoSerializationSurface()
    {
        using var content = JsonDocument.Parse("""
            {"role":"model","parts":[{"thought":true,"text":"hidden-thought","thoughtSignature":"hidden-signature"},
            {"functionCall":{"name":"list_connected_devices"},"thoughtSignature":"call-signature"}]}
            """);
        var parsed = ProviderFunctionTurn.Parse(content.RootElement);
        Assert.Equal(GenerationStatus.FunctionCallRequested, parsed.Status);
        Assert.Null(parsed.Turn!.CallId);
        Assert.Equal("{}", parsed.Turn.Arguments.GetRawText());
        var reply = new ProviderReply(GenerationStatus.FunctionCallRequested, "", new()) { FunctionTurn = parsed.Turn };
        Assert.DoesNotContain("hidden", JsonSerializer.Serialize(reply));
        Assert.DoesNotContain("hidden", reply.ToString());
        Assert.DoesNotContain("hidden", parsed.Turn.ToString());
        var internalWire = JsonSerializer.Serialize(parsed.Turn.ModelContent());
        Assert.Contains("hidden-signature", internalWire);
        Assert.Contains("call-signature", internalWire);
    }

    /// <summary>Partial calls, unrequested calls and model-supplied result/code objects never reach the executor.</summary>
    [Theory]
    [InlineData("MAX_TOKENS", true, """{"functionCall":{"name":"list_connected_devices","args":{}}}""", GenerationStatus.InvalidFunctionCall)]
    [InlineData("STOP", false, """{"functionCall":{"name":"list_connected_devices","args":{}}}""", GenerationStatus.ContentBlocked)]
    [InlineData("STOP", true, """{"functionResponse":{"name":"system_ping","response":{"status":"Completed"}}}""", GenerationStatus.InvalidResponse)]
    [InlineData("STOP", true, """{"executableCode":{"code":"shutdown"}}""", GenerationStatus.InvalidResponse)]
    public async Task TransportRejectsUnsafeResponseShapes(string finish, bool tools, string part, GenerationStatus expected)
    {
        var handler = new GeminiHttpStub((_, _) => Task.FromResult(GeminiHttpStub.Json(
            "{\"candidates\":[{\"finishReason\":\"" + finish + "\",\"content\":{\"role\":\"model\",\"parts\":[" + part + "]}}]}")));
        using var transport = new GeminiTransport(handler);
        using var secret = new SecretValue("synthetic");
        var request = Request();
        if (tools) request = request with { Functions = new(ToolRegistry.CreateDefault().Definitions, []) };
        var result = await transport.GenerateAsync(ProviderTestData.Configuration(1).Providers[0], secret, request, default);
        Assert.Equal(expected, result.Status);
        Assert.Empty(result.Text);
        Assert.Null(result.FunctionTurn);
    }

    /// <summary>After a function reply, availability failure never sends its opaque continuation to another project.</summary>
    [Fact]
    public async Task ProviderPinningSurvivesAuthorizedTransientFailover()
    {
        var config = ProviderTestData.Configuration(2) with { MaxAttemptsPerProvider = 1 };
        var calls = 0;
        var handler = new GeminiHttpStub((_, _) => Task.FromResult(++calls == 1
            ? GeminiHttpStub.Json("""{"candidates":[{"finishReason":"STOP","content":{"parts":[{"functionCall":{"name":"list_connected_devices","args":{}},"thoughtSignature":"opaque"}]}}]}""")
            : GeminiHttpStub.Json("{}", 503)));
        using var transport = new GeminiTransport(handler);
        var manager = new ProviderManager(config, new ProviderCredentialResolver(config, new SyntheticSecretStore()), transport);
        var first = await manager.GenerateAsync(Request() with
        { AuthorizeTransientFailover = true, Functions = new(ToolRegistry.CreateDefault().Definitions, []) }, default);
        Assert.Equal(GenerationStatus.FunctionCallRequested, first.Status);
        var metadata = new ToolExecutionMetadata(Guid.NewGuid(), Guid.NewGuid(), ToolNames.ListConnectedDevices, null, null,
            ToolExecutionStatus.Completed, ToolResultCode.DevicesListed, 0);
        var continuation = new FunctionRequestContext(ToolRegistry.CreateDefault().Definitions,
            [(first.FunctionTurn!, new(metadata, []))], first.ProviderId);
        var second = await manager.GenerateAsync(Request() with { AuthorizeTransientFailover = false, Functions = continuation }, default);
        Assert.Equal(GenerationStatus.ServiceUnavailable, second.Status);
        Assert.Equal(first.ProviderId, second.ProviderId);
        Assert.Equal(2, calls);
        var states = await manager.GetSnapshotsAsync(default);
        Assert.Equal(0, states[1].Usage.Attempts);
    }

    /// <summary>Cancellation flows through a fake HTTP call and tool orchestration reports safe cancellation without retry.</summary>
    [Fact]
    public async Task WholeOperationCancellationInterruptsModelAndDoesNotExecute()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var handler = new GeminiHttpStub(async (_, ct) =>
        {
            entered.TrySetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, ct);
            return GeminiHttpStub.Json("{}");
        });
        using var transport = new GeminiTransport(handler);
        var config = ProviderTestData.Configuration(1);
        var manager = new ProviderManager(config, new ProviderCredentialResolver(config, new SyntheticSecretStore()), transport);
        var registry = ToolRegistry.CreateDefault();
        var policy = new OwnerToolAuthorizationPolicy();
        var executor = new RefuseExecutor();
        var coordinator = new ToolExecutionCoordinator(registry, policy, executor, new InMemoryToolAuditSink(), new());
        var orchestrator = new FunctionCallOrchestrator(manager, registry, policy, coordinator, new());
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var work = orchestrator.RunAsync(Request(), orchestrator.CreateContext(new("owner", true), Guid.NewGuid()), stop.Token);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(2));
        stop.Cancel();
        var result = await work.WaitAsync(TimeSpan.FromSeconds(2));
        Assert.Equal(GenerationStatus.Cancelled, result.Generation.Status);
        Assert.Empty(result.Executions);
        Assert.Equal(1, handler.Calls);
    }

    private static GenerationRequest Request() => new("synthetic", 64)
    { Context = new("trusted system", [new(ConversationRole.User, "synthetic")]) };

    private sealed class RefuseExecutor : IToolExecutor
    {
        public Task<ToolExecutionResult> ExecuteAsync(ToolDefinition definition, ToolInvocation invocation,
            ToolExecutionContext context, CancellationToken cancellationToken) => throw new InvalidOperationException("must not execute");
    }
}
