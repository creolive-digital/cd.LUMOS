using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace Lumos.Brain;

/// <summary>Single-attempt Gemini REST adapter with fixed HTTPS origin and no raw diagnostics.</summary>
public sealed class GeminiTransport : IProviderTransport, IDisposable
{
    private const int MaximumBodyBytes = 1048576;
    private readonly HttpClient _client;
    private readonly TimeProvider _clock;

    /// <summary>Creates an adapter owning the handler; tests inject a synthetic handler.</summary>
    /// <param name="handler">Trusted handler; standard handlers are forced not to follow redirects.</param>
    /// <param name="clock">UTC clock for deterministic Retry-After date handling.</param>
    public GeminiTransport(HttpMessageHandler handler, TimeProvider? clock = null)
    {
        ArgumentNullException.ThrowIfNull(handler);
        if (handler is HttpClientHandler client) { client.AllowAutoRedirect = false; client.UseCookies = false; }
        if (handler is SocketsHttpHandler sockets) { sockets.AllowAutoRedirect = false; sockets.UseCookies = false; }
        _client = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        _clock = clock ?? TimeProvider.System;
    }

    /// <summary>Creates the owner-executed production transport without making a request.</summary>
    /// <returns>Lazy adapter with redirects disabled.</returns>
    public static GeminiTransport Create() => new(new HttpClientHandler { AllowAutoRedirect = false });

