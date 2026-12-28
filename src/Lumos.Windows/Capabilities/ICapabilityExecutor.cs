using Lumos.Contracts;

namespace Lumos.Windows.Capabilities;

/// <summary>Orchestrates policy check → capability lookup → execution → result.</summary>
public interface ICapabilityExecutor
{
    /// <summary>
    /// Validates the request, checks policy, executes the capability, and returns the result.
    /// Never throws for expected failure conditions; returns a failed <see cref="CapabilityResult"/> instead.
    /// </summary>
    Task<CapabilityResult> ExecuteAsync(CapabilityRequest request, CancellationToken cancellationToken = default);

    /// <summary>Returns descriptors for all registered capabilities on this device.</summary>
    IReadOnlyList<CapabilityDescriptor> GetDescriptors();
}
