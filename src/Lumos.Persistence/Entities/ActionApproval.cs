using Lumos.Contracts;

namespace Lumos.Persistence.Entities;

/// <summary>Owner approval record for an L3 capability request. Single-use; bound to exact operation.</summary>
public sealed class ActionApproval
{
    /// <summary>Primary key.</summary>
    public Guid Id { get; set; }

    /// <summary>Secure hash of the single-use approval token (never the raw token). Null while pending.</summary>
    public string? TokenHash { get; set; }

    /// <summary>Capability identifier this approval is bound to.</summary>
    public string CapabilityId { get; set; } = string.Empty;

    /// <summary>Target device identity this approval is bound to.</summary>
    public string TargetDeviceId { get; set; } = string.Empty;

    /// <summary>JSON hash of the exact validated arguments (prevents substitution).</summary>
    public string ArgumentsHash { get; set; } = string.Empty;

    /// <summary>Exact resource path/identifier within the capability (e.g. workspace path, app ID).</summary>
    public string ResourceIdentifier { get; set; } = string.Empty;

    /// <summary>Requested operation name (e.g. "launch", "read", "capture").</summary>
    public string OperationName { get; set; } = string.Empty;

    /// <summary>Owner-visible description of what will happen (shown before approval).</summary>
    public string Description { get; set; } = string.Empty;

    /// <summary>Approval status.</summary>
    public ApprovalStatus Status { get; set; }

    /// <summary>UTC time the approval was requested.</summary>
    public DateTimeOffset RequestedAtUtc { get; set; }

    /// <summary>UTC time the approval expires (before it is granted or denied).</summary>
    public DateTimeOffset ExpiresAtUtc { get; set; }

    /// <summary>UTC time the owner approved or denied (null while pending).</summary>
    public DateTimeOffset? DecidedAtUtc { get; set; }

    /// <summary>UTC time this approval was consumed by an execution (null if not yet used).</summary>
    public DateTimeOffset? ConsumedAtUtc { get; set; }

    /// <summary>Whether this approval has been consumed (single-use enforcement).</summary>
    public bool IsConsumed { get; set; }

    /// <summary>Capability execution ID that consumed this approval.</summary>
    public Guid? ConsumedByExecutionId { get; set; }

    /// <summary>
    /// SHA-256 hash of the browser session ID that requested this approval.
    /// Null means legacy/unauthenticated binding — rejected in production consume validation.
    /// Set at request creation; prevents cross-session token use.
    /// </summary>
    public string? RequesterSessionIdHash { get; set; }

    /// <summary>Unique request correlation ID supplied by the browser for idempotency detection.</summary>
    public string? RequestCorrelationId { get; set; }
}

/// <summary>Lifecycle status of an owner approval request.</summary>
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<ApprovalStatus>))]
public enum ApprovalStatus
{
    /// <summary>Awaiting owner decision.</summary>
    Pending,
    /// <summary>Owner approved; not yet consumed.</summary>
    Approved,
    /// <summary>Owner denied the request.</summary>
    Denied,
    /// <summary>Approval expired without a decision.</summary>
    Expired,
    /// <summary>Approval was consumed by one execution.</summary>
    Consumed
}
