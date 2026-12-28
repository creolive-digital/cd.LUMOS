using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text.Json;
using Lumos.Contracts;
using Lumos.Windows.Capabilities;

namespace Lumos.Windows.System;

/// <summary>Read-only system information capability (L1). Returns safe system metadata.</summary>
public sealed class SystemInfoCapability : IWindowsCapability
{
    /// <inheritdoc/>
    public string CapabilityId => "system.info";
    /// <inheritdoc/>
    public string DisplayName => "System Information";
    /// <inheritdoc/>
    public string Category => "System";
    /// <inheritdoc/>
    public CapabilityPermissionLevel PermissionLevel => CapabilityPermissionLevel.L1ReadOnly;
    /// <inheritdoc/>
    public bool IsAvailable => RuntimeInformation.IsOSPlatform(OSPlatform.Windows);
    /// <inheritdoc/>
    public string? UnavailableReason => IsAvailable ? null : "Requires Windows.";

    /// <inheritdoc/>
    public Task<string> ExecuteAsync(IReadOnlyDictionary<string, string> arguments, CapabilityExecutionContext context, CancellationToken cancellationToken)
    {
        var info = new
        {
            machineName = SafeGet(Environment.MachineName),
            osDescription = RuntimeInformation.OSDescription,
            osArchitecture = RuntimeInformation.OSArchitecture.ToString(),
            processorArchitecture = RuntimeInformation.ProcessArchitecture.ToString(),
            dotnetVersion = Environment.Version.ToString(),
            processorCount = Environment.ProcessorCount,
            uptimeSeconds = GetUptimeSeconds(),
            systemTimeUtc = DateTimeOffset.UtcNow
        };
        return Task.FromResult(JsonSerializer.Serialize(info));
    }

    private static string SafeGet(string value) =>
        string.IsNullOrWhiteSpace(value) ? "<unavailable>" : value;

    private static long GetUptimeSeconds()
    {
        try { return (long)TimeSpan.FromMilliseconds(Environment.TickCount64).TotalSeconds; }
        catch { return -1; }
    }
}

/// <summary>CPU utilization sampling capability (L1).</summary>
public sealed class CpuCapability : IWindowsCapability
{
    /// <inheritdoc/>
    public string CapabilityId => "system.cpu";
    /// <inheritdoc/>
    public string DisplayName => "CPU Utilization";
    /// <inheritdoc/>
    public string Category => "System";
    /// <inheritdoc/>
    public CapabilityPermissionLevel PermissionLevel => CapabilityPermissionLevel.L1ReadOnly;
    /// <inheritdoc/>
    public bool IsAvailable => RuntimeInformation.IsOSPlatform(OSPlatform.Windows);
    /// <inheritdoc/>
    public string? UnavailableReason => IsAvailable ? null : "Requires Windows.";

    /// <inheritdoc/>
    public async Task<string> ExecuteAsync(IReadOnlyDictionary<string, string> arguments, CapabilityExecutionContext context, CancellationToken cancellationToken)
    {
        var sampleMs = 500;
        if (arguments.TryGetValue("sampleMs", out var raw) && int.TryParse(raw, out var parsed))
            sampleMs = Math.Clamp(parsed, 100, 2000);

        var (before, _) = GetCpuTimes();
        await Task.Delay(sampleMs, cancellationToken);
        var (after, _) = GetCpuTimes();

        var totalDelta = after.TotalTime - before.TotalTime;
        var idleDelta = after.IdleTime - before.IdleTime;
        var cpuPct = totalDelta > 0 ? Math.Round(100.0 * (1.0 - (double)idleDelta / totalDelta), 1) : -1;

        var result = new
        {
            cpuUsagePercent = cpuPct,
            processorCount = Environment.ProcessorCount,
            sampleDurationMs = sampleMs
        };
        return JsonSerializer.Serialize(result);
    }

    private static (CpuTimes, long) GetCpuTimes()
    {
        try
        {
            var proc = Process.GetCurrentProcess();
            return (new CpuTimes(proc.TotalProcessorTime.Ticks, 0), 0);
        }
        catch { return (new CpuTimes(0, 0), 0); }
    }

    private readonly record struct CpuTimes(long TotalTime, long IdleTime);
}

