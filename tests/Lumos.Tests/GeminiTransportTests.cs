using System.Text.Json;
using Lumos.Brain;

namespace Lumos.Tests;

/// <summary>Mocked HTTP contract/security tests. No test creates a live transport or resolves real credentials.</summary>
public sealed class GeminiTransportTests
{
    private const string SyntheticKey = "synthetic-header-only-key";
    private const string SuccessJson = """
        {"candidates":[{"finishReason":"STOP","content":{"parts":[{"text":"OK"}]}}],
         "usageMetadata":{"promptTokenCount":100,"candidatesTokenCount":10,"totalTokenCount":115,"cachedContentTokenCount":20,"thoughtsTokenCount":5}}
        """;

    /// <summary>Flagged thoughts and signatures are excluded; malformed flags or thought-only replies cannot become answers.</summary>
    [Theory]
    [InlineData("[{\"thought\":true,\"text\":\"private-reasoning\",\"thoughtSignature\":\"private-signature\"},{\"thought\":false,\"text\":\"visible\"}]", GenerationStatus.Succeeded, "visible")]
    [InlineData("[{\"thought\":true,\"text\":\"private-reasoning\"}]", GenerationStatus.InvalidResponse, "")]
    [InlineData("[{\"thought\":\"true\",\"text\":\"private-reasoning\"}]", GenerationStatus.InvalidResponse, "")]
    public async Task ThoughtPartsNeverBecomeVisibleText(string parts, GenerationStatus status, string visible)
    {
        using var transport = new GeminiTransport(new GeminiHttpStub((_, _) => Task.FromResult(GeminiHttpStub.Json(
            "{\"candidates\":[{\"finishReason\":\"STOP\",\"content\":{\"parts\":" + parts + "}}]}"))));
        using var secret = new SecretValue(SyntheticKey);
        var reply = await transport.GenerateAsync(ProviderTestData.Configuration(1).Providers[0], secret, new("synthetic"), CancellationToken.None);
        Assert.Equal(status, reply.Status);
        Assert.Equal(visible, reply.Text);
        Assert.DoesNotContain("private-reasoning", reply.Text);
        Assert.DoesNotContain("private-signature", reply.Text);
    }

    /// <summary>Invalid structured roles, counts or shadow prompts fail before resolving any synthetic secret.</summary>
    [Theory]
    [InlineData("role")]
    [InlineData("even")]
    [InlineData("shadow")]
    [InlineData("system")]
    public async Task InvalidStructuredContextFailsBeforeSecrets(string kind)
    {
        var config = ProviderTestData.Configuration(1);
        var store = new SyntheticSecretStore();
        var transport = new FakeProviderTransport();
        var manager = ProviderTestData.Manager(config, transport, store: store);
        var messages = kind switch
        {
            "role" => new[] { new GenerationMessage(ConversationRole.Assistant, "synthetic") },
            "even" => new[] { new GenerationMessage(ConversationRole.User, "synthetic"), new GenerationMessage(ConversationRole.Assistant, "answer") },
            _ => new[] { new GenerationMessage(ConversationRole.User, kind == "shadow" ? "other" : "synthetic") }
        };
        var request = new GenerationRequest("synthetic") { Context = new(kind == "system" ? "" : "system", messages) };
        var result = await manager.GenerateAsync(request, CancellationToken.None);
        Assert.Equal(GenerationStatus.InvalidRequest, result.Status);
        Assert.Equal(0, store.Calls);
        Assert.Empty(transport.Providers);
    }

