using Lumos.Persistence.Entities;

namespace Lumos.Persistence.Repositories;

/// <summary>Conversation and message persistence abstraction.</summary>
public interface IConversationRepository
{
    /// <summary>Returns paginated conversation list ordered by UpdatedAtUtc descending. Pass userId to scope to one user; null returns all (admin/legacy).</summary>
    Task<IReadOnlyList<Conversation>> ListAsync(int offset = 0, int limit = 50, Guid? userId = null, CancellationToken cancellationToken = default);
    /// <summary>Returns a conversation by ID, checking userId ownership when non-null. Returns null if not found or not owned by userId.</summary>
    Task<Conversation?> GetAsync(Guid id, Guid? userId = null, CancellationToken cancellationToken = default);
    /// <summary>Creates a new conversation scoped to userId (null for legacy/admin).</summary>
    Task<Conversation> CreateAsync(string title, Guid? userId = null, CancellationToken cancellationToken = default);
    /// <summary>Renames a conversation title, checking userId ownership when non-null. Returns false if not found or not owned.</summary>
    Task<bool> RenameAsync(Guid id, string title, Guid? userId = null, CancellationToken cancellationToken = default);
    /// <summary>Deletes a conversation, checking userId ownership when non-null. Returns false if not found or not owned.</summary>
    Task<bool> DeleteAsync(Guid id, Guid? userId = null, CancellationToken cancellationToken = default);
    /// <summary>Appends a message to a conversation. Returns false if conversation not found.</summary>
    Task<bool> AddMessageAsync(Guid conversationId, string role, string content, bool isVisible = true, CancellationToken cancellationToken = default);
    /// <summary>Returns paginated messages for a conversation ordered by CreatedAtUtc ascending.</summary>
    Task<IReadOnlyList<ConversationMessage>> GetMessagesAsync(Guid conversationId, Guid? userId = null, int offset = 0, int limit = 100, CancellationToken cancellationToken = default);
    /// <summary>Returns conversation count, scoped to userId when non-null.</summary>
    Task<int> CountAsync(Guid? userId = null, CancellationToken cancellationToken = default);
}
