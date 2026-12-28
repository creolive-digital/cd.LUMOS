using Lumos.Contracts;

namespace Lumos.Windows.Capabilities;

/// <summary>Registry of all available Windows capabilities on this device.</summary>
public interface ICapabilityRegistry
{
    /// <summary>Returns all registered capability descriptors.</summary>
    IReadOnlyList<CapabilityDescriptor> GetAll();

    /// <summary>Returns the descriptor for a specific capability, or null if not found.</summary>
    CapabilityDescriptor? GetDescriptor(string capabilityId);

    /// <summary>Returns the implementation for a specific capability, or null if not registered.</summary>
    IWindowsCapability? GetCapability(string capabilityId);

    /// <summary>Returns true if the capability is registered and currently available.</summary>
    bool IsAvailable(string capabilityId);
}
