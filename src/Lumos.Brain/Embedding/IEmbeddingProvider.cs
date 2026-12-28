namespace Lumos.Brain;

/// <summary>
/// Abstraction for generating text embeddings. Implementations must never make network calls
/// without explicit owner authorization (see GeminiEmbeddingProvider gate).
/// </summary>
public interface IEmbeddingProvider
{
    /// <summary>Embedding model identifier (e.g. "models/text-embedding-004").</summary>
    string ModelName { get; }
    /// <summary>Vector dimension count (e.g. 768).</summary>
    int Dimensions { get; }
    /// <summary>Whether this provider is currently available to generate embeddings.</summary>
    bool IsAvailable { get; }
    /// <summary>
    /// Generates a normalized embedding vector for <paramref name="text"/>.
    /// Returns null when unavailable or on failure — never throws on provider errors.
    /// </summary>
    Task<float[]?> GetEmbeddingAsync(string text, CancellationToken cancellationToken = default);
}
