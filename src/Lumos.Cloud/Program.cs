using Lumos.Brain;
using Lumos.Cloud;
using Lumos.Cloud.Configuration;
using Lumos.Persistence;

try
{
    if (args.Length != 0) throw new InvalidOperationException();
    var credentials = LocalCredentials.Load(Environment.GetEnvironmentVariable);
    var portText = Environment.GetEnvironmentVariable("LUMOS_PORT") ?? "5140";
    if (!int.TryParse(portText, out var port) || port is < 1 or > 65535) throw new InvalidOperationException();
    var browserPortText = Environment.GetEnvironmentVariable("LUMOS_BROWSER_PORT") ?? "0";
    if (!int.TryParse(browserPortText, out var browserPort) || browserPort is < 0 or > 65535) throw new InvalidOperationException();
    var browserConfigPath = Environment.GetEnvironmentVariable("LUMOS_BROWSER_AUTH_CONFIG");
    var mobileWwwRoot = Environment.GetEnvironmentVariable("LUMOS_MOBILE_WWW_ROOT");

    // Production configuration: load and validate when LUMOS_DEPLOY_MODE=Production.
    var deployModeText = Environment.GetEnvironmentVariable("LUMOS_DEPLOY_MODE") ?? "LocalDevelopment";
    ProductionConfiguration? productionConfig = null;
    if (string.Equals(deployModeText, "Production", StringComparison.OrdinalIgnoreCase))
    {
        var productionConfigPath = Environment.GetEnvironmentVariable("LUMOS_PRODUCTION_CONFIG")
            ?? throw new InvalidOperationException("LUMOS_PRODUCTION_CONFIG is required in Production mode.");
        productionConfig = await ProductionConfiguration.LoadAsync(productionConfigPath, CancellationToken.None);
        productionConfig.ValidateForProduction();
        // In production, use the port from production config unless LUMOS_PORT explicitly overrides it.
        if (port == 5140 && productionConfig.InternalPort != 5140)
            port = productionConfig.InternalPort;
    }

    // Browser auth: required when browserPort > 0 (dev TLS) OR in production mode (behind Nginx TLS).
    // In production, Nginx terminates TLS so browserPort=0, but browser auth credentials are still required.
    var browserAuthRequired = browserPort > 0 || productionConfig is not null;
    var browserCredentials = browserAuthRequired
        ? BrowserCredentials.LoadFile(browserConfigPath, mobileWwwRoot)
        : null;
    if (browserAuthRequired && browserCredentials is null)
        throw new InvalidOperationException("Browser auth credentials required (LUMOS_BROWSER_AUTH_CONFIG must point to a valid browser-auth.json).");

    using var stopping = new CancellationTokenSource();
    ConsoleCancelEventHandler onCancel = (_, e) => { e.Cancel = true; stopping.Cancel(); };
    Console.CancelKeyPress += onCancel;
    try
    {
        var providerPath = Environment.GetEnvironmentVariable("LUMOS_GEMINI_CONFIG")
            ?? Path.Combine(AppContext.BaseDirectory, "config", "gemini.providers.json");
        var conversationPath = Environment.GetEnvironmentVariable("LUMOS_CONVERSATION_CONFIG")
            ?? Path.Combine(AppContext.BaseDirectory, "config", "conversation.json");
        var livePath = Environment.GetEnvironmentVariable("LUMOS_LIVE_CONFIG");
        var dbConfigPath = Environment.GetEnvironmentVariable("LUMOS_DB_CONFIG")
            ?? Path.Combine(AppContext.BaseDirectory, "config", "persistence.json");
        var memoryConfigPath = Environment.GetEnvironmentVariable("LUMOS_MEMORY_CONFIG")
            ?? Path.Combine(AppContext.BaseDirectory, "config", "memory.json");
        PersistenceConfiguration? persistenceConfig = null;
        MemoryConfiguration? memoryConfig = null;
        if (File.Exists(dbConfigPath))
        {
            persistenceConfig = await PersistenceConfiguration.LoadAsync(dbConfigPath, stopping.Token);
            memoryConfig = await MemoryConfiguration.LoadAsync(memoryConfigPath, stopping.Token);
        }
        // Production mode requires persistence.
        if (productionConfig is not null && persistenceConfig is null)
            throw new InvalidOperationException("Production mode requires LUMOS_DB_CONFIG to be configured.");

        using var brain = await BrainRuntime.LoadAsync(providerPath, conversationPath, stopping.Token, livePath: livePath);
        await using var app = CloudApplication.Build(credentials, port, brain: brain,
            browserCredentials: browserCredentials, browserPort: browserPort, mobileWwwRoot: mobileWwwRoot,
            liveClient: brain.LiveClient, persistenceConfig: persistenceConfig, memoryConfig: memoryConfig,
            productionConfig: productionConfig);
        if (persistenceConfig is not null)
            await CloudApplication.InitializePersistenceAsync(app, persistenceConfig, stopping.Token);
        await app.RunAsync(stopping.Token);
    }
    catch (OperationCanceledException) when (stopping.IsCancellationRequested) { }
    finally { Console.CancelKeyPress -= onCancel; }
    return 0;
}
catch (Exception)
{
    // Never print exception/configuration objects, which may contain external values.
    Console.Error.WriteLine("Cloud startup failed. Check local credentials, loopback port availability, and production configuration.");
    return 2;
}
