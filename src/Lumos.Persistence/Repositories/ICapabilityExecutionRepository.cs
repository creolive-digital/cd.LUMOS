using Lumos.Contracts;
using Lumos.Persistence.Entities;

namespace Lumos.Persistence.Repositories;

/// <summary>Persistent storage for capability execution records and audit logs.</summary>
public interface ICapabilityExecutionRepository
{
    /// <summary>Returns the execution record by primary key, or null if not found.</summary>
    Task<CapabilityExecution?> GetAsync(Guid id, CancellationToken cancellationToken = default);
    /// <summary>Returns recent execution records, optionally filtered by capability ID and/or device ID, newest first.</summary>
    Task<IReadOnlyList<CapabilityExecution>> ListRecentAsync(string? capabilityId = null, string? deviceId = null, int limit = 50, CancellationToken cancellationToken = default);
    /// <summary>Persists a new capability execution record.</summary>
    Task<CapabilityExecution> CreateAsync(CapabilityExecution execution, CancellationToken cancellationToken = default);
    /// <summary>Updates the status, result payload, and error code of an execution record.</summary>
    Task UpdateStatusAsync(Guid id, CapabilityStatus status, string? payload, CapabilityErrorCode errorCode, CancellationToken cancellationToken = default);
    /// <summary>Appends a lifecycle audit event to the bounded audit log for the given execution.</summary>
    Task AppendAuditEventAsync(Guid executionId, string eventName, string actorType, string capabilityId, string deviceId, string? detail, CancellationToken cancellationToken = default);
}
