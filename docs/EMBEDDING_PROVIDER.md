# Embedding provider

## IEmbeddingProvider interface

Defined in `Lumos.Brain`. All implementations must be thread-safe.

```csharp
public interface IEmbeddingProvider
{
    string ModelName { get; }
    int Dimensions { get; }
    bool IsAvailable { get; }
    Task<float[]?> GetEmbeddingAsync(string text, CancellationToken cancellationToken = default);
}
```

`GetEmbeddingAsync` returns null when the provider is unavailable or embedding is disabled. Callers must check for null before using the vector. The returned array is a unit-length float vector; callers should not normalize it again.

## SyntheticEmbeddingProvider

**Namespace**: `Lumos.Brain`  
**Purpose**: deterministic test-only embeddings; never makes HTTP calls.

`SyntheticEmbeddingProvider` generates a reproducible 768-dimensional unit vector from the text using a deterministic LCG seeded by the text's byte content and each dimension index. The resulting vector is normalized to unit length.

Properties:

| Property | Value |
|---|---|
| `ModelName` | `"synthetic-test-only"` |
| `Dimensions` | 768 |
| `IsAvailable` | always `true` |

Guarantees:
- **Deterministic**: identical text always produces the same vector in the same process and across runs.
- **Distinct**: different texts produce different vectors (by construction; hash collisions across the full 768-dimension space are astronomically unlikely).
- **Normalized**: the returned vector has magnitude approximately 1.0 (tolerance < 0.001).
- **No HTTP**: never touches the network; safe to use in any test without credentials.

This provider does not produce semantically meaningful embeddings. The cosine similarity between two semantically related texts is not predictable. Tests that check retrieval quality must use content that matches via keyword search, not semantic similarity.

## GeminiEmbeddingProvider

**Namespace**: `Lumos.Brain`  
**Purpose**: production embedding generation via Gemini `text-embedding-004`.

Calls the Gemini embedContent REST endpoint:

```
POST https://generativelanguage.googleapis.com/v1beta/{model}:embedContent
```

Request body:
```json
{
  "model": "models/text-embedding-004",
  "content": { "parts": [{ "text": "<input>" }] }
}
```

The API key is attached via `SecretValue.Attach(request)` which adds `x-goog-api-key` as an HTTP header. No credential value is ever written to logs or persisted.

The provider returns null and sets `IsAvailable = false` when `autoEmbedEnabled = false`. This is the **default state**. The owner must explicitly set `EmbeddingConfiguration.AutoEmbed = true` to enable real embedding generation.

| Property | Behavior |
|---|---|
| `ModelName` | From `EmbeddingConfiguration.Model` |
| `Dimensions` | 768 (Gemini text-embedding-004 output size) |
| `IsAvailable` | `true` only when `autoEmbedEnabled = true` |
| HTTP failure | Returns `null`; does not throw |

## EmbeddingConfiguration

Loaded alongside `MemoryConfiguration` from `LUMOS_MEMORY_CONFIG` env var or `config/memory.json`.

| Property | Type | Default | Meaning |
|---|---|---|---|
| `AutoEmbed` | `bool` | `false` | Master gate for real embedding generation |
| `Model` | `string` | `"models/text-embedding-004"` | Gemini model identifier |

When `AutoEmbed = false`, `GeminiEmbeddingProvider.IsAvailable` returns false and `GetEmbeddingAsync` returns null immediately without making any HTTP request. The DI container always registers `SyntheticEmbeddingProvider` as the `IEmbeddingProvider` singleton; `GeminiEmbeddingProvider` is used directly by Cloud when the auto-embed gate is open.

## Usage constraints

- Do not call `GetEmbeddingAsync` in a tight loop for large datasets without rate limiting. Each Gemini call counts against the owner's quota.
- Do not log or store the raw embedding vector as part of error messages; it is not sensitive but it is large.
- Never store API keys in memory records or persistent conversation history. The credential is loaded from the secret store at startup.
- `AutoEmbed = false` is the safe default. Enable it only after the owner explicitly opts in. Owner consent is required because real embedding generation involves Gemini API calls that may incur charges.
- In tests, use `SyntheticEmbeddingProvider` only. Never instantiate `GeminiEmbeddingProvider` in tests with a real key.
