using Lumos.Contracts;

namespace Lumos.Windows.Capabilities;

/// <summary>Policy engine: validates that a capability request is permitted before execution.</summary>
public interface ICapabilityPolicy
{
    /// <summary>
    /// Checks whether the request may proceed.
    /// Returns <see cref="CapabilityErrorCode.None"/> to allow; any other code to deny.
    /// </summary>
    Task<CapabilityErrorCode> CheckAsync(CapabilityRequest request, CancellationToken cancellationToken = default);
}
