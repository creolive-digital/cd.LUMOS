using System.Security.Claims;
using Lumos.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace Lumos.Cloud;

/// <summary>Typed server-to-device callback; carries only the validated DTO.</summary>
internal interface IAgentClient
{
    /// <summary>Delivers an allowlisted task; device acknowledges separately.</summary>
    Task ReceiveTask(TaskRequest request);
    /// <summary>Returns sanitized installation and approved workspace metadata only.</summary>
    Task<CodexAgentInfo> GetCodexInfo();
    /// <summary>Queues exactly one immutable server-approved review; never a generic command.</summary>
    Task ReceiveCodexTask(CodexDispatch dispatch);
    /// <summary>Requests cancellation of a correlated owned review.</summary>
    Task CancelCodexTask(CodexCancellation cancellation);
    /// <summary>Dispatches a validated, policy-checked capability request to the device.</summary>
    Task ReceiveCapabilityRequest(CapabilityRequest request);
}

/// <summary>Device-only hub; identity always derives from validated claims.</summary>
[Authorize(Policy = "Device")]
internal sealed class AgentHub(
    TaskCoordinator coordinator,
    CodexTaskCoordinator codex,
    CapabilityCoordinator? capabilities = null) : Hub<IAgentClient>
{
    private string Device => Context.User!.FindFirstValue(ClaimTypes.NameIdentifier)!;

    /// <inheritdoc />
    public override async Task OnConnectedAsync()
    {
        if (!coordinator.Register(Device, Context.ConnectionId))
        {
            Context.Abort();
            throw new HubException("Device connection already registered.");
        }
        await base.OnConnectedAsync();
    }

    /// <inheritdoc />
    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        coordinator.Disconnect(Device, Context.ConnectionId);
        capabilities?.UnregisterDeviceCapabilities(Device);
        await base.OnDisconnectedAsync(exception);
    }

    /// <summary>Returns registered identity/version without exposing the transport ID.</summary>
    public AgentConnectionInfo GetConnectionInfo() => coordinator.Agents().Single(info => info.DeviceId == Device);

    /// <summary>Acknowledges only tasks assigned to this current authenticated connection.</summary>
    public ProtocolErrorCode Acknowledge(Guid taskId) => coordinator.Acknowledge(Device, Context.ConnectionId, taskId);

    /// <summary>Validates and records a correlated terminal report from the assigned device.</summary>
    public ProtocolErrorCode ReportResult(TaskResult? result) => coordinator.Report(Device, Context.ConnectionId, result);

    /// <summary>Records bounded Codex evidence only for the assigned authenticated current connection.</summary>
    public CodexErrorCode ReportCodexUpdate(CodexTaskUpdate? update) => codex.Report(Device, Context.ConnectionId, update);

    /// <summary>Stores capability descriptors reported by this device at registration.</summary>
    public void RegisterCapabilities(CapabilityDescriptor[]? descriptors)
    {
        if (capabilities is null || descriptors is null) return;
        capabilities.RegisterDeviceCapabilities(Device, descriptors);
    }

    /// <summary>Records a capability result from the authenticated device connection.</summary>
    public CapabilityErrorCode ReportCapabilityResult(CapabilityResult? result)
    {
        if (capabilities is null) return CapabilityErrorCode.PolicyDisabled;
        return capabilities.Report(Device, Context.ConnectionId, result);
    }
}