    /// <summary>BUG-001: typed invalid-key metadata is authentication failure; malformed/unrelated data stays safe.</summary>
    [Theory]
    [InlineData("{\"error\":{\"status\":\"INVALID_ARGUMENT\",\"details\":[{\"@type\":\"type.googleapis.com/google.rpc.ErrorInfo\",\"reason\":\"API_KEY_INVALID\"}]}}", 400, GenerationStatus.AuthenticationFailed)]
    [InlineData("{\"error\":{\"status\":\"INVALID_ARGUMENT\",\"message\":\"API_KEY_INVALID\"}}", 400, GenerationStatus.InvalidRequest)]
    [InlineData("{\"error\":{\"details\":[{\"reason\":\"API_KEY_INVALID\"}]}}", 400, GenerationStatus.InvalidRequest)]
    [InlineData("{\"error\":{\"details\":[{\"@type\":\"unrelated\",\"reason\":\"API_KEY_INVALID\"}]}}", 400, GenerationStatus.InvalidRequest)]
    [InlineData("{\"error\":{\"details\":{\"reason\":\"API_KEY_INVALID\"}}}", 400, GenerationStatus.InvalidRequest)]
    [InlineData("{\"error\":{\"details\":[null,{\"@type\":\"type.googleapis.com/google.rpc.ErrorInfo\",\"reason\":42}]}}", 400, GenerationStatus.InvalidRequest)]
    [InlineData("{\"error\":{\"status\":\"RESOURCE_EXHAUSTED\",\"details\":[{\"@type\":\"type.googleapis.com/google.rpc.ErrorInfo\",\"reason\":\"API_KEY_INVALID\"}]}}", 429, GenerationStatus.UsageRestricted)]
    public async Task InvalidApiKeyReasonIsClassifiedSafely(string body, int httpStatus, GenerationStatus expected)
    {
        var handler = new GeminiHttpStub((_, _) => Task.FromResult(GeminiHttpStub.Json(body, httpStatus)));
        using var transport = new GeminiTransport(handler);
        using var key = new SecretValue(SyntheticKey);
        var result = await transport.GenerateAsync(ProviderTestData.Configuration(1).Providers[0], key, new("synthetic"), CancellationToken.None);
        Assert.Equal(expected, result.Status);
        Assert.Empty(result.Text);
        Assert.Equal(1, handler.Calls);
        Assert.DoesNotContain(body, result.ToString());
    }

    /// <summary>Standard handlers cannot redirect credential-bearing requests or share a cookie context across projects.</summary>
    [Fact]
    public void StandardHandlerDisablesRedirectsAndCookiesWithoutNetworkAccess()
    {
        using var handler = new HttpClientHandler { AllowAutoRedirect = true, UseCookies = true };
        using var transport = new GeminiTransport(handler);
        Assert.False(handler.AllowAutoRedirect);
        Assert.False(handler.UseCookies);
    }

    /// <summary>REST contract uses fixed HTTPS origin, header-only synthetic key and bounded plain text output.</summary>
    [Fact]
    public async Task HeaderAndPayloadAreCorrectWithOneAttempt()
    {
        var handler = new GeminiHttpStub(async (message, ct) =>
        {
            Assert.Equal(HttpMethod.Post, message.Method);
            Assert.Equal("https", message.RequestUri!.Scheme);
            Assert.Equal("generativelanguage.googleapis.com", message.RequestUri.Host);
            Assert.Equal("/v1beta/models/gemini-test-model:generateContent", message.RequestUri.AbsolutePath);
            Assert.Equal("", message.RequestUri.Query);
            Assert.Equal(SyntheticKey, Assert.Single(message.Headers.GetValues("x-goog-api-key")));
            var body = await message.Content!.ReadAsStringAsync(ct);
            Assert.DoesNotContain(SyntheticKey, body);
            using var json = JsonDocument.Parse(body);
            Assert.Equal(128, json.RootElement.GetProperty("generationConfig").GetProperty("maxOutputTokens").GetInt32());
            Assert.Equal(1, json.RootElement.GetProperty("generationConfig").GetProperty("candidateCount").GetInt32());
            Assert.False(json.RootElement.TryGetProperty("tools", out _));
            return GeminiHttpStub.Json(SuccessJson);
        });
        using var transport = new GeminiTransport(handler);
        using var key = new SecretValue(SyntheticKey);
        var reply = await transport.GenerateAsync(ProviderTestData.Configuration(1).Providers[0], key, new("synthetic harmless prompt"), CancellationToken.None);
        Assert.Equal(1, handler.Calls);
        Assert.Equal(GenerationStatus.Succeeded, reply.Status);
        Assert.Equal("OK", reply.Text);
        Assert.Equal(new TokenUsage(100, 10, 115, 20, 5), reply.Usage);
    }

