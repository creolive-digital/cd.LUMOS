using Lumos.Persistence.Entities;

namespace Lumos.Persistence.Search;

/// <summary>Vector similarity search result.</summary>
/// <param name="MemoryRecord">The matched memory record.</param>
/// <param name="Score">Cosine similarity 0.0–1.0 (1.0 = identical).</param>
public sealed record VectorSearchResult(MemoryRecord MemoryRecord, float Score);

/// <summary>Provider-specific vector similarity search strategy.</summary>
public interface IVectorSearchProvider
{
    /// <summary>Searches for the most similar memories to a query vector.</summary>
    Task<IReadOnlyList<VectorSearchResult>> SearchAsync(float[] queryVector, int limit, float minScore, CancellationToken cancellationToken = default);
}
