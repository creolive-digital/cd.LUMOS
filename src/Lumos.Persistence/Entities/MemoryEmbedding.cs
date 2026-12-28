namespace Lumos.Persistence.Entities;

/// <summary>Vector embedding for a memory record. Used for semantic similarity search.</summary>
public sealed class MemoryEmbedding
{
    /// <summary>Stable embedding GUID.</summary>
    public Guid Id { get; set; }
    /// <summary>FK → MemoryRecord (cascade delete).</summary>
    public Guid MemoryRecordId { get; set; }
    /// <summary>Embedding model identifier (e.g. "models/text-embedding-004").</summary>
    public string ModelName { get; set; } = string.Empty;
    /// <summary>Vector dimension count (e.g. 768).</summary>
    public int Dimensions { get; set; }
    /// <summary>Little-endian float32 vector serialized to bytes.</summary>
    public byte[] VectorBlob { get; set; } = [];
    /// <summary>UTC creation timestamp.</summary>
    public DateTimeOffset CreatedAtUtc { get; set; }
    /// <summary>Navigation to parent memory record.</summary>
    public MemoryRecord? MemoryRecord { get; set; }
}
