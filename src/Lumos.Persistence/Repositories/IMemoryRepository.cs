using Lumos.Persistence.Entities;

namespace Lumos.Persistence.Repositories;

/// <summary>Filter options for memory list queries.</summary>
public sealed record MemoryFilter(
    string? Category = null,
    bool? IsOwnerConfirmed = null,
    bool IncludeDeleted = false,
    int Offset = 0,
    int Limit = 50,
    Guid? UserId = null);

/// <summary>Memory record persistence abstraction.</summary>
public interface IMemoryRepository
{
    /// <summary>Returns filtered memory records.</summary>
    Task<IReadOnlyList<MemoryRecord>> ListAsync(MemoryFilter filter, CancellationToken cancellationToken = default);
    /// <summary>Returns a memory record by ID, or null if not found.</summary>
    Task<MemoryRecord?> GetAsync(Guid id, CancellationToken cancellationToken = default);
    /// <summary>Creates an explicit (confirmed) or suggested (unconfirmed) memory record.</summary>
    Task<MemoryRecord> CreateAsync(MemoryRecord record, CancellationToken cancellationToken = default);
    /// <summary>Updates content and/or category. Returns false if not found.</summary>
    Task<bool> UpdateAsync(Guid id, string? content, string? category, CancellationToken cancellationToken = default);
    /// <summary>Hard-deletes a memory record and its embedding in one transaction. Appends audit log entry.</summary>
    Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default);
    /// <summary>Keyword search across content (LIKE %q%); returns confirmed, non-deleted records only.</summary>
    Task<IReadOnlyList<MemoryRecord>> SearchKeywordAsync(string query, int limit = 10, CancellationToken cancellationToken = default);
    /// <summary>Returns pending AI suggestions (IsOwnerConfirmed=false, not deleted).</summary>
    Task<IReadOnlyList<MemoryRecord>> GetPendingSuggestionsAsync(CancellationToken cancellationToken = default);
    /// <summary>Confirms an AI suggestion (sets IsOwnerConfirmed=true). Returns false if not found.</summary>
    Task<bool> ConfirmSuggestionAsync(Guid id, CancellationToken cancellationToken = default);
    /// <summary>Rejects an AI suggestion (soft delete). Returns false if not found.</summary>
    Task<bool> RejectSuggestionAsync(Guid id, CancellationToken cancellationToken = default);
    /// <summary>Saves an embedding for a memory record. Replaces existing embedding if present.</summary>
    Task SaveEmbeddingAsync(Guid memoryRecordId, string modelName, int dimensions, byte[] vectorBlob, CancellationToken cancellationToken = default);
    /// <summary>Returns all embeddings for vector similarity search (bounded by maxMemoryRecords).</summary>
    Task<IReadOnlyList<MemoryEmbedding>> GetAllEmbeddingsAsync(int limit, CancellationToken cancellationToken = default);
    /// <summary>Returns total confirmed non-deleted record count, scoped to userId when non-null.</summary>
    Task<int> CountAsync(Guid? userId = null, CancellationToken cancellationToken = default);
}
