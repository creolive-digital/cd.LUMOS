using Lumos.Brain;

namespace Lumos.Tests;

/// <summary>Tests for SyntheticEmbeddingProvider; Gemini provider requires real API key (never tested here).</summary>
public sealed class EmbeddingProviderTests
{
    [Fact]
    public async Task SyntheticProviderIsAlwaysAvailable()
    {
        var provider = new SyntheticEmbeddingProvider();
        Assert.True(provider.IsAvailable);
    }

    [Fact]
    public void SyntheticProviderHas768Dimensions()
    {
        var provider = new SyntheticEmbeddingProvider();
        Assert.Equal(768, provider.Dimensions);
    }

    [Fact]
    public void SyntheticProviderModelNameIsTestOnly()
    {
        var provider = new SyntheticEmbeddingProvider();
        Assert.Contains("synthetic", provider.ModelName, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task SyntheticProviderReturns768DimVector()
    {
        var provider = new SyntheticEmbeddingProvider();
        var vector = await provider.GetEmbeddingAsync("hello world");
        Assert.NotNull(vector);
        Assert.Equal(768, vector.Length);
    }

    [Fact]
    public async Task SyntheticProviderVectorIsNormalized()
    {
        var provider = new SyntheticEmbeddingProvider();
        var vector = await provider.GetEmbeddingAsync("test normalization");
        Assert.NotNull(vector);
        var norm = MathF.Sqrt(vector.Sum(v => v * v));
        Assert.True(Math.Abs(norm - 1.0f) < 0.001f, $"Expected unit norm, got {norm}");
    }

    [Fact]
    public async Task SyntheticProviderIsDeterministic()
    {
        var provider = new SyntheticEmbeddingProvider();
        var v1 = await provider.GetEmbeddingAsync("deterministic test");
        var v2 = await provider.GetEmbeddingAsync("deterministic test");
        Assert.NotNull(v1); Assert.NotNull(v2);
        Assert.Equal(v1, v2);
    }

    [Fact]
    public async Task SyntheticProviderDifferentTextsDifferentVectors()
    {
        var provider = new SyntheticEmbeddingProvider();
        var v1 = await provider.GetEmbeddingAsync("hello");
        var v2 = await provider.GetEmbeddingAsync("world");
        Assert.NotNull(v1); Assert.NotNull(v2);
        // Different texts should produce different vectors
        Assert.False(v1.SequenceEqual(v2), "Different inputs should not produce identical vectors.");
    }

    [Fact]
    public async Task SyntheticProviderHandlesEmptyString()
    {
        var provider = new SyntheticEmbeddingProvider();
        var vector = await provider.GetEmbeddingAsync(string.Empty);
        Assert.NotNull(vector);
        Assert.Equal(768, vector.Length);
    }

    [Fact]
    public async Task SyntheticProviderHandlesNullText()
    {
        var provider = new SyntheticEmbeddingProvider();
        var vector = await provider.GetEmbeddingAsync(null!);
        Assert.NotNull(vector);
        Assert.Equal(768, vector.Length);
    }

    [Fact]
    public void GeminiEmbeddingProviderIsUnavailableWhenAutoEmbedDisabled()
    {
        var config = new EmbeddingConfiguration { AutoEmbed = false };
        using var http = new HttpClient();
        using var secret = new Lumos.Brain.SecretValue("fake-key-1234567890");
        using var provider = new GeminiEmbeddingProvider(http, secret, autoEmbedEnabled: false);
        Assert.False(provider.IsAvailable);
    }

    [Fact]
    public async Task GeminiEmbeddingProviderReturnsNullWhenNotEnabled()
    {
        using var http = new HttpClient();
        using var secret = new Lumos.Brain.SecretValue("fake-key-1234567890");
        using var provider = new GeminiEmbeddingProvider(http, secret, autoEmbedEnabled: false);
        var vector = await provider.GetEmbeddingAsync("test");
        Assert.Null(vector);
    }

    [Fact]
    public void EmbeddingConfigurationDefaultsAutoEmbedFalse()
    {
        var config = new EmbeddingConfiguration();
        Assert.False(config.AutoEmbed);
    }

    [Fact]
    public void EmbeddingConfigurationDefaultModel()
    {
        var config = new EmbeddingConfiguration();
        Assert.Equal("models/text-embedding-004", config.Model);
    }
}
