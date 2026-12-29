using Lumos.Windows.Capabilities;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Lumos.Agent;

/// <summary>IHostedService wrapper for AgentRuntime — enables both console and Windows Service hosting.</summary>
internal sealed class AgentWorker(ILoggerFactory loggerFactory, ICapabilityExecutor capabilityExecutor) : BackgroundService
{
    private readonly ILogger _logger = loggerFactory.CreateLogger<AgentWorker>();

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            var settings = AgentSettings.Load(Environment.GetEnvironmentVariable);
            var codexOptions = await CodexExecutionOptions.LoadOptionalAsync(
                Environment.GetEnvironmentVariable("LUMOS_CODEX_CONFIG")
                ?? Path.Combine(AppContext.BaseDirectory, "config", "codex.runtime.json"),
                stoppingToken);
            var runtimeLogger = loggerFactory.CreateLogger<AgentRuntime>();
            var runtime = new AgentRuntime(settings, runtimeLogger,
                codex: new CodexRuntimeManager(settings.DeviceId, codexOptions),
                capabilityExecutor: capabilityExecutor);
            await runtime.RunAsync(stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
        catch (Exception ex)
        {
            _logger.LogCritical(ex, "Agent crashed. Stopping host.");
            // Signal the host to stop so Windows SCM marks the service as failed.
            Environment.Exit(2);
        }
    }
}