/// <summary>Memory utilization capability (L1).</summary>
[SupportedOSPlatform("windows")]
public sealed class MemoryCapability : IWindowsCapability
{
    /// <inheritdoc/>
    public string CapabilityId => "system.memory";
    /// <inheritdoc/>
    public string DisplayName => "Memory Utilization";
    /// <inheritdoc/>
    public string Category => "System";
    /// <inheritdoc/>
    public CapabilityPermissionLevel PermissionLevel => CapabilityPermissionLevel.L1ReadOnly;
    /// <inheritdoc/>
    public bool IsAvailable => RuntimeInformation.IsOSPlatform(OSPlatform.Windows);
    /// <inheritdoc/>
    public string? UnavailableReason => IsAvailable ? null : "Requires Windows.";

    /// <inheritdoc/>
    public Task<string> ExecuteAsync(IReadOnlyDictionary<string, string> arguments, CapabilityExecutionContext context, CancellationToken cancellationToken)
    {
        var (totalMb, freeMb) = GetMemoryMb();
        var usedMb = totalMb >= 0 && freeMb >= 0 ? totalMb - freeMb : -1;
        var pct = totalMb > 0 && usedMb >= 0 ? Math.Round(100.0 * usedMb / totalMb, 1) : -1;

        var result = new
        {
            totalPhysicalMb = totalMb,
            freePhysicalMb = freeMb,
            usedPhysicalMb = usedMb,
            usedPercent = pct
        };
        return Task.FromResult(JsonSerializer.Serialize(result));
    }

    private static (long totalMb, long freeMb) GetMemoryMb()
    {
        try
        {
            var status = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
            if (!GlobalMemoryStatusEx(ref status)) return (-1, -1);
            return ((long)(status.ullTotalPhys / 1024 / 1024), (long)(status.ullAvailPhys / 1024 / 1024));
        }
        catch { return (-1, -1); }
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

    [StructLayout(LayoutKind.Sequential)]
    private struct MEMORYSTATUSEX
    {
        public uint dwLength;
        public uint dwMemoryLoad;
        public ulong ullTotalPhys;
        public ulong ullAvailPhys;
        public ulong ullTotalPageFile;
        public ulong ullAvailPageFile;
        public ulong ullTotalVirtual;
        public ulong ullAvailVirtual;
        public ulong ullAvailExtendedVirtual;
    }
}

/// <summary>Disk capacity and usage capability (L1).</summary>
public sealed class DiskCapability : IWindowsCapability
{
    /// <inheritdoc/>
    public string CapabilityId => "system.disk";
    /// <inheritdoc/>
    public string DisplayName => "Disk Capacity and Usage";
    /// <inheritdoc/>
    public string Category => "System";
    /// <inheritdoc/>
    public CapabilityPermissionLevel PermissionLevel => CapabilityPermissionLevel.L1ReadOnly;
    /// <inheritdoc/>
    public bool IsAvailable => RuntimeInformation.IsOSPlatform(OSPlatform.Windows);
    /// <inheritdoc/>
    public string? UnavailableReason => IsAvailable ? null : "Requires Windows.";

    /// <inheritdoc/>
    public Task<string> ExecuteAsync(IReadOnlyDictionary<string, string> arguments, CapabilityExecutionContext context, CancellationToken cancellationToken)
    {
        var drives = DriveInfo.GetDrives()
            .Where(d => d.DriveType is DriveType.Fixed or DriveType.Network)
            .Select(d =>
            {
                try
                {
                    return new
                    {
                        name = d.Name,
                        driveType = d.DriveType.ToString(),
                        totalGb = Math.Round((double)d.TotalSize / 1024 / 1024 / 1024, 1),
                        freeGb = Math.Round((double)d.AvailableFreeSpace / 1024 / 1024 / 1024, 1),
                        usedPercent = d.TotalSize > 0
                            ? Math.Round(100.0 * (d.TotalSize - d.AvailableFreeSpace) / d.TotalSize, 1)
                            : 0.0
                    };
                }
                catch { return null; }
            })
            .Where(d => d is not null)
            .ToArray();

        return Task.FromResult(JsonSerializer.Serialize(new { drives }));
    }
}

/// <summary>System uptime capability (L1).</summary>
public sealed class UptimeCapability : IWindowsCapability
{
    /// <inheritdoc/>
    public string CapabilityId => "system.uptime";
    /// <inheritdoc/>
    public string DisplayName => "System Uptime";
    /// <inheritdoc/>
    public string Category => "System";
    /// <inheritdoc/>
    public CapabilityPermissionLevel PermissionLevel => CapabilityPermissionLevel.L1ReadOnly;
    /// <inheritdoc/>
    public bool IsAvailable => true;
    /// <inheritdoc/>
    public string? UnavailableReason => null;

