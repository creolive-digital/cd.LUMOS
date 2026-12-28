using Lumos.Contracts;
using Lumos.Windows.Capabilities;
using Microsoft.Extensions.Logging;

namespace Lumos.Agent;

/// <summary>Receives, validates and executes capability requests from the Cloud hub.</summary>
internal sealed class CapabilityDispatcher(
    string deviceId,
    ICapabilityExecutor executor,
    ILogger<CapabilityDispatcher> logger)
{
    /// <summary>Returns all capability descriptors registered on this device.</summary>
    internal IReadOnlyList<CapabilityDescriptor> GetDescriptors() => executor.GetDescriptors();

    /// <summary>
    /// Handles an inbound capability request from the Cloud.
    /// Returns the result to be reported back via SignalR.
    /// </summary>
    internal async Task<CapabilityResult> DispatchAsync(CapabilityRequest request, CancellationToken cancellationToken)
    {
        // Validate protocol and target device.
        var validation = CapabilityProtocol.Validate(request, DateTimeOffset.UtcNow);
        if (validation != CapabilityErrorCode.None)
        {
            logger.LogWarning("Agent rejected capability request {RequestId}: {Code}", request.RequestId, validation);
            return Fail(request.RequestId, validation);
        }

        if (!string.Equals(request.TargetDeviceId, deviceId, StringComparison.OrdinalIgnoreCase))
        {
            logger.LogWarning("Agent rejected capability request {RequestId}: wrong device", request.RequestId);
            return Fail(request.RequestId, CapabilityErrorCode.PolicyDisabled);
        }

        logger.LogInformation("Agent executing capability {CapId} request {RequestId}", request.CapabilityId, request.RequestId);
        return await executor.ExecuteAsync(request, cancellationToken);
    }

    private static CapabilityResult Fail(Guid requestId, CapabilityErrorCode code)
        => new(requestId, Protocol.Version, CapabilityStatus.Failed, null, code, DateTimeOffset.UtcNow);
}
