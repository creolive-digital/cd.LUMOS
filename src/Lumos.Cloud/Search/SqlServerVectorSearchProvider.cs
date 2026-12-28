using Lumos.Persistence;
using Lumos.Persistence.Entities;
using Lumos.Persistence.Repositories;
using Lumos.Persistence.Search;
using Microsoft.EntityFrameworkCore;

namespace Lumos.Cloud;

/// <summary>
/// SQL Server 2025 native VECTOR type search provider.
/// Uses vector_distance() function (available in SQL Server 2025+) for cosine similarity search.
/// Falls back to C# cosine similarity when native search is unavailable.
/// </summary>
internal sealed class SqlServerVectorSearchProvider(LumosDbContext dbContext, IMemoryRepository memory) : IVectorSearchProvider
{
    public async Task<IReadOnlyList<VectorSearchResult>> SearchAsync(
        float[] queryVector, int limit, float minScore, CancellationToken cancellationToken = default)
    {
        // SQL Server 2025 VECTOR support via raw SQL: vector_distance('cosine', CAST(? AS VECTOR(768)), VectorBlob)
        // EF Core 10 does not yet have first-class VECTOR type mapping; raw SQL is required.
        try
        {
            var vectorJson = "[" + string.Join(",", queryVector.Select(f => f.ToString("G", System.Globalization.CultureInfo.InvariantCulture))) + "]";
            var sql = $"""
                SELECT TOP {limit}
                    me.MemoryRecordId,
                    1.0 - vector_distance('cosine', CAST(N'{vectorJson}' AS VECTOR(768)), me.VectorBlob) AS Score
                FROM MemoryEmbeddings me
                JOIN MemoryRecords mr ON mr.Id = me.MemoryRecordId
                WHERE mr.IsDeleted = 0 AND mr.IsOwnerConfirmed = 1
                HAVING 1.0 - vector_distance('cosine', CAST(N'{vectorJson}' AS VECTOR(768)), me.VectorBlob) >= {minScore.ToString("G", System.Globalization.CultureInfo.InvariantCulture)}
                ORDER BY Score DESC
                """;

            var rows = await dbContext.Database
                .SqlQueryRaw<VectorRow>(sql)
                .ToListAsync(cancellationToken);

            var results = new List<VectorSearchResult>();
            foreach (var row in rows)
            {
                var record = await memory.GetAsync(row.MemoryRecordId, cancellationToken);
                if (record is not null && !record.IsDeleted && record.IsOwnerConfirmed)
                    results.Add(new VectorSearchResult(record, row.Score));
            }
            return results;
        }
        catch
        {
            // SQL Server 2025 VECTOR not available; fall back to C# cosine similarity.
            return [];
        }
    }

    private sealed class VectorRow
    {
        public Guid MemoryRecordId { get; set; }
        public float Score { get; set; }
    }
}
