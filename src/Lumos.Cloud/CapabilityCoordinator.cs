using Lumos.Contracts;
using Microsoft.AspNetCore.SignalR;

namespace Lumos.Cloud;

/// <summary>In-memory registry and dispatch coordinator for capability requests.</summary>
internal sealed class CapabilityCoordinator(
    IHubContext<AgentHub> hub,
    TaskCoordinator tasks,
    TimeProvider clock,
    ILogger<CapabilityCoordinator> logger)
{
    private readonly object _gate = new();
    private readonly Dictionary<Guid, CapabilitySnapshot> _inflight = [];
    private readonly Dictionary<string, CapabilityDescriptor[]> _deviceDescriptors = new(StringComparer.OrdinalIgnoreCase);
    internal const int Capacity = 1024;

    // --- Capability registry (per connected device) ---

    /// <summary>Stores the capability descriptors reported by a device at registration.</summary>
    internal void RegisterDeviceCapabilities(string deviceId, CapabilityDescriptor[] descriptors)
    {
        ArgumentNullException.ThrowIfNull(descriptors);
        lock (_gate) _deviceDescriptors[deviceId] = descriptors;
        logger.LogInformation("Device {DeviceId} registered {Count} capabilities", deviceId, descriptors.Length);
    }

    /// <summary>Returns descriptors for a connected device, or empty if not registered.</summary>
    internal CapabilityDescriptor[] GetDeviceCapabilities(string deviceId)
    {
        lock (_gate) return _deviceDescriptors.TryGetValue(deviceId, out var d) ? d : [];
    }

    /// <summary>Removes cached descriptor list when device disconnects.</summary>
    internal void UnregisterDeviceCapabilities(string deviceId)
    {
        lock (_gate) _deviceDescriptors.Remove(deviceId);
    }

    // --- Capability dispatch ---

    /// <summary>Dispatches a validated capability request to the target agent. Returns snapshot or error.</summary>
    internal async Task<(CapabilityErrorCode Code, CapabilitySnapshot? Snapshot)> SubmitAsync(
        CapabilityRequest request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var validation = CapabilityProtocol.Validate(request, clock.GetUtcNow());
        if (validation != CapabilityErrorCode.None) return (validation, null);

        string? connection;
        lock (_gate)
        {
            if (_inflight.ContainsKey(request.RequestId)) return (CapabilityErrorCode.InvalidArguments, null);
            if (_inflight.Count >= Capacity) return (CapabilityErrorCode.PolicyDisabled, null);
            connection = tasks.Connection(request.TargetDeviceId);
            if (connection is null) return (CapabilityErrorCode.AgentOffline, null);
            _inflight.Add(request.RequestId, new(request, CapabilityStatus.Dispatched, null));
        }

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(5));
        try
        {
            await hub.Clients.Client(connection)
                .SendAsync(nameof(IAgentClient.ReceiveCapabilityRequest), request, deadline.Token);
            logger.LogInformation("Capability {CapId} request {ReqId} dispatched", request.CapabilityId, request.RequestId);
            return (CapabilityErrorCode.None, Get(request.RequestId));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception)
        {
            logger.LogWarning("Capability {ReqId} dispatch unavailable", request.RequestId);
            return (CapabilityErrorCode.AgentOffline, Get(request.RequestId));
        }
    }

    /// <summary>Records an Agent capability result. Called by AgentHub.ReportCapabilityResult.</summary>
    internal CapabilityErrorCode Report(string device, string connection, CapabilityResult? result)
    {
        if (result is null) return CapabilityErrorCode.InvalidArguments;
        lock (_gate)
        {
            if (!tasks.CurrentConnection(device, connection)) return CapabilityErrorCode.PolicyDisabled;
            if (!_inflight.TryGetValue(result.RequestId, out var snapshot)) return CapabilityErrorCode.InvalidArguments;
            if (snapshot.Request.TargetDeviceId != device) return CapabilityErrorCode.PolicyDisabled;
            if (result.ProtocolVersion != Protocol.Version) return CapabilityErrorCode.InvalidArguments;
            if (snapshot.Status is CapabilityStatus.Succeeded or CapabilityStatus.Failed)
                return CapabilityErrorCode.None; // idempotent for identical terminal results
            _inflight[result.RequestId] = snapshot with { Status = result.Status, Result = result };
            logger.LogInformation("Capability {ReqId} completed with {Status}", result.RequestId, result.Status);
            return CapabilityErrorCode.None;
        }
    }

    /// <summary>Returns the current snapshot for a request, refreshing expiry state.</summary>
    internal CapabilitySnapshot? Get(Guid requestId)
    {
        lock (_gate) return Refresh(requestId);
    }

    /// <summary>Returns the most recent snapshots across all in-flight requests.</summary>
    internal CapabilitySnapshot[] Recent(int max)
    {
        lock (_gate)
            return _inflight.Values
                .OrderByDescending(s => s.Request.CreatedAtUtc)
                .Take(max)
                .Select(s => Refresh(s.Request.RequestId)!)
                .Where(s => s is not null)
                .ToArray();
    }

    private CapabilitySnapshot? Refresh(Guid id)
    {
        if (!_inflight.TryGetValue(id, out var snapshot)) return null;
        if (snapshot.Status is CapabilityStatus.Dispatched or CapabilityStatus.Running
            && snapshot.Request.ExpiresAtUtc <= clock.GetUtcNow())
        {
            var result = new CapabilityResult(id, Protocol.Version,
                CapabilityStatus.Expired, null, CapabilityErrorCode.ApprovalExpired, clock.GetUtcNow());
            snapshot = snapshot with { Status = CapabilityStatus.Expired, Result = result };
            _inflight[id] = snapshot;
        }
        return snapshot;
    }
}
