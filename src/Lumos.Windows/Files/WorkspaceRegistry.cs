using System.Text.Json;
using System.Text.Json.Serialization;

namespace Lumos.Windows.Files;

/// <summary>Owner-configured workspace allowlist. Loaded from config at startup.</summary>
public sealed class WorkspaceRegistry
{
    private readonly IReadOnlyDictionary<string, WorkspaceDescriptor> _workspaces;

    /// <summary>Loads from the given file path, or returns an empty registry if absent.</summary>
    public static async Task<WorkspaceRegistry> LoadAsync(string? configPath, CancellationToken cancellationToken = default)
    {
        if (configPath is null || !File.Exists(configPath))
            return new WorkspaceRegistry([]);

        await using var stream = File.OpenRead(configPath);
        var config = await JsonSerializer.DeserializeAsync<WorkspaceConfig>(stream,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true, AllowTrailingCommas = true },
            cancellationToken) ?? new WorkspaceConfig();

        var valid = (config.Workspaces ?? [])
            .Where(w => w.IsValid())
            .ToList();
        return new WorkspaceRegistry(valid);
    }

    private WorkspaceRegistry(IReadOnlyList<WorkspaceDescriptor> workspaces)
        => _workspaces = workspaces.ToDictionary(w => w.Id, StringComparer.OrdinalIgnoreCase);

    /// <summary>Returns all registered workspace descriptors.</summary>
    public IReadOnlyList<WorkspaceDescriptor> GetAll() => [.. _workspaces.Values];

    /// <summary>Returns the descriptor for the given workspace ID, or null if not registered.</summary>
    public WorkspaceDescriptor? Get(string id) => _workspaces.TryGetValue(id, out var d) ? d : null;

    /// <summary>Returns true if a workspace with the given ID is registered.</summary>
    public bool Contains(string id) => _workspaces.ContainsKey(id);

    private sealed class WorkspaceConfig
    {
        [JsonPropertyName("workspaces")]
        public IReadOnlyList<WorkspaceDescriptor>? Workspaces { get; init; }
    }
}
