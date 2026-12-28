namespace Lumos.Brain;

/// <summary>
/// Deterministic synthetic embedding provider for automated tests only.
/// Never makes HTTP calls. Maps text hash to a reproducible unit vector.
/// </summary>
public sealed class SyntheticEmbeddingProvider : IEmbeddingProvider
{
    /// <inheritdoc />
    public string ModelName => "synthetic-test-only";
    /// <inheritdoc />
    public int Dimensions => 768;
    /// <inheritdoc />
    public bool IsAvailable => true;

    /// <inheritdoc />
    public Task<float[]?> GetEmbeddingAsync(string text, CancellationToken cancellationToken = default)
    {
        // Deterministic: hash text bytes into 768 floats, then normalize to unit vector.
        var vector = new float[Dimensions];
        var bytes = System.Text.Encoding.UTF8.GetBytes(text ?? string.Empty);
        for (var i = 0; i < Dimensions; i++)
        {
            // Simple LCG seeded from text hash and dimension index
            var seed = (uint)(HashCode.Combine(HashCode.Combine(bytes.Length, i), text?.Length ?? 0));
            for (var j = 0; j < bytes.Length; j++) seed = seed * 1664525u + (uint)bytes[j % bytes.Length] + 1013904223u;
            vector[i] = ((seed % 20001) - 10000) / 10000.0f;
        }
        // Normalize to unit vector
        var norm = MathF.Sqrt(vector.Sum(v => v * v));
        if (norm > 1e-10f) for (var i = 0; i < vector.Length; i++) vector[i] /= norm;
        return Task.FromResult<float[]?>(vector);
    }
}
