using System.Text.Json;
using System.Text.Json.Serialization;

namespace Lumos.Brain;

/// <summary>Memory engine configuration. Loaded from LUMOS_MEMORY_CONFIG env var (path to JSON) or config/memory.json.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record MemoryConfiguration
{
    private static readonly JsonSerializerOptions s_opts = new()
    {
        PropertyNameCaseInsensitive = true,
        AllowTrailingCommas = true
    };

    /// <summary>Whether the memory engine is globally enabled.</summary>
    [JsonPropertyName("enabled")]
    public bool Enabled { get; init; } = true;

    /// <summary>Maximum token budget for injected memory context (applies at conversation turn level).</summary>
    [JsonPropertyName("maxMemoryContextTokens")]
    public int MaxMemoryContextTokens { get; init; } = 2048;

    /// <summary>Maximum number of memories retrieved per turn.</summary>
    [JsonPropertyName("maxRetrievedMemories")]
    public int MaxRetrievedMemories { get; init; } = 10;

    /// <summary>Whether to suggest potential memories from assistant responses. Always requires owner confirmation.</summary>
    [JsonPropertyName("autoSuggestMemories")]
    public bool AutoSuggestMemories { get; init; } = true;

    /// <summary>Require owner confirmation before memories enter the confirmed pool. Must always be true.</summary>
    [JsonPropertyName("requireOwnerConfirmation")]
    public bool RequireOwnerConfirmation { get; init; } = true;

    /// <summary>Loads from path; returns default config if file not found.</summary>
    public static async Task<MemoryConfiguration> LoadAsync(string path, CancellationToken cancellationToken)
    {
        if (!File.Exists(path)) return new();
        await using var stream = File.OpenRead(path);
        return await JsonSerializer.DeserializeAsync<MemoryConfiguration>(stream, s_opts, cancellationToken) ?? new();
    }
}
