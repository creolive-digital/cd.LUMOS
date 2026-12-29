using Lumos.Agent;
using Lumos.Windows;
using Lumos.Windows.Capabilities;
using Lumos.Windows.SessionBridge;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

var host = Host.CreateDefaultBuilder(args)
    .UseWindowsService(options => options.ServiceName = "LUMOS Agent")
    .ConfigureLogging(logging =>
    {
        logging.ClearProviders();
        logging.AddSimpleConsole();
        logging.AddFilter("Microsoft", LogLevel.None);
    })
    .ConfigureServices(services =>
    {
        // Windows capabilities — config paths resolve relative to the agent exe.
        var baseDir = AppContext.BaseDirectory;
        services.AddWindowsCapabilities(
            appRegistryConfigPath:       Path.Combine(baseDir, "config", "applications.json"),
            workspaceRegistryConfigPath: Path.Combine(baseDir, "config", "workspaces.json"));

        // When running as a Windows Service (non-interactive), replace the NullSessionBridge
        // with the named-pipe client that routes desktop operations to the LUMOS Desktop app.
        if (!Environment.UserInteractive)
        {
            services.Replace(ServiceDescriptor.Singleton<ISessionBridge>(sp =>
            {
                var lifetime = sp.GetRequiredService<IHostApplicationLifetime>();
                var bridge = new PipeSessionBridgeClient();
                bridge.StartReconnectLoop(lifetime.ApplicationStopping);
                return bridge;
            }));
        }

        services.AddHostedService<AgentWorker>();
    })
    .Build();

await host.RunAsync();