    /// <inheritdoc />
    public async Task<ProviderReply> GenerateAsync(ProviderSettings provider, SecretValue secret,
        GenerationRequest request, CancellationToken cancellationToken)
    {
        try
        {
            if (!GenerationRequestRules.TrySnapshot(request, out var validated))
                return Reply(GenerationStatus.InvalidRequest);
            request = validated;
            try { new ProviderConfiguration { Providers = [provider] }.Validate(); }
            catch (InvalidOperationException) { return Reply(GenerationStatus.InvalidRequest); }
            using var message = new HttpRequestMessage(HttpMethod.Post,
                new Uri($"https://generativelanguage.googleapis.com/v1beta/models/{Uri.EscapeDataString(provider.Model)}:generateContent"));
            secret.Attach(message);
            var contents = (request.Context?.Messages ?? [new GenerationMessage(ConversationRole.User, request.Prompt)])
                .Select(m => new { role = m.Role == ConversationRole.User ? "user" : "model", parts = new[] { new { text = m.Text } } }).ToArray();
            var payload = new Dictionary<string, object>
            {
                ["contents"] = contents,
                ["generationConfig"] = new { maxOutputTokens = request.MaxOutputTokens, candidateCount = 1 }
            };
            if (request.Context is { } context)
                payload["systemInstruction"] = new { parts = new[] { new { text = context.SystemInstruction } } };
            request.Functions?.Apply(payload, contents.Cast<object>());
            message.Content = JsonContent.Create(payload);
            using var response = await _client.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            var retryAfter = ParseRetryAfter(response, _clock.GetUtcNow());
            var body = await ReadBoundedAsync(response.Content, cancellationToken);
            JsonDocument? document = null;
            try
            {
                if (body is not null)
                    try { document = JsonDocument.Parse(body); } catch (JsonException) { }
                var root = document?.RootElement;
                if (!response.IsSuccessStatusCode)
                    return new(Classify(response.StatusCode, root), "", ReadUsage(root), retryAfter);
                if (root is not { ValueKind: JsonValueKind.Object } || !ValidUsage(root.Value)) return Reply(GenerationStatus.InvalidResponse);
                var usage = ReadUsage(root);
                if (root.Value.TryGetProperty("promptFeedback", out var feedback) && feedback.ValueKind != JsonValueKind.Object)
                    return new(GenerationStatus.InvalidResponse, "", usage);
                if (root.Value.TryGetProperty("promptFeedback", out feedback)
                    && feedback.TryGetProperty("blockReason", out var reason)
                    && reason.ValueKind == JsonValueKind.String && reason.GetString() != "BLOCK_REASON_UNSPECIFIED")
                    return new(GenerationStatus.ContentBlocked, "", usage);
                if (!root.Value.TryGetProperty("candidates", out var candidates)
                    || candidates.ValueKind != JsonValueKind.Array || candidates.GetArrayLength() != 1)
                    return new(GenerationStatus.InvalidResponse, "", usage);
                var candidate = candidates[0];
                if (candidate.ValueKind != JsonValueKind.Object) return new(GenerationStatus.InvalidResponse, "", usage);
                var finish = candidate.TryGetProperty("finishReason", out var finishValue) && finishValue.ValueKind == JsonValueKind.String
                    ? finishValue.GetString() : null;
                if (finish is not ("STOP" or "MAX_TOKENS")) return new(GenerationStatus.ContentBlocked, "", usage);
                if (candidate.TryGetProperty("content", out var functionContent) && functionContent.ValueKind == JsonValueKind.Object
                    && functionContent.TryGetProperty("parts", out var functionParts) && functionParts.ValueKind == JsonValueKind.Array
                    && functionParts.EnumerateArray().Any(p => p.ValueKind == JsonValueKind.Object && p.TryGetProperty("functionCall", out _)))
                {
                    if (request.Functions is null) return new(GenerationStatus.ContentBlocked, "", usage);
                    if (finish != "STOP") return new(GenerationStatus.InvalidFunctionCall, "", usage);
                    var parsed = ProviderFunctionTurn.Parse(functionContent);
                    return new(parsed.Status, "", usage) { FunctionTurn = parsed.Turn };
                }
                var text = new StringBuilder();
                if (candidate.TryGetProperty("content", out var content) && content.ValueKind == JsonValueKind.Object && content.TryGetProperty("parts", out var parts)
                    && parts.ValueKind == JsonValueKind.Array)
                {
                    foreach (var part in parts.EnumerateArray())
                    {
                        if (part.ValueKind != JsonValueKind.Object) return new(GenerationStatus.InvalidResponse, "", usage);
                        if (part.TryGetProperty("functionResponse", out _) || part.TryGetProperty("executableCode", out _))
                            return new(GenerationStatus.InvalidResponse, "", usage);
                        if (part.TryGetProperty("functionCall", out _)) return new(GenerationStatus.ContentBlocked, "", usage);
                        if (part.TryGetProperty("thought", out var thought))
                        {
                            if (thought.ValueKind == JsonValueKind.True) continue;
                            if (thought.ValueKind != JsonValueKind.False) return new(GenerationStatus.InvalidResponse, "", usage);
                        }
                        if (part.TryGetProperty("text", out var value) && value.ValueKind == JsonValueKind.String) text.Append(value.GetString());
                    }
                }
                if (text.Length > 65536) return new(GenerationStatus.InvalidResponse, "", usage);
                if (text.Length == 0) return new(finish == "MAX_TOKENS" ? GenerationStatus.OutputLimited : GenerationStatus.InvalidResponse, "", usage);
                return new(GenerationStatus.Succeeded, secret.Redact(text.ToString()), usage);
            }
            finally { document?.Dispose(); }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception)
        {
            // Never return raw provider bodies, authentication/transport exceptions or request objects.
            return Reply(GenerationStatus.TransportFailure);
        }
    }

    private static ProviderReply Reply(GenerationStatus status) => new(status, "", new TokenUsage());

    private static GenerationStatus Classify(HttpStatusCode code, JsonElement? root)
    {
        string? status = null;
        if (root is { ValueKind: JsonValueKind.Object } element && element.TryGetProperty("error", out var error)
            && error.ValueKind == JsonValueKind.Object && error.TryGetProperty("status", out var name) && name.ValueKind == JsonValueKind.String)
            status = name.GetString();
        if ((int)code is 402 or 403 or 429 || status is "RESOURCE_EXHAUSTED" or "PERMISSION_DENIED" or "FAILED_PRECONDITION")
            return GenerationStatus.UsageRestricted;
        if ((int)code == 401 || status == "UNAUTHENTICATED" || HasInvalidApiKeyReason(root)) return GenerationStatus.AuthenticationFailed;
        return (int)code is 500 or 502 or 503 or 504 ? GenerationStatus.ServiceUnavailable : GenerationStatus.InvalidRequest;
    }

