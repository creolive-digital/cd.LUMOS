using Lumos.Contracts;
using Lumos.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace Lumos.Persistence.Repositories;

/// <inheritdoc />
public sealed class CapabilityExecutionRepository(LumosDbContext db) : ICapabilityExecutionRepository
{
    /// <inheritdoc/>
    public async Task<CapabilityExecution?> GetAsync(Guid id, CancellationToken cancellationToken = default)
        => await db.CapabilityExecutions.FirstOrDefaultAsync(e => e.Id == id, cancellationToken);

    /// <inheritdoc/>
    public async Task<IReadOnlyList<CapabilityExecution>> ListRecentAsync(string? capabilityId = null, string? deviceId = null, int limit = 50, CancellationToken cancellationToken = default)
    {
        var query = db.CapabilityExecutions.AsQueryable();
        if (!string.IsNullOrWhiteSpace(capabilityId)) query = query.Where(e => e.CapabilityId == capabilityId);
        if (!string.IsNullOrWhiteSpace(deviceId)) query = query.Where(e => e.TargetDeviceId == deviceId);
        return await query.OrderByDescending(e => e.RequestedAtUtc).Take(Math.Clamp(limit, 1, 500)).ToListAsync(cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<CapabilityExecution> CreateAsync(CapabilityExecution execution, CancellationToken cancellationToken = default)
    {
        if (execution.Id == Guid.Empty) execution.Id = Guid.NewGuid();
        execution.RequestedAtUtc = DateTimeOffset.UtcNow;
        db.CapabilityExecutions.Add(execution);
        await db.SaveChangesAsync(cancellationToken);
        return execution;
    }

    /// <inheritdoc/>
    public async Task UpdateStatusAsync(Guid id, CapabilityStatus status, string? payload, CapabilityErrorCode errorCode, CancellationToken cancellationToken = default)
    {
        var execution = await db.CapabilityExecutions.FirstOrDefaultAsync(e => e.Id == id, cancellationToken);
        if (execution is null) return;
        execution.Status = status;
        execution.ResultPayload = payload;
        execution.ErrorCode = errorCode;
        if (status is CapabilityStatus.Succeeded or CapabilityStatus.Failed or CapabilityStatus.Cancelled or CapabilityStatus.Expired)
        {
            execution.CompletedAtUtc = DateTimeOffset.UtcNow;
            execution.ElapsedMs = (long)(execution.CompletedAtUtc.Value - execution.RequestedAtUtc).TotalMilliseconds;
        }
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <inheritdoc/>
    public async Task AppendAuditEventAsync(Guid executionId, string eventName, string actorType, string capabilityId, string deviceId, string? detail, CancellationToken cancellationToken = default)
    {
        db.ExecutionAuditLogs.Add(new ExecutionAuditLog
        {
            Id = Guid.NewGuid(),
            CapabilityExecutionId = executionId,
            Event = eventName,
            ActorType = actorType,
            CapabilityId = capabilityId,
            TargetDeviceId = deviceId,
            SafeDetail = detail is not null && detail.Length > 500 ? detail[..500] : detail,
            Timestamp = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync(cancellationToken);
    }
}
