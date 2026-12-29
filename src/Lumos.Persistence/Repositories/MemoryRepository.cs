using Lumos.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace Lumos.Persistence.Repositories;

/// <summary>EF Core implementation of memory record persistence.</summary>
public sealed class MemoryRepository(LumosDbContext db) : IMemoryRepository
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<MemoryRecord>> ListAsync(MemoryFilter filter, CancellationToken cancellationToken = default)
    {
        var query = db.MemoryRecords.AsQueryable();
        if (!filter.IncludeDeleted) query = query.Where(r => !r.IsDeleted);
        if (filter.Category is not null) query = query.Where(r => r.Category == filter.Category);
        if (filter.IsOwnerConfirmed.HasValue) query = query.Where(r => r.IsOwnerConfirmed == filter.IsOwnerConfirmed.Value);
        if (filter.UserId.HasValue) query = query.Where(r => r.UserId == filter.UserId);
        return await query.OrderByDescending(r => r.UpdatedAtUtc)
            .Skip(filter.Offset).Take(Math.Min(filter.Limit, 500))
            .ToListAsync(cancellationToken);
    }

    /// <inheritdoc />
    public async Task<MemoryRecord?> GetAsync(Guid id, CancellationToken cancellationToken = default)
        => await db.MemoryRecords
            .Include(r => r.Embedding)
            .FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

    /// <inheritdoc />
    public async Task<MemoryRecord> CreateAsync(MemoryRecord record, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(record);
        var now = DateTimeOffset.UtcNow;
        if (record.Id == Guid.Empty) record.Id = Guid.NewGuid();
        record.CreatedAtUtc = now;
        record.UpdatedAtUtc = now;
        db.MemoryRecords.Add(record);
        db.MemoryAuditLogs.Add(new MemoryAuditLog
        {
            Id = Guid.NewGuid(), MemoryRecordId = record.Id,
            Action = "created",
            ActorType = record.SourceType == "ai_suggestion" ? "system" : "owner",
            Timestamp = now
        });
        await db.SaveChangesAsync(cancellationToken);
        return record;
    }

    /// <inheritdoc />
    public async Task<bool> UpdateAsync(Guid id, string? content, string? category, CancellationToken cancellationToken = default)
    {
        var r = await db.MemoryRecords.FindAsync([id], cancellationToken);
        if (r is null || r.IsDeleted) return false;
        var now = DateTimeOffset.UtcNow;
        if (content is not null) r.Content = content;
        if (category is not null) r.Category = category;
        r.UpdatedAtUtc = now;
        db.MemoryAuditLogs.Add(new MemoryAuditLog { Id = Guid.NewGuid(), MemoryRecordId = id, Action = "updated", ActorType = "owner", Timestamp = now });
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    /// <inheritdoc />
    public async Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var r = await db.MemoryRecords.Include(x => x.Embedding).FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (r is null) return false;
        // Hard delete: remove embedding first (cascade may handle this, but explicit for safety)
        if (r.Embedding is not null) db.MemoryEmbeddings.Remove(r.Embedding);
        var now = DateTimeOffset.UtcNow;
        db.MemoryAuditLogs.Add(new MemoryAuditLog { Id = Guid.NewGuid(), MemoryRecordId = id, Action = "deleted", ActorType = "owner", Timestamp = now });
        db.MemoryRecords.Remove(r);
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<MemoryRecord>> SearchKeywordAsync(string query, int limit = 10, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(query)) return [];
        var lower = query.ToLowerInvariant();
        return await db.MemoryRecords
            .Where(r => !r.IsDeleted && r.IsOwnerConfirmed && EF.Functions.Like(r.Content.ToLower(), $"%{lower}%"))
            .OrderByDescending(r => r.UpdatedAtUtc)
            .Take(Math.Min(limit, 100))
            .ToListAsync(cancellationToken);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<MemoryRecord>> GetPendingSuggestionsAsync(CancellationToken cancellationToken = default)
        => await db.MemoryRecords
            .Where(r => !r.IsOwnerConfirmed && !r.IsDeleted)
            .OrderByDescending(r => r.CreatedAtUtc)
            .Take(100)
            .ToListAsync(cancellationToken);

    /// <inheritdoc />
    public async Task<bool> ConfirmSuggestionAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var r = await db.MemoryRecords.FindAsync([id], cancellationToken);
        if (r is null || r.IsOwnerConfirmed || r.IsDeleted) return false;
        var now = DateTimeOffset.UtcNow;
        r.IsOwnerConfirmed = true;
        r.UpdatedAtUtc = now;
        db.MemoryAuditLogs.Add(new MemoryAuditLog { Id = Guid.NewGuid(), MemoryRecordId = id, Action = "confirmed", ActorType = "owner", Timestamp = now });
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    /// <inheritdoc />
    public async Task<bool> RejectSuggestionAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var r = await db.MemoryRecords.FindAsync([id], cancellationToken);
        if (r is null || r.IsDeleted) return false;
        var now = DateTimeOffset.UtcNow;
        r.IsDeleted = true;
        r.DeletedAtUtc = now;
        r.UpdatedAtUtc = now;
        db.MemoryAuditLogs.Add(new MemoryAuditLog { Id = Guid.NewGuid(), MemoryRecordId = id, Action = "rejected", ActorType = "owner", Timestamp = now });
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    /// <inheritdoc />
    public async Task SaveEmbeddingAsync(Guid memoryRecordId, string modelName, int dimensions, byte[] vectorBlob, CancellationToken cancellationToken = default)
    {
        var existing = await db.MemoryEmbeddings.FirstOrDefaultAsync(e => e.MemoryRecordId == memoryRecordId, cancellationToken);
        var now = DateTimeOffset.UtcNow;
        if (existing is null)
        {
            db.MemoryEmbeddings.Add(new MemoryEmbedding
            {
                Id = Guid.NewGuid(), MemoryRecordId = memoryRecordId,
                ModelName = modelName, Dimensions = dimensions, VectorBlob = vectorBlob, CreatedAtUtc = now
            });
        }
        else
        {
            existing.ModelName = modelName;
            existing.Dimensions = dimensions;
            existing.VectorBlob = vectorBlob;
            existing.CreatedAtUtc = now;
        }
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<MemoryEmbedding>> GetAllEmbeddingsAsync(int limit, CancellationToken cancellationToken = default)
        => await db.MemoryEmbeddings
            .Include(e => e.MemoryRecord)
            .Where(e => e.MemoryRecord != null && !e.MemoryRecord.IsDeleted && e.MemoryRecord.IsOwnerConfirmed)
            .Take(Math.Min(limit, 100000))
            .ToListAsync(cancellationToken);

    /// <inheritdoc />
    public async Task<int> CountAsync(Guid? userId = null, CancellationToken cancellationToken = default)
    {
        if (userId.HasValue)
            return await db.MemoryRecords.CountAsync(r => !r.IsDeleted && r.IsOwnerConfirmed && r.UserId == userId, cancellationToken);
        return await db.MemoryRecords.CountAsync(r => !r.IsDeleted && r.IsOwnerConfirmed, cancellationToken);
    }
}
