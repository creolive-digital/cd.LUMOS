using Lumos.Persistence;
using Lumos.Persistence.Entities;
using Lumos.Persistence.Repositories;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Lumos.Tests;

/// <summary>Tests for LumosDbContext, entities, and repositories using SQLite in-memory.</summary>
public sealed class PersistenceTests : IAsyncDisposable
{
    private readonly SqliteConnection _connection;
    private readonly LumosDbContext _db;
    private readonly IOwnerProfileRepository _profiles;
    private readonly IConversationRepository _conversations;

    public PersistenceTests()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();
        var options = new DbContextOptionsBuilder<LumosDbContext>()
            .UseSqlite(_connection)
            .Options;
        _db = new LumosDbContext(options);
        _db.Database.EnsureCreated();
        _profiles = new OwnerProfileRepository(_db);
        _conversations = new ConversationRepository(_db);
    }

    public async ValueTask DisposeAsync()
    {
        await _db.Database.EnsureDeletedAsync();
        await _db.DisposeAsync();
        await _connection.DisposeAsync();
    }

    // OwnerProfile -----------------------------------------------------------

    [Fact]
    public async Task OwnerProfileNotFoundByDefault()
    {
        var profile = await _profiles.GetAsync();
        Assert.Null(profile);
    }

    [Fact]
    public async Task OwnerProfileCanBeCreated()
    {
        var now = DateTimeOffset.UtcNow;
        var profile = new OwnerProfile
        {
            Id = Guid.NewGuid(),
            DisplayName = "Test Owner",
            PreferredLanguage = "en",
            ResponseStyle = "conversational",
            MemoryEnabled = true,
            ConversationRetentionDays = 365,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };
        var saved = await _profiles.UpsertAsync(profile);
        Assert.Equal("Test Owner", saved.DisplayName);
        Assert.Equal("en", saved.PreferredLanguage);
    }

    [Fact]
    public async Task OwnerProfileCanBeUpdated()
    {
        var now = DateTimeOffset.UtcNow;
        var id = Guid.NewGuid();
        await _profiles.UpsertAsync(new OwnerProfile
        {
            Id = id, DisplayName = "Before", PreferredLanguage = "en",
            ResponseStyle = "conversational", CreatedAtUtc = now, UpdatedAtUtc = now
        });
        await _profiles.UpsertAsync(new OwnerProfile
        {
            Id = id, DisplayName = "After", PreferredLanguage = "si",
            ResponseStyle = "formal", CreatedAtUtc = now, UpdatedAtUtc = now.AddMinutes(1)
        });
        var loaded = await _profiles.GetAsync();
        Assert.Equal("After", loaded?.DisplayName);
        Assert.Equal("si", loaded?.PreferredLanguage);
    }

    // Conversations ----------------------------------------------------------

    [Fact]
    public async Task ConversationCanBeCreated()
    {
        var conv = await _conversations.CreateAsync("Test conversation");
        Assert.NotEqual(Guid.Empty, conv.Id);
        Assert.Equal("Test conversation", conv.Title);
        Assert.Equal(0, conv.MessageCount);
    }

    [Fact]
    public async Task ConversationListIsOrdered()
    {
        await _conversations.CreateAsync("Alpha");
        await Task.Delay(5); // ensure distinct timestamps
        await _conversations.CreateAsync("Beta");
        var list = await _conversations.ListAsync(limit: 10);
        Assert.True(list.Count >= 2);
        Assert.True(list[0].UpdatedAtUtc >= list[1].UpdatedAtUtc);
    }

    [Fact]
    public async Task ConversationCanBeRenamed()
    {
        var conv = await _conversations.CreateAsync("Original");
        var ok = await _conversations.RenameAsync(conv.Id, "Renamed");
        Assert.True(ok);
        var loaded = await _conversations.GetAsync(conv.Id);
        Assert.Equal("Renamed", loaded?.Title);
    }

    [Fact]
    public async Task ConversationNotFoundRenameReturnsFalse()
    {
        var ok = await _conversations.RenameAsync(Guid.NewGuid(), "Nope");
        Assert.False(ok);
    }

    [Fact]
    public async Task ConversationCanBeDeleted()
    {
        var conv = await _conversations.CreateAsync("To delete");
        var ok = await _conversations.DeleteAsync(conv.Id);
        Assert.True(ok);
        var loaded = await _conversations.GetAsync(conv.Id);
        Assert.Null(loaded);
    }

    [Fact]
    public async Task MessagesCanBeAdded()
    {
        var conv = await _conversations.CreateAsync("With messages");
        await _conversations.AddMessageAsync(conv.Id, "user", "Hello");
        await _conversations.AddMessageAsync(conv.Id, "assistant", "Hi there");
        var messages = await _conversations.GetMessagesAsync(conv.Id);
        Assert.Equal(2, messages.Count);
        Assert.Equal("user", messages[0].Role);
        Assert.Equal("assistant", messages[1].Role);
    }

    [Fact]
    public async Task MessageCountIsIncrementedOnAdd()
    {
        var conv = await _conversations.CreateAsync("Count test");
        await _conversations.AddMessageAsync(conv.Id, "user", "One");
        await _conversations.AddMessageAsync(conv.Id, "assistant", "Two");
        var loaded = await _conversations.GetAsync(conv.Id);
        Assert.Equal(2, loaded?.MessageCount);
    }

    [Fact]
    public async Task ConversationCountReturnsCorrectValue()
    {
        var before = await _conversations.CountAsync();
        await _conversations.CreateAsync("C1");
        await _conversations.CreateAsync("C2");
        var after = await _conversations.CountAsync();
        Assert.Equal(before + 2, after);
    }
}
