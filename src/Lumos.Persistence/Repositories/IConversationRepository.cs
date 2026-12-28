using Lumos.Persistence.Entities;

namespace Lumos.Persistence.Repositories;

/// <summary>Conversation and message persistence abstraction.</summary>
public interface IConversationRepository
{
    /// <summary>Returns paginated conversation list ordered by UpdatedAtUtc descending.</summary>
    Task<IReadOnlyList<Conversation>> ListAsync(int offset = 0, int limit = 50, CancellationToken cancellationToken = default);
    /// <summary>Returns a conversation by ID with its messages, or null if not found.</summary>
    Task<Conversation?> GetAsync(Guid id, CancellationToken cancellationToken = default);
    /// <summary>Creates a new conversation and persists it.</summary>
    Task<Conversation> CreateAsync(string title, CancellationToken cancellationToken = default);
    /// <summary>Renames a conversation title. Returns false if not found.</summary>
    Task<bool> RenameAsync(Guid id, string title, CancellationToken cancellationToken = default);
    /// <summary>Deletes a conversation and all its messages (cascade). Returns false if not found.</summary>
    Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default);
    /// <summary>Appends a message to a conversation. Returns false if conversation not found.</summary>
    Task<bool> AddMessageAsync(Guid conversationId, string role, string content, bool isVisible = true, CancellationToken cancellationToken = default);
    /// <summary>Returns paginated messages for a conversation ordered by CreatedAtUtc ascending.</summary>
    Task<IReadOnlyList<ConversationMessage>> GetMessagesAsync(Guid conversationId, int offset = 0, int limit = 100, CancellationToken cancellationToken = default);
    /// <summary>Returns total conversation count.</summary>
    Task<int> CountAsync(CancellationToken cancellationToken = default);
}
