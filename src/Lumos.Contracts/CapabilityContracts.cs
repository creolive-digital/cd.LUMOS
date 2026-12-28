using System.Text.Json.Serialization;

namespace Lumos.Contracts;

/// <summary>Permission levels for Windows capabilities. L1 is least privileged; L4 is restricted.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<CapabilityPermissionLevel>))]
public enum CapabilityPermissionLevel
{
    /// <summary>Read-only operation with configured authorization. No sensitive data exposed.</summary>
    L1ReadOnly,
    /// <summary>Controlled action using owner-approved capability and resource allowlists.</summary>
    L2Controlled,
    /// <summary>Sensitive action requiring explicit, fresh owner approval before execution.</summary>
    L3Sensitive,
    /// <summary>Restricted action that cannot be enabled by model output or ordinary configuration.</summary>
    L4Restricted
}

/// <summary>Lifecycle status of a capability execution.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<CapabilityStatus>))]
public enum CapabilityStatus
{
    /// <summary>Request queued, not yet dispatched to the Agent.</summary>
    Queued,
    /// <summary>Request dispatched to Agent; awaiting acknowledgment.</summary>
    Dispatched,
    /// <summary>Agent acknowledged and is executing the capability.</summary>
    Running,
    /// <summary>Execution completed successfully.</summary>
    Succeeded,
    /// <summary>Execution failed with a reported error code.</summary>
    Failed,
    /// <summary>Request was cancelled before or during execution.</summary>
    Cancelled,
    /// <summary>Request expired before the Agent could complete it.</summary>
    Expired,
    /// <summary>Awaiting owner approval before execution is permitted.</summary>
    PendingApproval,
    /// <summary>Owner denied the approval request.</summary>
    Denied
}

/// <summary>Capability-layer error codes without sensitive details.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<CapabilityErrorCode>))]
public enum CapabilityErrorCode
{
    /// <summary>No error.</summary>
    None,
    /// <summary>Capability is not registered or not available on this device.</summary>
    CapabilityNotFound,
    /// <summary>Permission level requires owner approval that was not granted.</summary>
    ApprovalRequired,
    /// <summary>Owner denied the approval.</summary>
    ApprovalDenied,
    /// <summary>Approval has expired; a new request is required.</summary>
    ApprovalExpired,
    /// <summary>An existing approval was replayed or reused.</summary>
    ApprovalReplay,
    /// <summary>Request arguments failed validation.</summary>
    InvalidArguments,
    /// <summary>Target resource is outside an approved boundary.</summary>
    ResourceNotAllowed,
    /// <summary>The agent device was offline.</summary>
    AgentOffline,
    /// <summary>The capability execution exceeded its timeout.</summary>
    ExecutionTimeout,
    /// <summary>The capability is temporarily unavailable (e.g. hardware absent).</summary>
    HardwareUnavailable,
    /// <summary>An internal agent-side error occurred (details not disclosed).</summary>
    AgentError,
    /// <summary>Capability is disabled by policy.</summary>
    PolicyDisabled,
    /// <summary>The result payload exceeded allowed size limits.</summary>
    ResultTooLarge
}

/// <summary>Describes an available capability on a device. Safe for transmission to the owner.</summary>
/// <param name="CapabilityId">Stable, registry-unique capability identifier (e.g. "system.info").</param>
/// <param name="DisplayName">Human-readable name.</param>
/// <param name="Category">Grouping category (e.g. "System", "Applications", "Files", "Screen").</param>
/// <param name="PermissionLevel">Minimum required permission level.</param>
/// <param name="IsAvailable">Whether the capability is currently operable on this device.</param>
/// <param name="UnavailableReason">Why the capability is not available, if applicable.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CapabilityDescriptor(
    string CapabilityId,
    string DisplayName,
    string Category,
    CapabilityPermissionLevel PermissionLevel,
    bool IsAvailable,
    string? UnavailableReason = null);

