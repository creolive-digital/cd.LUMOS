using Lumos.Agent;
using Microsoft.Extensions.DependencyInjection;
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
        services.AddHostedService<AgentWorker>();
    })
    .Build();

await host.RunAsync();
