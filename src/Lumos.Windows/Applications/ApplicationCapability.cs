using System.Diagnostics;
using System.Text.Json;
using Lumos.Contracts;
using Lumos.Windows.Capabilities;
using Lumos.Windows.SessionBridge;

namespace Lumos.Windows.Applications;

/// <summary>Lists registered (approved) applications and their current run status (L1).</summary>
public sealed class ListApplicationsCapability(ApplicationRegistry registry) : IWindowsCapability
{
    /// <inheritdoc/>
    public string CapabilityId => "apps.list";
    /// <inheritdoc/>
    public string DisplayName => "List Approved Applications";
    /// <inheritdoc/>
    public string Category => "Applications";
    /// <inheritdoc/>
    public CapabilityPermissionLevel PermissionLevel => CapabilityPermissionLevel.L1ReadOnly;
    /// <inheritdoc/>
    public bool IsAvailable => true;
    /// <inheritdoc/>
    public string? UnavailableReason => null;

    /// <inheritdoc/>
    public Task<string> ExecuteAsync(IReadOnlyDictionary<string, string> arguments, CapabilityExecutionContext context, CancellationToken cancellationToken)
    {
        var apps = registry.GetAll().Select(a => new
        {
            id = a.Id,
            displayName = a.DisplayName,
            supportedOperations = a.SupportedOperations,
            launchPermissionLevel = a.LaunchPermissionLevel,
            executableResolved = registry.ResolveExecutable(a.Id) is not null
        });
        return Task.FromResult(JsonSerializer.Serialize(new { applications = apps }));
    }
}

/// <summary>Checks whether an approved application is currently running (L1).</summary>
public sealed class ApplicationStatusCapability(ApplicationRegistry registry) : IWindowsCapability
{
    /// <inheritdoc/>
    public string CapabilityId => "apps.status";
    /// <inheritdoc/>
    public string DisplayName => "Application Status";
    /// <inheritdoc/>
    public string Category => "Applications";
    /// <inheritdoc/>
    public CapabilityPermissionLevel PermissionLevel => CapabilityPermissionLevel.L1ReadOnly;
    /// <inheritdoc/>
    public bool IsAvailable => true;
    /// <inheritdoc/>
    public string? UnavailableReason => null;

    /// <inheritdoc/>
    public Task<string> ExecuteAsync(IReadOnlyDictionary<string, string> arguments, CapabilityExecutionContext context, CancellationToken cancellationToken)
    {
        if (!arguments.TryGetValue("appId", out var appId) || string.IsNullOrWhiteSpace(appId))
            throw new CapabilityException(CapabilityErrorCode.InvalidArguments, "appId argument required.");

        var app = registry.Get(appId)
            ?? throw new CapabilityException(CapabilityErrorCode.ResourceNotAllowed, "Application not registered.");

        var exe = registry.ResolveExecutable(appId);
        if (exe is null)
            return Task.FromResult(JsonSerializer.Serialize(new { appId, isRunning = false, reason = "executable_not_found" }));

        var exeName = Path.GetFileNameWithoutExtension(exe);
        var runningInstances = Process.GetProcessesByName(exeName)
            .Where(p =>
            {
                try { return !p.HasExited; }
                catch { return false; }
            })
            .Select(p =>
            {
                try { return new { pid = p.Id, startTime = p.StartTime.ToUniversalTime() }; }
                catch { return null; }
            })
            .Where(x => x is not null)
            .ToArray();

        return Task.FromResult(JsonSerializer.Serialize(new
        {
            appId,
            displayName = app.DisplayName,
            isRunning = runningInstances.Length > 0,
            instanceCount = runningInstances.Length,
            instances = runningInstances
        }));
    }
}

/// <summary>Launches an approved application by registry ID (L2). No arbitrary paths or arguments.</summary>
public sealed class LaunchApplicationCapability(ApplicationRegistry registry, ISessionBridge bridge) : IWindowsCapability
{
    /// <inheritdoc/>
    public string CapabilityId => "apps.launch";
    /// <inheritdoc/>
    public string DisplayName => "Launch Application";
    /// <inheritdoc/>
    public string Category => "Applications";
    /// <inheritdoc/>
    public CapabilityPermissionLevel PermissionLevel => CapabilityPermissionLevel.L2Controlled;
    /// <inheritdoc/>
    public bool IsAvailable => true;
    /// <inheritdoc/>
    public string? UnavailableReason => null;