/// <summary>Owner-issued request to execute a capability on a specific device.</summary>
/// <param name="RequestId">Unique nonempty correlation ID.</param>
/// <param name="ProtocolVersion">Supported wire version.</param>
/// <param name="TargetDeviceId">Configured destination identity.</param>
/// <param name="CapabilityId">Registry-validated capability identifier.</param>
/// <param name="Arguments">Validated, bounded key-value arguments. No executable content.</param>
/// <param name="ApprovalToken">Single-use approval token for L3 capabilities; null for L1/L2.</param>
/// <param name="CreatedAtUtc">UTC creation timestamp.</param>
/// <param name="ExpiresAtUtc">UTC deadline (at most 10 minutes after creation).</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CapabilityRequest(
    Guid RequestId,
    int ProtocolVersion,
    string TargetDeviceId,
    string CapabilityId,
    IReadOnlyDictionary<string, string> Arguments,
    string? ApprovalToken,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset ExpiresAtUtc);

/// <summary>Agent capability execution result. Reporting identity comes from authentication.</summary>
/// <param name="RequestId">Original correlation ID.</param>
/// <param name="ProtocolVersion">Supported wire version.</param>
/// <param name="Status">Succeeded or Failed.</param>
/// <param name="Payload">Bounded structured JSON result on success; null on failure.</param>
/// <param name="ErrorCode">None on success; allowlisted code on failure.</param>
/// <param name="CompletedAtUtc">UTC completion timestamp.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CapabilityResult(
    Guid RequestId,
    int ProtocolVersion,
    CapabilityStatus Status,
    string? Payload,
    CapabilityErrorCode ErrorCode,
    DateTimeOffset CompletedAtUtc);

/// <summary>Owner-visible capability execution snapshot.</summary>
/// <param name="Request">Original immutable request.</param>
/// <param name="Status">Current lifecycle state.</param>
/// <param name="Result">Terminal result, if available.</param>
public sealed record CapabilitySnapshot(
    CapabilityRequest Request,
    CapabilityStatus Status,
    CapabilityResult? Result);

/// <summary>Validation helpers for capability requests.</summary>
public static class CapabilityProtocol
{
    /// <summary>Maximum number of arguments per capability request.</summary>
    public const int MaxArguments = 32;
    /// <summary>Maximum length of a single argument key.</summary>
    public const int MaxArgumentKeyLength = 128;
    /// <summary>Maximum length of a single argument value.</summary>
    public const int MaxArgumentValueLength = 4096;
    /// <summary>Maximum allowed capability request lifetime.</summary>
    public static readonly TimeSpan MaxLifetime = TimeSpan.FromMinutes(10);

    /// <summary>Validates a capability request shape without executing it.</summary>
    public static CapabilityErrorCode Validate(CapabilityRequest? request, DateTimeOffset now)
    {
        if (request is null
            || request.RequestId == Guid.Empty
            || string.IsNullOrWhiteSpace(request.CapabilityId)
            || request.CapabilityId.Length > 128
            || !ProtocolRules.IsDeviceId(request.TargetDeviceId)
            || request.CreatedAtUtc == default
            || request.CreatedAtUtc.Offset != TimeSpan.Zero
            || request.ExpiresAtUtc.Offset != TimeSpan.Zero
            || request.ExpiresAtUtc <= request.CreatedAtUtc
            || request.ExpiresAtUtc - request.CreatedAtUtc > MaxLifetime
            || request.CreatedAtUtc > now.AddSeconds(10))
            return CapabilityErrorCode.InvalidArguments;

        if (request.Arguments is not null)
        {
            if (request.Arguments.Count > MaxArguments) return CapabilityErrorCode.InvalidArguments;
            foreach (var (key, value) in request.Arguments)
            {
                if (string.IsNullOrWhiteSpace(key) || key.Length > MaxArgumentKeyLength)
                    return CapabilityErrorCode.InvalidArguments;
                if (value is not null && value.Length > MaxArgumentValueLength)
                    return CapabilityErrorCode.InvalidArguments;
            }
        }

        return request.ExpiresAtUtc <= now ? CapabilityErrorCode.ApprovalExpired : CapabilityErrorCode.None;
    }
}
