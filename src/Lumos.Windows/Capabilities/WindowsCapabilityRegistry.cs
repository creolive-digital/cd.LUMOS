using Lumos.Contracts;

namespace Lumos.Windows.Capabilities;

/// <summary>Immutable registry of all Windows capabilities registered at startup.</summary>
public sealed class WindowsCapabilityRegistry : ICapabilityRegistry
{
    private readonly IReadOnlyDictionary<string, IWindowsCapability> _capabilities;

    /// <summary>Initializes the registry from all registered capability instances.</summary>
    public WindowsCapabilityRegistry(IEnumerable<IWindowsCapability> capabilities)
    {
        _capabilities = capabilities.ToDictionary(c => c.CapabilityId, StringComparer.OrdinalIgnoreCase);
    }

    /// <inheritdoc/>
    public IReadOnlyList<CapabilityDescriptor> GetAll()
        => _capabilities.Values
            .Select(c => new CapabilityDescriptor(c.CapabilityId, c.DisplayName, c.Category, c.PermissionLevel, c.IsAvailable, c.UnavailableReason))
            .OrderBy(d => d.Category).ThenBy(d => d.CapabilityId)
            .ToList();

    /// <inheritdoc/>
    public CapabilityDescriptor? GetDescriptor(string capabilityId)
    {
        if (!_capabilities.TryGetValue(capabilityId, out var cap)) return null;
        return new CapabilityDescriptor(cap.CapabilityId, cap.DisplayName, cap.Category, cap.PermissionLevel, cap.IsAvailable, cap.UnavailableReason);
    }

    /// <inheritdoc/>
    public IWindowsCapability? GetCapability(string capabilityId)
        => _capabilities.TryGetValue(capabilityId, out var cap) ? cap : null;

    /// <inheritdoc/>
    public bool IsAvailable(string capabilityId)
        => _capabilities.TryGetValue(capabilityId, out var cap) && cap.IsAvailable;
}