    /// <inheritdoc/>
    public async Task<string> ExecuteAsync(IReadOnlyDictionary<string, string> arguments, CapabilityExecutionContext context, CancellationToken cancellationToken)
    {
        if (!arguments.TryGetValue("appId", out var appId) || string.IsNullOrWhiteSpace(appId))
            throw new CapabilityException(CapabilityErrorCode.InvalidArguments, "appId argument required.");

        var app = registry.Get(appId)
            ?? throw new CapabilityException(CapabilityErrorCode.ResourceNotAllowed, "Application not registered.");

        if (!app.SupportedOperations.Contains("launch", StringComparer.OrdinalIgnoreCase))
            throw new CapabilityException(CapabilityErrorCode.PolicyDisabled, "Launch not permitted for this application.");

        var exe = registry.ResolveExecutable(appId)
            ?? throw new CapabilityException(CapabilityErrorCode.HardwareUnavailable, "No valid executable path found.");

        // Reject arbitrary arguments; only use a registered template if provided.
        arguments.TryGetValue("argTemplate", out var argTemplate);
        string? resolvedArgs = null;
        if (!string.IsNullOrWhiteSpace(argTemplate))
        {
            if (!app.ApprovedArgTemplates.Contains(argTemplate, StringComparer.Ordinal))
                throw new CapabilityException(CapabilityErrorCode.ResourceNotAllowed, "Argument template not approved.");
            resolvedArgs = argTemplate;
        }

        // When running as a Windows Service (no interactive session), route via the session bridge.
        if (!Environment.UserInteractive && bridge.IsAvailable)
            return await bridge.LaunchApplicationAsync(exe, resolvedArgs ?? string.Empty, cancellationToken);

        if (!Environment.UserInteractive)
            throw new CapabilityException(CapabilityErrorCode.HardwareUnavailable,
                "Application launch requires the LUMOS Desktop app to be running. " +
                "The agent is running as a background service with no interactive session.");

        var psi = new ProcessStartInfo(exe)
        {
            UseShellExecute = true,
            CreateNoWindow = false,
            WorkingDirectory = app.WorkingDirectory ?? Path.GetDirectoryName(exe) ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)
        };
        if (!string.IsNullOrWhiteSpace(resolvedArgs)) psi.Arguments = resolvedArgs;

        var proc = Process.Start(psi);
        return JsonSerializer.Serialize(new
        {
            appId,
            displayName = app.DisplayName,
            launched = proc is not null,
            pid = proc?.Id
        });
    }
}

/// <summary>Requests graceful closure of an approved running application (L3).</summary>
public sealed class CloseApplicationCapability(ApplicationRegistry registry) : IWindowsCapability
{
    /// <inheritdoc/>
    public string CapabilityId => "apps.close";
    /// <inheritdoc/>
    public string DisplayName => "Close Application";
    /// <inheritdoc/>
    public string Category => "Applications";
    /// <inheritdoc/>
    public CapabilityPermissionLevel PermissionLevel => CapabilityPermissionLevel.L3Sensitive;
    /// <inheritdoc/>
    public bool IsAvailable => true;
    /// <inheritdoc/>
    public string? UnavailableReason => null;

    /// <inheritdoc/>
    public Task<string> ExecuteAsync(IReadOnlyDictionary<string, string> arguments, CapabilityExecutionContext context, CancellationToken cancellationToken)
    {
        if (!arguments.TryGetValue("appId", out var appId) || string.IsNullOrWhiteSpace(appId))
            throw new CapabilityException(CapabilityErrorCode.InvalidArguments, "appId argument required.");

        var app = registry.Get(appId)
            ?? throw new CapabilityException(CapabilityErrorCode.ResourceNotAllowed, "Application not registered.");

        if (!app.SupportedOperations.Contains("close", StringComparer.OrdinalIgnoreCase))
            throw new CapabilityException(CapabilityErrorCode.PolicyDisabled, "Close not permitted for this application.");

        var exe = registry.ResolveExecutable(appId);
        if (exe is null)
            return Task.FromResult(JsonSerializer.Serialize(new { appId, closed = 0, notRunning = true }));

        var exeName = Path.GetFileNameWithoutExtension(exe);
        var processes = Process.GetProcessesByName(exeName);
        var closed = 0;

        foreach (var proc in processes)
        {
            try
            {
                if (!proc.HasExited)
                {
                    proc.CloseMainWindow();
                    closed++;
                }
            }
            catch { }
            finally { proc.Dispose(); }
        }

        return Task.FromResult(JsonSerializer.Serialize(new
        {
            appId,
            displayName = app.DisplayName,
            closed,
            requestedClose = processes.Length
        }));
    }
}
