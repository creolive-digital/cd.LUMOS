using Lumos.Persistence.Repositories;

namespace Lumos.Persistence.Search;

/// <summary>
/// Hybrid memory search service. Combines keyword and vector similarity search.
/// For SQLite: loads embeddings into memory and computes cosine similarity in C#.
/// For SQL Server 2025: delegates to native VECTOR type via IVectorSearchProvider.
/// </summary>
public sealed class MemorySearchService(IMemoryRepository memory, IVectorSearchProvider? vectorProvider = null)
{
    /// <summary>
    /// Searches for memories relevant to <paramref name="query"/> using keyword search and optionally vector search.
    /// Only confirmed, non-deleted records are returned.
    /// </summary>
    public async Task<IReadOnlyList<MemorySearchResult>> SearchAsync(
        string query, float[]? queryVector, int limit, float minVectorScore = 0.65f,
        CancellationToken cancellationToken = default)
    {
        var results = new Dictionary<Guid, MemorySearchResult>();

        // Keyword search (always available)
        var keyword = await memory.SearchKeywordAsync(query, limit * 2, cancellationToken);
        foreach (var r in keyword)
            results[r.Id] = new MemorySearchResult(r, KeywordScore: 1.0f, VectorScore: 0f);

        // Vector search (when embedding provided)
        if (queryVector is { Length: > 0 })
        {
            IReadOnlyList<VectorSearchResult> vectorResults;
            if (vectorProvider is not null)
                vectorResults = await vectorProvider.SearchAsync(queryVector, limit * 2, minVectorScore, cancellationToken);
            else
                vectorResults = await ComputeCosineSimilarityAsync(queryVector, limit * 2, minVectorScore, cancellationToken);

            foreach (var vr in vectorResults)
            {
                if (results.TryGetValue(vr.MemoryRecord.Id, out var existing))
                    results[vr.MemoryRecord.Id] = existing with { VectorScore = vr.Score };
                else
                    results[vr.MemoryRecord.Id] = new MemorySearchResult(vr.MemoryRecord, KeywordScore: 0f, VectorScore: vr.Score);
            }
        }

        // Rank by combined score (keyword match gets full weight, vector score boosts)
        return results.Values
            .OrderByDescending(r => r.CombinedScore)
            .Take(limit)
            .ToList();
    }

    private async Task<IReadOnlyList<VectorSearchResult>> ComputeCosineSimilarityAsync(
        float[] queryVector, int limit, float minScore, CancellationToken cancellationToken)
    {
        var embeddings = await memory.GetAllEmbeddingsAsync(10000, cancellationToken);
        var results = new List<VectorSearchResult>();
        foreach (var emb in embeddings)
        {
            if (emb.MemoryRecord is null || emb.VectorBlob.Length == 0) continue;
            var candidate = VectorBlobToFloats(emb.VectorBlob);
            if (candidate.Length != queryVector.Length) continue;
            var score = CosineSimilarity(queryVector, candidate);
            if (score >= minScore && emb.MemoryRecord is not null)
                results.Add(new VectorSearchResult(emb.MemoryRecord, score));
        }
        return results.OrderByDescending(r => r.Score).Take(limit).ToList();
    }

    /// <summary>Serializes a float array to little-endian bytes.</summary>
    public static byte[] FloatsToVectorBlob(float[] vector)
    {
        var bytes = new byte[vector.Length * 4];
        Buffer.BlockCopy(vector, 0, bytes, 0, bytes.Length);
        return bytes;
    }

    /// <summary>Deserializes little-endian bytes to a float array.</summary>
    public static float[] VectorBlobToFloats(byte[] blob)
    {
        var floats = new float[blob.Length / 4];
        Buffer.BlockCopy(blob, 0, floats, 0, blob.Length);
        return floats;
    }

    /// <summary>Cosine similarity between two equal-length unit vectors.</summary>
    public static float CosineSimilarity(float[] a, float[] b)
    {
        if (a.Length != b.Length || a.Length == 0) return 0f;
        double dot = 0, normA = 0, normB = 0;
        for (var i = 0; i < a.Length; i++) { dot += a[i] * b[i]; normA += a[i] * a[i]; normB += b[i] * b[i]; }
        var denom = Math.Sqrt(normA) * Math.Sqrt(normB);
        return denom < 1e-10 ? 0f : (float)(dot / denom);
    }
}

/// <summary>A ranked memory search result with keyword and vector scores.</summary>
/// <param name="MemoryRecord">The matched memory record.</param>
/// <param name="KeywordScore">1.0 if keyword matched, 0 otherwise.</param>
/// <param name="VectorScore">Cosine similarity 0.0–1.0, 0 if no vector search was run.</param>
public sealed record MemorySearchResult(
    Lumos.Persistence.Entities.MemoryRecord MemoryRecord,
    float KeywordScore,
    float VectorScore)
{
    /// <summary>Combined relevance score: keyword match + 0.7× vector score.</summary>
    public float CombinedScore => KeywordScore + 0.7f * VectorScore;
}