    /// <summary>Safe classification never copies Google error messages or authentication values.</summary>
    [Theory]
    [InlineData(429, "RESOURCE_EXHAUSTED", GenerationStatus.UsageRestricted)]
    [InlineData(403, "PERMISSION_DENIED", GenerationStatus.UsageRestricted)]
    [InlineData(402, "BILLING_DISABLED", GenerationStatus.UsageRestricted)]
    [InlineData(400, "FAILED_PRECONDITION", GenerationStatus.UsageRestricted)]
    [InlineData(503, "RESOURCE_EXHAUSTED", GenerationStatus.UsageRestricted)]
    [InlineData(401, "UNAUTHENTICATED", GenerationStatus.AuthenticationFailed)]
    [InlineData(503, "UNAVAILABLE", GenerationStatus.ServiceUnavailable)]
    [InlineData(500, "INTERNAL", GenerationStatus.ServiceUnavailable)]
    [InlineData(404, "NOT_FOUND", GenerationStatus.InvalidRequest)]
    [InlineData(400, "INVALID_ARGUMENT", GenerationStatus.InvalidRequest)]
    public async Task ErrorClassificationDoesNotExposeBody(int httpStatus, string status, GenerationStatus expected)
    {
        var handler = new GeminiHttpStub((_, _) => Task.FromResult(GeminiHttpStub.Json(
            JsonSerializer.Serialize(new { error = new { status, message = SyntheticKey } }), httpStatus)));
        using var transport = new GeminiTransport(handler);
        using var key = new SecretValue(SyntheticKey);
        var reply = await transport.GenerateAsync(ProviderTestData.Configuration(1).Providers[0], key, new("synthetic"), CancellationToken.None);
        Assert.Equal(expected, reply.Status);
        Assert.DoesNotContain(SyntheticKey, reply.Text);
        Assert.DoesNotContain(SyntheticKey, reply.ToString());
        Assert.Equal(1, handler.Calls);
    }

    /// <summary>Retry-After delay-seconds and HTTP dates are parsed without issuing any retry.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RetryAfterIsMetadataOnlyAtTransport(bool dateHeader)
    {
        var now = new DateTimeOffset(2026, 12, 20, 0, 0, 0, TimeSpan.Zero);
        var handler = new GeminiHttpStub((_, _) =>
        {
            var response = GeminiHttpStub.Json("{}", 503);
            response.Headers.TryAddWithoutValidation("Retry-After", dateHeader ? now.AddSeconds(60).ToString("r") : "60");
            return Task.FromResult(response);
        });
        using var transport = new GeminiTransport(handler, new ManualClock(now));
        using var key = new SecretValue(SyntheticKey);
        var reply = await transport.GenerateAsync(ProviderTestData.Configuration(1).Providers[0], key, new("synthetic"), CancellationToken.None);
        Assert.Equal(GenerationStatus.ServiceUnavailable, reply.Status);
        Assert.Equal(TimeSpan.FromSeconds(60), reply.RetryAfter);
        Assert.Equal(1, handler.Calls);
    }

    /// <summary>Missing token metadata stays unknown.</summary>
    [Fact]
    public async Task MissingUsageIsNotInvented()
    {
        using var transport = new GeminiTransport(new GeminiHttpStub((_, _) => Task.FromResult(
            GeminiHttpStub.Json("""{"candidates":[{"finishReason":"STOP","content":{"parts":[{"text":"OK"}]}}]}"""))));
        using var key = new SecretValue(SyntheticKey);
        var reply = await transport.GenerateAsync(ProviderTestData.Configuration(1).Providers[0], key, new("synthetic"), CancellationToken.None);
        Assert.Equal(GenerationStatus.Succeeded, reply.Status);
        Assert.Null(reply.Usage.InputTokens);
        Assert.Null(reply.Usage.OutputTokens);
        Assert.Null(reply.Usage.TotalTokens);
    }

