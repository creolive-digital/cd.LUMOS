using Lumos.Brain;

// Guard precedes configuration loading, environment resolution and transport creation.
if (args.Length is < 2 or > 3 || args[0] != "--allow-api-charges")
{
    Console.Error.WriteLine("No live requests made. Owner execution requires --allow-api-charges and a nonsecret configuration path.");
    return 2;
}

try
{
    using var stopping = new CancellationTokenSource();
    ConsoleCancelEventHandler cancel = (_, e) => { e.Cancel = true; stopping.Cancel(); };
    Console.CancelKeyPress += cancel;
    try
    {
        var configuration = await ProviderConfiguration.LoadAsync(args[1], stopping.Token);
        if (args.Length == 3)
        {
            configuration = configuration with { Providers = configuration.Providers.Select(p => p with { Model = args[2] }).ToArray() };
            configuration.Validate();
        }
        var store = EnvironmentSecretStore.Create(allowWindowsUserScope: true);
        using var transport = GeminiTransport.Create();
        var results = await new ProviderSmokeVerifier(store, transport).VerifyAsync(configuration,
            acknowledgeApiCharges: true, stopping.Token);
        foreach (var result in results)
        {
            var usage = result.Usage;
            var hasEssentialUsage = usage.InputTokens is not null || usage.OutputTokens is not null || usage.TotalTokens is not null;
            var thoughts = hasEssentialUsage || usage.ThoughtTokens != 0 ? usage.ThoughtTokens.ToString() : "unknown";
            var cached = hasEssentialUsage || usage.CachedInputTokens != 0 ? usage.CachedInputTokens.ToString() : "unknown";
            Console.WriteLine($"provider={result.ProviderId} status={result.Status} elapsedMs={result.ElapsedMilliseconds} inputTokens={usage.InputTokens?.ToString() ?? "unknown"} outputTokens={usage.OutputTokens?.ToString() ?? "unknown"} totalTokens={usage.TotalTokens?.ToString() ?? "unknown"} thoughtTokens={thoughts} cachedTokens={cached}");
        }
        if (stopping.IsCancellationRequested) return 3;
        return results.Count == configuration.Providers.Length && results.All(r => r.Status == GenerationStatus.Succeeded) ? 0 : 1;
    }
    finally { Console.CancelKeyPress -= cancel; }
}
catch (OperationCanceledException)
{
    Console.Error.WriteLine("Provider verification cancelled.");
    return 3;
}
catch (Exception)
{
    Console.Error.WriteLine("Provider verification unavailable. Check nonsecret configuration; raw diagnostics are suppressed.");
    return 2;
}
