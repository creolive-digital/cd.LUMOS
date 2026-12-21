using Lumos.Agent;
using Microsoft.Extensions.Logging;

try
{
    if (args.Length != 0) throw new InvalidOperationException();
    var settings = AgentSettings.Load(Environment.GetEnvironmentVariable);
    using var stop = new CancellationTokenSource();
    ConsoleCancelEventHandler onCancel = (_, e) => { e.Cancel = true; stop.Cancel(); };
    Console.CancelKeyPress += onCancel;
    try
    {
        using var logging = LoggerFactory.Create(builder => builder.AddSimpleConsole());
        var codexOptions = await CodexExecutionOptions.LoadOptionalAsync(Environment.GetEnvironmentVariable("LUMOS_CODEX_CONFIG")
            ?? Path.Combine(AppContext.BaseDirectory, "config", "codex.runtime.json"), stop.Token);
        var runtime = new AgentRuntime(settings, logging.CreateLogger<AgentRuntime>(),
            codex: new CodexRuntimeManager(settings.DeviceId, codexOptions));
        await runtime.RunAsync(stop.Token);
    }
    finally { Console.CancelKeyPress -= onCancel; }
    return 0;
}
catch (Exception)
{
    Console.Error.WriteLine("Agent failed. Check local configuration and Cloud availability.");
    return 2;
}
