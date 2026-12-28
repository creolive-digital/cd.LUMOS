using System.Text.Json;
using System.Text.Json.Serialization;

namespace Lumos.Brain;

/// <summary>
/// Configuration for the embedding provider. Loaded from LUMOS_EMBEDDING_CONFIG env var (path to JSON).
/// Auto-embedding requires explicit owner opt-in via autoEmbed=true.
/// </summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record EmbeddingConfiguration
{
    private static readonly JsonSerializerOptions s_opts = new()
    {
        PropertyNameCaseInsensitive = true,
        AllowTrailingCommas = true
    };

    /// <summary>Whether to automatically generate embeddings for new memories. Default: false (opt-in required).</summary>
    [JsonPropertyName("autoEmbed")]
    public bool AutoEmbed { get; init; } = false;

    /// <summary>Embedding model to use. Default: "models/text-embedding-004".</summary>
    [JsonPropertyName("model")]
    public string Model { get; init; } = "models/text-embedding-004";

    /// <summary>Maximum texts to embed per batch request (1–100).</summary>
    [JsonPropertyName("maxBatchSize")]
    public int MaxBatchSize { get; init; } = 10;

    /// <summary>Loads from path; returns disabled config if file not found.</summary>
    public static async Task<EmbeddingConfiguration> LoadAsync(string path, CancellationToken cancellationToken)
    {
        if (!File.Exists(path)) return new();
        await using var stream = File.OpenRead(path);
        return await JsonSerializer.DeserializeAsync<EmbeddingConfiguration>(stream, s_opts, cancellationToken)
            ?? new();
    }
}
