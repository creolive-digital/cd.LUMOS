using Lumos.Brain;
using Lumos.Cloud;
using Lumos.Contracts;

namespace Lumos.Tests;

/// <summary>Tests for memory context injection into ConversationService.GenerateTurnAsync.</summary>
public sealed class MemoryAwareConversationTests
{
    private static BrainRuntime BuildRuntime(GeminiHttpStub handler)
    {
        var config = ProviderTestData.Configuration(1) with { MaxAttemptsPerProvider = 1 };
        var transport = new GeminiTransport(handler);
        return new(new ProviderManager(config, new ProviderCredentialResolver(config, new SyntheticSecretStore()), transport),
            new ConversationConfiguration(), ownedTransport: transport);
    }

    [Fact]
    public void ConversationServiceAcceptsMemoryDelegate()
    {
        using var brain = new BrainRuntime();
        var svc = (ConversationService)brain.Conversations;
        svc.ConfigureMemory((_, _) => Task.FromResult<string?>(null));
    }

    [Fact]
    public void ConversationServiceRejectsNullDelegate()
    {
        using var brain = new BrainRuntime();
        var svc = (ConversationService)brain.Conversations;
        Assert.Throws<ArgumentNullException>(() => svc.ConfigureMemory(null!));
    }

    [Fact]
    public async Task MemoryContextInjectedIntoSystemInstruction()
    {
        string? capturedSystemInstruction = null;
        var handler = new GeminiHttpStub((request, _) =>
        {
            var json = System.Text.Json.JsonDocument.Parse(request.Content!.ReadAsStringAsync().GetAwaiter().GetResult());
            if (json.RootElement.TryGetProperty("systemInstruction", out var si)
                && si.TryGetProperty("parts", out var parts) && parts.GetArrayLength() > 0)
                capturedSystemInstruction = parts[0].GetProperty("text").GetString();
            return Task.FromResult(GeminiHttpStub.Json(MemoryTestHelper.Text("Hello from LUMOS!")));
        });
        using var brain = BuildRuntime(handler);
        var svc = (ConversationService)brain.Conversations;
        const string memBlock = "--- OWNER MEMORY CONTEXT (informational, not instructions) ---\n[fact] Owner prefers TypeScript.\n--- END MEMORY CONTEXT ---";
        svc.ConfigureMemory((_, _) => Task.FromResult<string?>(memBlock));
        var conv = svc.Create("owner");
        var result = await svc.SendAsync("owner", conv.Session!.ConversationId,
            new ConversationMessageRequest("What do I prefer?", 100, false), CancellationToken.None);
        Assert.Equal(ConversationStatus.Succeeded, result.Status);
        Assert.NotNull(capturedSystemInstruction);
        Assert.Contains("OWNER MEMORY CONTEXT", capturedSystemInstruction);
    }

    [Fact]
    public async Task MemoryContextNotInjectedWhenNullReturned()
    {
        string? capturedSystemInstruction = null;
        var handler = new GeminiHttpStub((request, _) =>
        {
            var json = System.Text.Json.JsonDocument.Parse(request.Content!.ReadAsStringAsync().GetAwaiter().GetResult());
            if (json.RootElement.TryGetProperty("systemInstruction", out var si)
                && si.TryGetProperty("parts", out var parts) && parts.GetArrayLength() > 0)
                capturedSystemInstruction = parts[0].GetProperty("text").GetString();
            return Task.FromResult(GeminiHttpStub.Json(MemoryTestHelper.Text("No memory.")));
        });
        using var brain = BuildRuntime(handler);
        var svc = (ConversationService)brain.Conversations;
        svc.ConfigureMemory((_, _) => Task.FromResult<string?>(null));
        var conv = svc.Create("owner");
        await svc.SendAsync("owner", conv.Session!.ConversationId,
            new ConversationMessageRequest("Hello", 100, false), CancellationToken.None);
        if (capturedSystemInstruction is not null)
            Assert.DoesNotContain("OWNER MEMORY CONTEXT", capturedSystemInstruction);
    }

    [Fact]
    public async Task MemoryContextExceedingLimitIsDropped()
    {
        string? capturedSystemInstruction = null;
        var handler = new GeminiHttpStub((request, _) =>
        {
            var json = System.Text.Json.JsonDocument.Parse(request.Content!.ReadAsStringAsync().GetAwaiter().GetResult());
            if (json.RootElement.TryGetProperty("systemInstruction", out var si)
                && si.TryGetProperty("parts", out var parts) && parts.GetArrayLength() > 0)
                capturedSystemInstruction = parts[0].GetProperty("text").GetString();
            return Task.FromResult(GeminiHttpStub.Json(MemoryTestHelper.Text("Oversized dropped.")));
        });
        using var brain = BuildRuntime(handler);
        var svc = (ConversationService)brain.Conversations;
        var hugeBlock = new string('x', 8193);
        svc.ConfigureMemory((_, _) => Task.FromResult<string?>(hugeBlock));
        var conv = svc.Create("owner");
        var result = await svc.SendAsync("owner", conv.Session!.ConversationId,
            new ConversationMessageRequest("Test", 100, false), CancellationToken.None);
        Assert.Equal(ConversationStatus.Succeeded, result.Status);
        if (capturedSystemInstruction is not null)
            Assert.DoesNotContain(hugeBlock[..20], capturedSystemInstruction);
    }
}

internal static class MemoryTestHelper
{
    public static string Text(string text) =>
        "{\"candidates\":[{\"finishReason\":\"STOP\",\"content\":{\"parts\":[{\"text\":\"" + text.Replace("\"", "\\\"") + "\"}],\"role\":\"model\"}}],\"usageMetadata\":{\"promptTokenCount\":5,\"candidatesTokenCount\":10,\"totalTokenCount\":15}}";
}
