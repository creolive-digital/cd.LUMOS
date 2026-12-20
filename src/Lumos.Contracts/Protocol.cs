using System.Text.Json.Serialization;

namespace Lumos.Contracts;

/// <summary>Versioned, non-executable tool and message identifiers.</summary>
public static class Protocol
{
    /// <summary>Only supported wire protocol version.</summary>
    public const int Version = 1;
    /// <summary>Only supported tool; returns the fixed string pong.</summary>
    public const string Ping = "system.ping";
}

/// <summary>Cloud task lifecycle; terminal states cannot be changed.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<TaskStatus>))]
public enum TaskStatus
{
    /// <summary>Reserved and dispatched; receipt has not been acknowledged.</summary>
    Dispatched,
    /// <summary>The assigned device acknowledged receipt.</summary>
    Running,
    /// <summary>The assigned device returned pong.</summary>
    Succeeded,
    /// <summary>Validation or dispatch failed safely.</summary>
    Failed,
    /// <summary>The nonterminal task exceeded its expiry.</summary>
    Expired
}

/// <summary>Allowlisted errors without sensitive free-form details.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<ProtocolErrorCode>))]
public enum ProtocolErrorCode
{
    /// <summary>No error.</summary>
    None,
    /// <summary>Malformed fields or timestamps.</summary>
    InvalidRequest,
    /// <summary>Unsupported protocol version.</summary>
    UnsupportedProtocol,
    /// <summary>Tool is not system.ping.</summary>
    UnsupportedTool,
    /// <summary>Task expired.</summary>
    Expired,
    /// <summary>Task identifier was already reserved.</summary>
    DuplicateTask,
    /// <summary>No current authenticated device connection.</summary>
    AgentOffline,
    /// <summary>Connection or task belongs to a different identity.</summary>
    Forbidden,
    /// <summary>Task is unknown to this Cloud process.</summary>
    UnknownTask,
    /// <summary>Transition or result contradicts current state.</summary>
    InvalidState,
    /// <summary>Bounded in-memory state is full.</summary>
    CapacityExceeded,
    /// <summary>Transport dispatch did not complete normally.</summary>
    DispatchUnavailable
}

/// <summary>Typed request with no executable arguments.</summary>
/// <param name="TaskId">Unique nonempty correlation ID.</param>
/// <param name="ProtocolVersion">Supported wire version.</param>
/// <param name="TargetDeviceId">Configured destination identity.</param>
/// <param name="Tool">Allowlisted tool identifier.</param>
/// <param name="CreatedAtUtc">UTC creation timestamp.</param>
/// <param name="ExpiresAtUtc">UTC deadline, at most five minutes after creation.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record TaskRequest(Guid TaskId, int ProtocolVersion, string TargetDeviceId,
    string Tool, DateTimeOffset CreatedAtUtc, DateTimeOffset ExpiresAtUtc);

/// <summary>Safe terminal report; reporting identity comes from authentication.</summary>
/// <param name="TaskId">Original correlation ID.</param>
/// <param name="ProtocolVersion">Supported wire version.</param>
/// <param name="Status">Succeeded or Failed.</param>
/// <param name="Output">Pong on success; otherwise null.</param>
/// <param name="ErrorCode">None on success; otherwise an allowlisted code.</param>
/// <param name="CompletedAtUtc">UTC completion time.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record TaskResult(Guid TaskId, int ProtocolVersion, TaskStatus Status,
    string? Output, ProtocolErrorCode ErrorCode, DateTimeOffset CompletedAtUtc);

/// <summary>Owner-visible task state.</summary>
/// <param name="Request">Original immutable request.</param>
/// <param name="Status">Current lifecycle state.</param>
/// <param name="Result">Terminal report, if available.</param>
public sealed record TaskSnapshot(TaskRequest Request, TaskStatus Status, TaskResult? Result);

/// <summary>Safe connected-device metadata; transport IDs and credentials are excluded.</summary>
/// <param name="DeviceId">Server-validated device identity.</param>
/// <param name="ProtocolVersion">Supported wire version.</param>
/// <param name="ConnectedAtUtc">UTC registration time.</param>
public sealed record AgentConnectionInfo(string DeviceId, int ProtocolVersion, DateTimeOffset ConnectedAtUtc);

/// <summary>Safe application HTTP error.</summary>
/// <param name="Code">Allowlisted code without exception details.</param>
public sealed record ProtocolError(ProtocolErrorCode Code);

/// <summary>Pure, shared validation at both trust boundaries.</summary>
public static class ProtocolRules
{
    /// <summary>Checks bounded ASCII device identifiers without normalization.</summary>
    /// <param name="deviceId">Untrusted candidate.</param>
    /// <returns>True only for 1–64 ASCII letters, digits, dot, underscore or hyphen.</returns>
    public static bool IsDeviceId(string? deviceId) => deviceId is { Length: > 0 and <= 64 }
        && deviceId.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-');

    /// <summary>Validates request shape, protocol, allowlist and UTC expiry without side effects.</summary>
    /// <param name="request">Untrusted request, possibly null.</param>
    /// <param name="now">Trusted current UTC time.</param>
    /// <returns>None or a safe validation code; never executes input.</returns>
    public static ProtocolErrorCode Validate(TaskRequest? request, DateTimeOffset now)
    {
        if (request is null || request.TaskId == Guid.Empty || !IsDeviceId(request.TargetDeviceId)
            || request.CreatedAtUtc == default || request.CreatedAtUtc.Offset != TimeSpan.Zero
            || request.ExpiresAtUtc.Offset != TimeSpan.Zero || request.ExpiresAtUtc <= request.CreatedAtUtc
            || request.ExpiresAtUtc - request.CreatedAtUtc > TimeSpan.FromMinutes(5)
            || request.CreatedAtUtc > now.AddSeconds(5))
            return ProtocolErrorCode.InvalidRequest;
        if (request.ProtocolVersion != Protocol.Version) return ProtocolErrorCode.UnsupportedProtocol;
        if (request.Tool != Protocol.Ping) return ProtocolErrorCode.UnsupportedTool;
        return request.ExpiresAtUtc <= now ? ProtocolErrorCode.Expired : ProtocolErrorCode.None;
    }
}
