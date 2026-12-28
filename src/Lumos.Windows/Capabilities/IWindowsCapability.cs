using Lumos.Contracts;

namespace Lumos.Windows.Capabilities;

/// <summary>Contract for a single Windows capability implementation.</summary>
public interface IWindowsCapability
{
    /// <summary>Stable registry identifier (e.g. "system.info", "screen.capture").</summary>
    string CapabilityId { get; }

    /// <summary>Display name for owner visibility.</summary>
    string DisplayName { get; }

    /// <summary>Capability category grouping.</summary>
    string Category { get; }

    /// <summary>Required permission level.</summary>
    CapabilityPermissionLevel PermissionLevel { get; }

    /// <summary>Whether the capability is currently available on this device.</summary>
    bool IsAvailable { get; }

    /// <summary>Human-readable reason the capability is unavailable, or null if available.</summary>
    string? UnavailableReason { get; }

    /// <summary>Executes the capability with bounded, validated arguments.</summary>
    /// <param name="arguments">Validated key-value arguments from the request.</param>
    /// <param name="context">Execution context (device identity, initiator, etc.).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>JSON result payload (bounded) or throws <see cref="CapabilityException"/>.</returns>
    Task<string> ExecuteAsync(IReadOnlyDictionary<string, string> arguments, CapabilityExecutionContext context, CancellationToken cancellationToken);
}

/// <summary>Thrown when a capability execution fails with a known error code.</summary>
public sealed class CapabilityException(CapabilityErrorCode code, string message) : Exception(message)
{
    /// <summary>Allowlisted error code without sensitive details.</summary>
    public CapabilityErrorCode ErrorCode { get; } = code;
}