    /// <summary>Malformed response shapes or usage cannot become a successful generation.</summary>
    [Theory]
    [InlineData("{not-json")]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("{\"candidates\":[null]}")]
    [InlineData("{\"usageMetadata\":{\"promptTokenCount\":-1}}")]
    [InlineData("{\"usageMetadata\":{\"promptTokenCount\":\"bad\"}}")]
    [InlineData("{\"usageMetadata\":{\"promptTokenCount\":10,\"candidatesTokenCount\":5,\"totalTokenCount\":1}}")]
    public async Task MalformedResponsesFailSafely(string body)
    {
        using var transport = new GeminiTransport(new GeminiHttpStub((_, _) => Task.FromResult(GeminiHttpStub.Json(body))));
        using var key = new SecretValue(SyntheticKey);
        var reply = await transport.GenerateAsync(ProviderTestData.Configuration(1).Providers[0], key, new("synthetic"), CancellationToken.None);
        Assert.Equal(GenerationStatus.InvalidResponse, reply.Status);
        Assert.Empty(reply.Text);
    }

    /// <summary>Provider safety decisions and function-call output are never executed or failed over.</summary>
    [Theory]
    [InlineData("{\"promptFeedback\":{\"blockReason\":\"SAFETY\"}}")]
    [InlineData("{\"candidates\":[{\"finishReason\":\"SAFETY\"}]}")]
    [InlineData("{\"candidates\":[{\"finishReason\":\"STOP\",\"content\":{\"parts\":[{\"functionCall\":{\"name\":\"never-execute\"}}]}}]}")]
    public async Task BlockedOrToolOutputIsRejected(string body)
    {
        using var transport = new GeminiTransport(new GeminiHttpStub((_, _) => Task.FromResult(GeminiHttpStub.Json(body))));
        using var key = new SecretValue(SyntheticKey);
        var reply = await transport.GenerateAsync(ProviderTestData.Configuration(1).Providers[0], key, new("synthetic"), CancellationToken.None);
        Assert.Equal(GenerationStatus.ContentBlocked, reply.Status);
        Assert.Empty(reply.Text);
    }

    /// <summary>Generated text echoing the synthetic credential is redacted; formatting excludes prompt/output.</summary>
    [Fact]
    public async Task SecretEchoAndDiagnosticsAreRedacted()
    {
        var body = JsonSerializer.Serialize(new { candidates = new[] { new { finishReason = "STOP", content = new { parts = new[] { new { text = SyntheticKey } } } } } });
        using var transport = new GeminiTransport(new GeminiHttpStub((_, _) => Task.FromResult(GeminiHttpStub.Json(body))));
        using var key = new SecretValue(SyntheticKey);
        var reply = await transport.GenerateAsync(ProviderTestData.Configuration(1).Providers[0], key, new("synthetic"), CancellationToken.None);
        Assert.Equal("[REDACTED]", reply.Text);
        Assert.DoesNotContain(SyntheticKey, key.ToString());
        Assert.DoesNotContain("prompt-secret", new GenerationRequest("prompt-secret").ToString());
        Assert.DoesNotContain("output-secret", new GenerationResult("gemini-safe", GenerationStatus.Succeeded, "output-secret", new(), 1).ToString());
    }

    /// <summary>Exception details are never propagated by the adapter.</summary>
    [Fact]
    public async Task AuthenticationExceptionIsSanitized()
    {
        using var transport = new GeminiTransport(new GeminiHttpStub((_, _) => throw new HttpRequestException(SyntheticKey)));
        using var key = new SecretValue(SyntheticKey);
        var reply = await transport.GenerateAsync(ProviderTestData.Configuration(1).Providers[0], key, new("synthetic"), CancellationToken.None);
        Assert.Equal(GenerationStatus.TransportFailure, reply.Status);
        Assert.DoesNotContain(SyntheticKey, reply.ToString());
        Assert.Empty(reply.Text);
    }

    /// <summary>Oversized success bodies cannot allocate an unbounded response or succeed.</summary>
    [Fact]
    public async Task OversizedResponseIsRejected()
    {
        using var transport = new GeminiTransport(new GeminiHttpStub((_, _) => Task.FromResult(GeminiHttpStub.Json(new string('x', 1048577)))));
        using var key = new SecretValue(SyntheticKey);
        Assert.Equal(GenerationStatus.InvalidResponse, (await transport.GenerateAsync(ProviderTestData.Configuration(1).Providers[0], key, new("synthetic"), CancellationToken.None)).Status);
    }

    /// <summary>Output cap without text is reported distinctly, with no hidden second call.</summary>
    [Fact]
    public async Task OutputLimitDoesNotTriggerRetry()
    {
        var handler = new GeminiHttpStub((_, _) => Task.FromResult(GeminiHttpStub.Json("{\"candidates\":[{\"finishReason\":\"MAX_TOKENS\"}]}")));
        using var transport = new GeminiTransport(handler);
        using var key = new SecretValue(SyntheticKey);
        Assert.Equal(GenerationStatus.OutputLimited, (await transport.GenerateAsync(ProviderTestData.Configuration(1).Providers[0], key, new("synthetic"), CancellationToken.None)).Status);
        Assert.Equal(1, handler.Calls);
    }
}
