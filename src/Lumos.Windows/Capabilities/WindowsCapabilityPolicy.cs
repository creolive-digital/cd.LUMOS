using Lumos.Contracts;

namespace Lumos.Windows.Capabilities;

/// <summary>Default policy: validates protocol, checks registry availability, and enforces permission levels.</summary>
public sealed class WindowsCapabilityPolicy(ICapabilityRegistry registry) : ICapabilityPolicy
{
    /// <inheritdoc/>
    public Task<CapabilityErrorCode> CheckAsync(CapabilityRequest request, CancellationToken cancellationToken = default)
    {
        // Protocol validation
        var validationError = CapabilityProtocol.Validate(request, DateTimeOffset.UtcNow);
        if (validationError != CapabilityErrorCode.None)
            return Task.FromResult(validationError);

        // Capability must be registered and available.
        var cap = registry.GetCapability(request.CapabilityId);
        if (cap is null) return Task.FromResult(CapabilityErrorCode.CapabilityNotFound);
        if (!cap.IsAvailable) return Task.FromResult(CapabilityErrorCode.HardwareUnavailable);

        // L3 requires a non-empty approval token; L4 is always blocked.
        if (cap.PermissionLevel == CapabilityPermissionLevel.L4Restricted)
            return Task.FromResult(CapabilityErrorCode.PolicyDisabled);

        if (cap.PermissionLevel == CapabilityPermissionLevel.L3Sensitive
            && string.IsNullOrWhiteSpace(request.ApprovalToken))
            return Task.FromResult(CapabilityErrorCode.ApprovalRequired);

        return Task.FromResult(CapabilityErrorCode.None);
    }
}
