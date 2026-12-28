using System.Text.Json;
using System.Text.Json.Serialization;

namespace Lumos.Windows.Applications;

/// <summary>Owner-configured application allowlist. Loaded from config file at startup.</summary>
public sealed class ApplicationRegistry
{
    private readonly IReadOnlyDictionary<string, ApplicationDescriptor> _apps;

    /// <summary>Loads from the given file path, or returns an empty registry if the file is absent.</summary>
    public static async Task<ApplicationRegistry> LoadAsync(string? configPath, CancellationToken cancellationToken = default)
    {
        if (configPath is null || !File.Exists(configPath))
            return new ApplicationRegistry([]);

        await using var stream = File.OpenRead(configPath);
        var config = await JsonSerializer.DeserializeAsync<ApplicationConfig>(stream,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true, AllowTrailingCommas = true },
            cancellationToken) ?? new ApplicationConfig();

        var valid = (config.Applications ?? [])
            .Where(a => a.IsValid())
            .ToList();
        return new ApplicationRegistry(valid);
    }

    private ApplicationRegistry(IReadOnlyList<ApplicationDescriptor> apps)
        => _apps = apps.ToDictionary(a => a.Id, StringComparer.OrdinalIgnoreCase);

    /// <summary>Returns all registered application descriptors.</summary>
    public IReadOnlyList<ApplicationDescriptor> GetAll() => [.. _apps.Values];

    /// <summary>Returns the descriptor for the given application ID, or null if not registered.</summary>
    public ApplicationDescriptor? Get(string id) => _apps.TryGetValue(id, out var d) ? d : null;

    /// <summary>Returns true if an application with the given ID is registered.</summary>
    public bool Contains(string id) => _apps.ContainsKey(id);

    /// <summary>Resolves the first existing executable path for the given application.</summary>
    public string? ResolveExecutable(string id)
    {
        if (!_apps.TryGetValue(id, out var app)) return null;
        return app.ExecutablePaths.FirstOrDefault(File.Exists);
    }

    private sealed class ApplicationConfig
    {
        [JsonPropertyName("applications")]
        public IReadOnlyList<ApplicationDescriptor>? Applications { get; init; }
    }
}