    private static bool HasInvalidApiKeyReason(JsonElement? root)
    {
        // Inspect typed allowlisted metadata only; never classify by or expose free-form error text.
        if (root is not { ValueKind: JsonValueKind.Object } element
            || !element.TryGetProperty("error", out var error) || error.ValueKind != JsonValueKind.Object
            || !error.TryGetProperty("details", out var details) || details.ValueKind != JsonValueKind.Array) return false;
        return details.EnumerateArray().Any(detail => detail.ValueKind == JsonValueKind.Object
            && detail.TryGetProperty("@type", out var type) && type.ValueKind == JsonValueKind.String
            && type.GetString() == "type.googleapis.com/google.rpc.ErrorInfo"
            && detail.TryGetProperty("reason", out var reason) && reason.ValueKind == JsonValueKind.String
            && reason.GetString() == "API_KEY_INVALID");
    }

    private static TimeSpan? ParseRetryAfter(HttpResponseMessage response, DateTimeOffset now)
    {
        if (!response.Headers.TryGetValues("Retry-After", out var values)) return null;
        var text = values.FirstOrDefault();
        if (text is null || text.Length > 512) return null;
        if (long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds))
            return seconds >= TimeSpan.MaxValue.TotalSeconds ? TimeSpan.MaxValue : TimeSpan.FromSeconds(seconds);
        if (DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var date))
            return date > now ? date - now : TimeSpan.Zero;
        return null;
    }

    private static async Task<string?> ReadBoundedAsync(HttpContent content, CancellationToken cancellationToken)
    {
        if (content.Headers.ContentLength > MaximumBodyBytes) return null;
        await using var stream = await content.ReadAsStreamAsync(cancellationToken);
        using var memory = new MemoryStream();
        var buffer = new byte[8192];
        while (true)
        {
            var read = await stream.ReadAsync(buffer, cancellationToken);
            if (read == 0) break;
            if (memory.Length + read > MaximumBodyBytes) return null;
            memory.Write(buffer, 0, read);
        }
        return Encoding.UTF8.GetString(memory.GetBuffer(), 0, checked((int)memory.Length));
    }

    private static long? Count(JsonElement value, string name)
    {
        if (!value.TryGetProperty(name, out var count)) return null;
        return count.ValueKind == JsonValueKind.Number && count.TryGetInt64(out var number) && number is >= 0 and <= 1000000000 ? number : null;
    }

    private static bool ValidUsage(JsonElement root)
    {
        if (!root.TryGetProperty("usageMetadata", out var usage)) return true;
        if (usage.ValueKind != JsonValueKind.Object) return false;
        foreach (var name in new[] { "promptTokenCount", "candidatesTokenCount", "totalTokenCount", "cachedContentTokenCount", "thoughtsTokenCount" })
            if (usage.TryGetProperty(name, out _) && Count(usage, name) is null) return false;
        var input = Count(usage, "promptTokenCount");
        var output = Count(usage, "candidatesTokenCount");
        var total = Count(usage, "totalTokenCount");
        var cached = Count(usage, "cachedContentTokenCount") ?? 0;
        var thought = Count(usage, "thoughtsTokenCount") ?? 0;
        return (input is null || cached <= input) && (input is null || output is null || total is null || total >= input + output + thought);
    }

    private static TokenUsage ReadUsage(JsonElement? root)
    {
        if (root is not { ValueKind: JsonValueKind.Object } element || !ValidUsage(element)
            || !element.TryGetProperty("usageMetadata", out var usage)) return new();
        return new(Count(usage, "promptTokenCount"), Count(usage, "candidatesTokenCount"), Count(usage, "totalTokenCount"),
            Count(usage, "cachedContentTokenCount") ?? 0, Count(usage, "thoughtsTokenCount") ?? 0);
    }

    /// <summary>Disposes the owned HTTP client/handler; never persists request content.</summary>
    public void Dispose() => _client.Dispose();
}
