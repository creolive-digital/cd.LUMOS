using System.Runtime.Versioning;
using Lumos.Windows.Applications;
using Lumos.Windows.Capabilities;
using Lumos.Windows.Files;
using Lumos.Windows.Screen;
using Lumos.Windows.System;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Lumos.Windows;

/// <summary>DI registration for all Windows capabilities and supporting services.</summary>
public static class WindowsServiceExtensions
{
    /// <summary>
    /// Registers the Windows capability engine, all built-in capabilities, and supporting registries.
    /// </summary>
    /// <param name="services">The DI container.</param>
    /// <param name="appRegistryConfigPath">Optional path to applications.json config file.</param>
    /// <param name="workspaceRegistryConfigPath">Optional path to workspaces.json config file.</param>
    [SupportedOSPlatform("windows")]
    public static IServiceCollection AddWindowsCapabilities(
        this IServiceCollection services,
        string? appRegistryConfigPath = null,
        string? workspaceRegistryConfigPath = null)
    {
        // Registries — loaded synchronously at startup via blocking calls.
        // The DI container is built before the host starts, so async loading uses GetResult here.
        services.AddSingleton(sp =>
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            return ApplicationRegistry.LoadAsync(appRegistryConfigPath, cts.Token).GetAwaiter().GetResult();
        });
        services.AddSingleton(sp =>
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            return WorkspaceRegistry.LoadAsync(workspaceRegistryConfigPath, cts.Token).GetAwaiter().GetResult();
        });

        // System capabilities (all L1 read-only)
        services.AddSingleton<IWindowsCapability, SystemInfoCapability>();
        services.AddSingleton<IWindowsCapability, CpuCapability>();
        services.AddSingleton<IWindowsCapability, MemoryCapability>();
        services.AddSingleton<IWindowsCapability, DiskCapability>();
        services.AddSingleton<IWindowsCapability, UptimeCapability>();
        services.AddSingleton<IWindowsCapability, BatteryCapability>();
        services.AddSingleton<IWindowsCapability, AgentHealthCapability>();

        // Application capabilities (L1/L2/L3)
        services.AddSingleton<IWindowsCapability>(sp =>
            new ListApplicationsCapability(sp.GetRequiredService<ApplicationRegistry>()));
        services.AddSingleton<IWindowsCapability>(sp =>
            new ApplicationStatusCapability(sp.GetRequiredService<ApplicationRegistry>()));
        services.AddSingleton<IWindowsCapability>(sp =>
            new LaunchApplicationCapability(sp.GetRequiredService<ApplicationRegistry>()));
        services.AddSingleton<IWindowsCapability>(sp =>
            new CloseApplicationCapability(sp.GetRequiredService<ApplicationRegistry>()));

        // File capabilities (L1/L2)
        services.AddSingleton<IWindowsCapability>(sp =>
            new ListWorkspacesCapability(sp.GetRequiredService<WorkspaceRegistry>()));
        services.AddSingleton<IWindowsCapability>(sp =>
            new ListDirectoryCapability(sp.GetRequiredService<WorkspaceRegistry>()));
        services.AddSingleton<IWindowsCapability>(sp =>
            new ReadFileCapability(sp.GetRequiredService<WorkspaceRegistry>()));
        services.AddSingleton<IWindowsCapability>(sp =>
            new FileMetadataCapability(sp.GetRequiredService<WorkspaceRegistry>()));
        services.AddSingleton<IWindowsCapability>(sp =>
            new SearchFilesCapability(sp.GetRequiredService<WorkspaceRegistry>()));

        // Screen capture (L3)
        services.AddSingleton<IWindowsCapability, ScreenCaptureCapability>();

        // Registry, policy, executor
        services.AddSingleton<ICapabilityRegistry>(sp =>
            new WindowsCapabilityRegistry(sp.GetServices<IWindowsCapability>()));
        services.AddSingleton<ICapabilityPolicy>(sp =>
            new WindowsCapabilityPolicy(sp.GetRequiredService<ICapabilityRegistry>()));
        services.AddSingleton<ICapabilityExecutor>(sp =>
            new WindowsCapabilityExecutor(
                sp.GetRequiredService<ICapabilityRegistry>(),
                sp.GetRequiredService<ICapabilityPolicy>(),
                sp.GetRequiredService<ILogger<WindowsCapabilityExecutor>>()));

        return services;
    }
}
