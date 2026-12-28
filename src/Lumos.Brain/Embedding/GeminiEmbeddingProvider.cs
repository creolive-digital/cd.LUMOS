using System.Net.Http.Json;
using System.Text.Json.Serialization;

namespace Lumos.Brain;

/// <summary>
/// Gemini text-embedding-004 provider. Generates 768-dimensional normalized embeddings.
/// GATED: Only executes when autoEmbed=true in EmbeddingConfiguration AND owner has not disabled memory.
/// Never sends private data without explicit owner authorization.
/// Never called in automated tests (use SyntheticEmbeddingProvider instead).
/// </summary>
public sealed class GeminiEmbeddingProvider : IEmbeddingProvider, IDisposable
{
    private const string EmbedEndpoint = "https://generativelanguage.googleapis.com/v1beta/models/text-embedding-004:embedContent";

    private readonly HttpClient _http;
    private readonly SecretValue _apiKey;
    private readonly bool _autoEmbedEnabled;

    /// <summary>Constructs the provider. No network calls at construction time.</summary>
    public GeminiEmbeddingProvider(HttpClient http, SecretValue apiKey, bool autoEmbedEnabled)
    {
        _http = http ?? throw new ArgumentNullException(nameof(http));
        _apiKey = apiKey ?? throw new ArgumentNullException(nameof(apiKey));
        _autoEmbedEnabled = autoEmbedEnabled;
    }

    /// <inheritdoc />
    public string ModelName => "models/text-embedding-004";
    /// <inheritdoc />
    public int Dimensions => 768;
    /// <inheritdoc />
    public bool IsAvailable => _autoEmbedEnabled;

    /// <inheritdoc />
    public async Task<float[]?> GetEmbeddingAsync(string text, CancellationToken cancellationToken = default)
    {
        if (!_autoEmbedEnabled || string.IsNullOrWhiteSpace(text)) return null;
        try
        {
            var body = new { model = "models/text-embedding-004", content = new { parts = new[] { new { text } } } };
            using var request = new System.Net.Http.HttpRequestMessage(System.Net.Http.HttpMethod.Post, EmbedEndpoint)
            {
                Content = System.Net.Http.Json.JsonContent.Create(body)
            };
            _apiKey.Attach(request);
            using var response = await _http.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode) return null;
            var result = await response.Content.ReadFromJsonAsync<EmbedResponse>(cancellationToken: cancellationToken);
            var values = result?.Embedding?.Values;
            if (values is null || values.Length != Dimensions) return null;
            // Normalize to unit vector
            var norm = MathF.Sqrt(values.Sum(v => v * v));
            if (norm > 1e-10f) for (var i = 0; i < values.Length; i++) values[i] /= norm;
            return values;
        }
        catch { return null; }
    }

    /// <inheritdoc />
    public void Dispose() => _http.Dispose();

    private sealed class EmbedResponse
    {
        [JsonPropertyName("embedding")]
        public EmbedValues? Embedding { get; set; }
    }

    private sealed class EmbedValues
    {
        [JsonPropertyName("values")]
        public float[]? Values { get; set; }
    }
}