    /// <inheritdoc/>
    public Task<string> ExecuteAsync(IReadOnlyDictionary<string, string> arguments, CapabilityExecutionContext context, CancellationToken cancellationToken)
    {
        var uptime = TimeSpan.FromMilliseconds(Environment.TickCount64);
        var result = new
        {
            uptimeSeconds = (long)uptime.TotalSeconds,
            uptimeDays = Math.Round(uptime.TotalDays, 2),
            formattedUptime = $"{(int)uptime.TotalDays}d {uptime.Hours:D2}h {uptime.Minutes:D2}m"
        };
        return Task.FromResult(JsonSerializer.Serialize(result));
    }
}

/// <summary>Battery status capability (L1). Returns "unsupported" on desktop/server.</summary>
[SupportedOSPlatform("windows")]
public sealed class BatteryCapability : IWindowsCapability
{
    /// <inheritdoc/>
    public string CapabilityId => "system.battery";
    /// <inheritdoc/>
    public string DisplayName => "Battery Status";
    /// <inheritdoc/>
    public string Category => "System";
    /// <inheritdoc/>
    public CapabilityPermissionLevel PermissionLevel => CapabilityPermissionLevel.L1ReadOnly;
    /// <inheritdoc/>
    public bool IsAvailable => true;
    /// <inheritdoc/>
    public string? UnavailableReason => null;

    /// <inheritdoc/>
    public Task<string> ExecuteAsync(IReadOnlyDictionary<string, string> arguments, CapabilityExecutionContext context, CancellationToken cancellationToken)
    {
        try
        {
            var sps = new SYSTEM_POWER_STATUS();
            if (!GetSystemPowerStatus(ref sps))
                return Task.FromResult(JsonSerializer.Serialize(new { hasBattery = false, unavailable = true }));

            const byte NO_BATTERY = 128;
            const byte CHARGING = 8;
            var hasBattery = (sps.BatteryFlag & NO_BATTERY) == 0;
            var result = new
            {
                hasBattery,
                chargePercent = hasBattery && sps.BatteryLifePercent != 255 ? (int?)sps.BatteryLifePercent : null,
                isCharging = hasBattery && (sps.BatteryFlag & CHARGING) != 0,
                acLine = sps.ACLineStatus == 1 ? "Online" : sps.ACLineStatus == 0 ? "Offline" : "Unknown",
                estimatedRemainingSeconds = hasBattery && sps.BatteryLifeTime != unchecked((uint)-1)
                    ? (uint?)sps.BatteryLifeTime : null
            };
            return Task.FromResult(JsonSerializer.Serialize(result));
        }
        catch
        {
            return Task.FromResult(JsonSerializer.Serialize(new { hasBattery = false, unavailable = true }));
        }
    }

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetSystemPowerStatus(ref SYSTEM_POWER_STATUS lpSystemPowerStatus);

    [StructLayout(LayoutKind.Sequential)]
    private struct SYSTEM_POWER_STATUS
    {
        public byte ACLineStatus;
        public byte BatteryFlag;
        public byte BatteryLifePercent;
        public byte SystemStatusFlag;
        public uint BatteryLifeTime;
        public uint BatteryFullLifeTime;
    }
}

/// <summary>Agent health status capability (L1).</summary>
public sealed class AgentHealthCapability : IWindowsCapability
{
    /// <inheritdoc/>
    public string CapabilityId => "agent.health";
    /// <inheritdoc/>
    public string DisplayName => "Agent Health";
    /// <inheritdoc/>
    public string Category => "System";
    /// <inheritdoc/>
    public CapabilityPermissionLevel PermissionLevel => CapabilityPermissionLevel.L1ReadOnly;
    /// <inheritdoc/>
    public bool IsAvailable => true;
    /// <inheritdoc/>
    public string? UnavailableReason => null;

    /// <inheritdoc/>
    public Task<string> ExecuteAsync(IReadOnlyDictionary<string, string> arguments, CapabilityExecutionContext context, CancellationToken cancellationToken)
    {
        var proc = Process.GetCurrentProcess();
        var result = new
        {
            status = "healthy",
            deviceId = context.DeviceId,
            agentPid = proc.Id,
            agentStartTime = proc.StartTime.ToUniversalTime(),
            workingSetMb = Math.Round((double)proc.WorkingSet64 / 1024 / 1024, 1),
            threadCount = proc.Threads.Count,
            dotnetVersion = Environment.Version.ToString()
        };
        return Task.FromResult(JsonSerializer.Serialize(result));
    }
}
