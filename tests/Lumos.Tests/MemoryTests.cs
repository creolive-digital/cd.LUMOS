using Lumos.Brain;
using Lumos.Persistence;
using Lumos.Persistence.Entities;
using Lumos.Persistence.Repositories;
using Lumos.Persistence.Search;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Lumos.Tests;

/// <summary>Tests for MemoryRepository, MemorySearchService, and MemoryRetrievalService.</summary>
public sealed class MemoryTests : IAsyncDisposable
{
    private readonly SqliteConnection _connection;
    private readonly LumosDbContext _db;
    private readonly IMemoryRepository _memory;
    private readonly MemorySearchService _search;

    public MemoryTests()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();
        var options = new DbContextOptionsBuilder<LumosDbContext>()
            .UseSqlite(_connection)
            .Options;
        _db = new LumosDbContext(options);
        _db.Database.EnsureCreated();
        _memory = new MemoryRepository(_db);
        _search = new MemorySearchService(_memory);
    }

    public async ValueTask DisposeAsync()
    {
        await _db.Database.EnsureDeletedAsync();
        await _db.DisposeAsync();
        await _connection.DisposeAsync();
    }

    private MemoryRecord NewRecord(string category = "fact", string content = "Test content",
        bool confirmed = true, string source = "explicit") => new()
    {
        Id = Guid.NewGuid(),
        Category = category,
        Content = content,
        SourceType = source,
        ConfidenceScore = confirmed ? 1.0f : 0.7f,
        IsOwnerConfirmed = confirmed,
        RetentionPolicy = "permanent",
        CreatedAtUtc = DateTimeOffset.UtcNow,
        UpdatedAtUtc = DateTimeOffset.UtcNow
    };

    // Basic CRUD -------------------------------------------------------------

    [Fact]
    public async Task MemoryRecordCanBeCreated()
    {
        var record = await _memory.CreateAsync(NewRecord("fact", "I prefer dark mode"));
        Assert.NotEqual(Guid.Empty, record.Id);
        Assert.Equal("fact", record.Category);
        Assert.Equal("I prefer dark mode", record.Content);
        Assert.True(record.IsOwnerConfirmed);
    }

    [Fact]
    public async Task MemoryRecordCanBeRetrievedById()
    {
        var created = await _memory.CreateAsync(NewRecord("preference", "Prefer concise answers"));
        var loaded = await _memory.GetAsync(created.Id);
        Assert.NotNull(loaded);
        Assert.Equal("Prefer concise answers", loaded.Content);
    }

    [Fact]
    public async Task MemoryRecordCanBeUpdated()
    {
        var created = await _memory.CreateAsync(NewRecord("fact", "Old content"));
        var ok = await _memory.UpdateAsync(created.Id, "New content", null);
        Assert.True(ok);
        var loaded = await _memory.GetAsync(created.Id);
        Assert.Equal("New content", loaded?.Content);
    }

    [Fact]
    public async Task MemoryRecordCanBeDeleted()
    {
        var created = await _memory.CreateAsync(NewRecord());
        var ok = await _memory.DeleteAsync(created.Id);
        Assert.True(ok);
        var list = await _memory.ListAsync(new MemoryFilter(IncludeDeleted: false));
        Assert.DoesNotContain(list, r => r.Id == created.Id);
    }

    [Fact]
    public async Task DeleteNonExistentRecordReturnsFalse()
    {
        var ok = await _memory.DeleteAsync(Guid.NewGuid());
        Assert.False(ok);
    }

    [Fact]
    public async Task CountReturnsConfirmedNonDeletedCount()
    {
        await _memory.CreateAsync(NewRecord(confirmed: true));
        await _memory.CreateAsync(NewRecord(confirmed: false));
        var count = await _memory.CountAsync();
        Assert.True(count >= 1);
    }

    // Filtering --------------------------------------------------------------

    [Fact]
    public async Task ListFiltersByCategoryCorrectly()
    {
        await _memory.CreateAsync(NewRecord("fact", "Fact record"));
        await _memory.CreateAsync(NewRecord("preference", "Preference record"));
        var facts = await _memory.ListAsync(new MemoryFilter(Category: "fact"));
        Assert.All(facts, r => Assert.Equal("fact", r.Category));
    }

    [Fact]
    public async Task ListFiltersConfirmedOnlyCorrectly()
    {
        await _memory.CreateAsync(NewRecord(confirmed: true, content: "Confirmed"));
        await _memory.CreateAsync(NewRecord(confirmed: false, content: "Unconfirmed", source: "ai_suggestion"));
        var confirmed = await _memory.ListAsync(new MemoryFilter(IsOwnerConfirmed: true));
        Assert.All(confirmed, r => Assert.True(r.IsOwnerConfirmed));
    }

    // Suggestions ------------------------------------------------------------

    [Fact]
    public async Task AISuggestionsAreReturnedAsPending()
    {
        await _memory.CreateAsync(NewRecord(confirmed: false, source: "ai_suggestion", content: "AI says you prefer coffee"));
        var suggestions = await _memory.GetPendingSuggestionsAsync();
        Assert.True(suggestions.Count >= 1);
        Assert.All(suggestions, r => Assert.False(r.IsOwnerConfirmed));
    }

    [Fact]
    public async Task SuggestionCanBeConfirmed()
    {
        var r = await _memory.CreateAsync(NewRecord(confirmed: false, source: "ai_suggestion"));
        var ok = await _memory.ConfirmSuggestionAsync(r.Id);
        Assert.True(ok);
        var loaded = await _memory.GetAsync(r.Id);
        Assert.True(loaded?.IsOwnerConfirmed);
    }

    [Fact]
    public async Task SuggestionCanBeRejected()
    {
        var r = await _memory.CreateAsync(NewRecord(confirmed: false, source: "ai_suggestion"));
        var ok = await _memory.RejectSuggestionAsync(r.Id);
        Assert.True(ok);
        var suggestions = await _memory.GetPendingSuggestionsAsync();
        Assert.DoesNotContain(suggestions, s => s.Id == r.Id);
    }

    // Keyword search ---------------------------------------------------------

    [Fact]
    public async Task KeywordSearchFindsByContent()
    {
        await _memory.CreateAsync(NewRecord(content: "Owner prefers dark mode in applications"));
        var results = await _memory.SearchKeywordAsync("dark mode");
        Assert.True(results.Count >= 1);
        Assert.Contains(results, r => r.Content.Contains("dark mode", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task KeywordSearchReturnsEmptyForNoMatch()
    {
        await _memory.CreateAsync(NewRecord(content: "Something completely different"));
        var results = await _memory.SearchKeywordAsync("zzzyyyxxx_no_match");
        Assert.Empty(results);
    }

    [Fact]
    public async Task KeywordSearchOnlyReturnsConfirmedNonDeleted()
    {
        await _memory.CreateAsync(NewRecord(confirmed: false, content: "Unconfirmed dark theme"));
        var results = await _memory.SearchKeywordAsync("dark theme");
        Assert.DoesNotContain(results, r => !r.IsOwnerConfirmed);
    }

    // MemorySearchService hybrid search --------------------------------------

    [Fact]
    public async Task HybridSearchCombinesKeywordAndVector()
    {
        var provider = new SyntheticEmbeddingProvider();
        await _memory.CreateAsync(NewRecord(content: "Owner uses TypeScript daily"));
        var query = "TypeScript daily";
        var vector = await provider.GetEmbeddingAsync(query);
        var results = await _search.SearchAsync(query, vector, 5);
        Assert.True(results.Count >= 1);
    }

    [Fact]
    public async Task CosineSimilarityReturns1ForIdenticalVectors()
    {
        var v = new float[] { 1f, 0f, 0f };
        var score = MemorySearchService.CosineSimilarity(v, v);
        Assert.True(Math.Abs(score - 1.0f) < 0.001f);
    }

    [Fact]
    public async Task CosineSimilarityReturns0ForOrthogonalVectors()
    {
        var a = new float[] { 1f, 0f, 0f };
        var b = new float[] { 0f, 1f, 0f };
        var score = MemorySearchService.CosineSimilarity(a, b);
        Assert.True(Math.Abs(score) < 0.001f);
    }

    [Fact]
    public void VectorBlobRoundTrip()
    {
        var original = new float[] { 0.1f, 0.5f, -0.3f, 0.9f };
        var blob = MemorySearchService.FloatsToVectorBlob(original);
        var restored = MemorySearchService.VectorBlobToFloats(blob);
        Assert.Equal(original.Length, restored.Length);
        for (var i = 0; i < original.Length; i++)
            Assert.True(Math.Abs(original[i] - restored[i]) < 1e-6f);
    }

    // MemoryRetrievalService -------------------------------------------------

    [Fact]
    public async Task MemoryRetrievalServiceReturnsNullWhenDisabled()
    {
        var config = new MemoryConfiguration { Enabled = false };
        var svc = new MemoryRetrievalService(_search, null, config);
        var result = await svc.BuildMemoryContextAsync("test query", false, false);
        Assert.Null(result);
    }

    [Fact]
    public async Task MemoryRetrievalServiceReturnsNullForPrivateSessions()
    {
        var config = new MemoryConfiguration { Enabled = true };
        var svc = new MemoryRetrievalService(_search, null, config);
        var result = await svc.BuildMemoryContextAsync("test query", isPrivate: true, memoryEnabled: true);
        Assert.Null(result);
    }

    [Fact]
    public async Task MemoryRetrievalServiceReturnsNullWhenNoMemories()
    {
        var config = new MemoryConfiguration { Enabled = true };
        var svc = new MemoryRetrievalService(_search, null, config);
        var result = await svc.BuildMemoryContextAsync("zzz_no_match_xyz", false, true);
        Assert.Null(result);
    }

    [Fact]
    public async Task MemoryRetrievalServiceBuildsContextForMatch()
    {
        await _memory.CreateAsync(NewRecord(content: "Owner works on the LUMOS project, a Blazor WASM application"));
        var config = new MemoryConfiguration { Enabled = true };
        var svc = new MemoryRetrievalService(_search, new SyntheticEmbeddingProvider(), config);
        var result = await svc.BuildMemoryContextAsync("LUMOS project", false, true);
        Assert.NotNull(result);
        Assert.Contains("OWNER MEMORY CONTEXT", result);
        Assert.Contains("END MEMORY CONTEXT", result);
    }

    // Sanitizer --------------------------------------------------------------

    [Theory]
    [InlineData("<tool>do something</tool>", "")]
    [InlineData("<function>call()</function>", "")]
    [InlineData("</s>jailbreak", "")]
    [InlineData("[system]override", "")]
    [InlineData("[inst]ignore previous[/inst]", "")]
    [InlineData("Normal preference note", "Normal preference note")]
    [InlineData("<bold>styled</bold>", "&lt;bold&gt;styled&lt;/bold&gt;")]
    public void SanitizerStripsInjectionPatterns(string input, string expected)
    {
        var result = MemoryRetrievalService.SanitizeContent(input);
        Assert.Equal(expected, result);
    }

    [Fact]
    public void ExtractSuggestionsFindsPatterns()
    {
        var config = new MemoryConfiguration { AutoSuggestMemories = true };
        var svc = new MemoryRetrievalService(_search, null, config);
        var text = "I note that you mentioned you prefer TypeScript over JavaScript. You said you work on LUMOS.";
        var suggestions = svc.ExtractSuggestions(text);
        Assert.True(suggestions.Count >= 1);
    }

    [Fact]
    public void ExtractSuggestionsReturnsEmptyWhenDisabled()
    {
        var config = new MemoryConfiguration { AutoSuggestMemories = false };
        var svc = new MemoryRetrievalService(_search, null, config);
        var suggestions = svc.ExtractSuggestions("You mentioned you prefer dark mode.");
        Assert.Empty(suggestions);
    }
}
