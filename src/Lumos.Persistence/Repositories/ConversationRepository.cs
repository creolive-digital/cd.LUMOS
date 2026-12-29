using Lumos.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace Lumos.Persistence.Repositories;

/// <summary>EF Core implementation of conversation and message persistence.</summary>
public sealed class ConversationRepository(LumosDbContext db) : IConversationRepository
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<Conversation>> ListAsync(int offset = 0, int limit = 50, Guid? userId = null, CancellationToken cancellationToken = default)
    {
        var q = db.Conversations.AsQueryable();
        if (userId.HasValue) q = q.Where(c => c.UserId == userId);
        return await q.OrderByDescending(c => c.UpdatedAtUtc)
            .Skip(offset).Take(Math.Min(limit, 200))
            .ToListAsync(cancellationToken);
    }

    /// <inheritdoc />
    public async Task<Conversation?> GetAsync(Guid id, Guid? userId = null, CancellationToken cancellationToken = default)
    {
        var q = db.Conversations.Include(c => c.Messages.OrderBy(m => m.CreatedAtUtc)).AsQueryable();
        if (userId.HasValue) q = q.Where(c => c.UserId == userId);
        return await q.FirstOrDefaultAsync(c => c.Id == id, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<Conversation> CreateAsync(string title, Guid? userId = null, CancellationToken cancellationToken = default)
    {
        var now = DateTimeOffset.UtcNow;
        var conversation = new Conversation
        {
            Id = Guid.NewGuid(), Title = title,
            CreatedAtUtc = now, UpdatedAtUtc = now,
            UserId = userId
        };
        db.Conversations.Add(conversation);
        await db.SaveChangesAsync(cancellationToken);
        return conversation;
    }

    /// <inheritdoc />
    public async Task<bool> RenameAsync(Guid id, string title, Guid? userId = null, CancellationToken cancellationToken = default)
    {
        var c = userId.HasValue
            ? await db.Conversations.FirstOrDefaultAsync(x => x.Id == id && x.UserId == userId, cancellationToken)
            : await db.Conversations.FindAsync([id], cancellationToken);
        if (c is null) return false;
        c.Title = title;
        c.UpdatedAtUtc = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    /// <inheritdoc />
    public async Task<bool> DeleteAsync(Guid id, Guid? userId = null, CancellationToken cancellationToken = default)
    {
        var c = userId.HasValue
            ? await db.Conversations.FirstOrDefaultAsync(x => x.Id == id && x.UserId == userId, cancellationToken)
            : await db.Conversations.FindAsync([id], cancellationToken);
        if (c is null) return false;
        db.Conversations.Remove(c);
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    /// <inheritdoc />
    public async Task<bool> AddMessageAsync(Guid conversationId, string role, string content, bool isVisible = true, CancellationToken cancellationToken = default)
    {
        var c = await db.Conversations.FindAsync([conversationId], cancellationToken);
        if (c is null) return false;
        var now = DateTimeOffset.UtcNow;
        var message = new ConversationMessage
        {
            Id = Guid.NewGuid(), ConversationId = conversationId,
            Role = role, Content = content, IsVisible = isVisible, CreatedAtUtc = now
        };
        db.ConversationMessages.Add(message);
        c.MessageCount++;
        c.UpdatedAtUtc = now;
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ConversationMessage>> GetMessagesAsync(Guid conversationId, Guid? userId = null, int offset = 0, int limit = 100, CancellationToken cancellationToken = default)
    {
        // Verify ownership when userId is scoped.
        if (userId.HasValue)
        {
            var owns = await db.Conversations.AnyAsync(c => c.Id == conversationId && c.UserId == userId, cancellationToken);
            if (!owns) return [];
        }
        return await db.ConversationMessages
            .Where(m => m.ConversationId == conversationId)
            .OrderBy(m => m.CreatedAtUtc)
            .Skip(offset).Take(Math.Min(limit, 500))
            .ToListAsync(cancellationToken);
    }

    /// <inheritdoc />
    public async Task<int> CountAsync(Guid? userId = null, CancellationToken cancellationToken = default)
    {
        if (userId.HasValue)
            return await db.Conversations.CountAsync(c => c.UserId == userId, cancellationToken);
        return await db.Conversations.CountAsync(cancellationToken);
    }
}
