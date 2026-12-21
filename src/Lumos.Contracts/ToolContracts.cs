using System.Text.Json.Serialization;

namespace Lumos.Contracts;

/// <summary>Explicit Gemini function allowlist; names never represent executable commands.</summary>
public static class ToolNames
{
    /// <summary>Cloud-only connected-device discovery.</summary>
    public const string ListConnectedDevices = "list_connected_devices";
    /// <summary>Alias mapped explicitly to existing system.ping.</summary>
    public const string SystemPing = "system_ping";
    /// <summary>Sanitized Agent-local CLI availability, no authentication details.</summary>
    public const string CodexStatus = "codex_status";
    /// <summary>Approved workspace identifiers/names only.</summary>
    public const string ListWorkspaces = "list_workspaces";
    /// <summary>Creates an awaiting-approval proposal; cannot launch a process.</summary>
    public const string CodexReview = "codex_review";
    /// <summary>Reads owned authoritative task metadata without output content.</summary>
    public const string CodexTaskStatus = "codex_task_status";
}

/// <summary>Only the reviewed read-only risk tier is supported.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<ToolRisk>))]
public enum ToolRisk
{
    /// <summary>No destructive or state-changing PC action.</summary>
    ReadOnly,
    /// <summary>Proposal creation only; execution requires separate exact Owner approval.</summary>
    ProposalOnly
}
/// <summary>Location of the actual implementation.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<ToolExecutionLocation>))]
public enum ToolExecutionLocation
{
    /// <summary>Cloud memory-only operation.</summary>
    Cloud,
    /// <summary>Existing authenticated Agent transport.</summary>
    Agent
}
/// <summary>Closed typed outputs; never arbitrary tool JSON.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<ToolOutputContract>))]
public enum ToolOutputContract
{
    /// <summary>Minimal device IDs and connectivity.</summary>
    ConnectedDevices,
    /// <summary>Verified task correlation and pong.</summary>
    PingReceipt,
    /// <summary>Minimal Codex capability/workspace/task metadata only.</summary>
    CodexMetadata
}
/// <summary>Authoritative state independent of model prose.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<ToolExecutionStatus>))]
public enum ToolExecutionStatus
{
    /// <summary>Started; no success claim.</summary>
    Executing,
    /// <summary>Validated actual result obtained.</summary>
    Completed,
    /// <summary>Known failure.</summary>
    Failed,
    /// <summary>Application policy prevented execution.</summary>
    Rejected,
    /// <summary>Registered target is disconnected.</summary>
    Offline,
    /// <summary>Cancelled before reservation.</summary>
    Cancelled,
    /// <summary>Deadline/expiry without verified success.</summary>
    TimedOut,
    /// <summary>Dispatch may have occurred, completion unknown.</summary>
    Uncertain,
    /// <summary>A proposal exists; no process is authorized or launched.</summary>
    AwaitingApproval
}
/// <summary>Safe allowlisted result codes with no raw errors.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<ToolResultCode>))]
public enum ToolResultCode
{
    /// <summary>No terminal result.</summary>
    None,
    /// <summary>Registry snapshot obtained.</summary>
    DevicesListed,
    /// <summary>Correlated successful pong verified.</summary>
    PongVerified,
    /// <summary>Name not allowlisted.</summary>
    UnknownTool,
    /// <summary>Arguments violate schema.</summary>
    InvalidArguments,
    /// <summary>Owner permission missing.</summary>
    Unauthorized,
    /// <summary>Target not in configured identity mapping.</summary>
    UnsupportedDevice,
    /// <summary>No authenticated target connection.</summary>
    AgentOffline,
    /// <summary>Verified task failure.</summary>
    TaskFailed,
    /// <summary>Task expired.</summary>
    TaskExpired,
    /// <summary>Cancelled before dispatch.</summary>
    CancelledBeforeDispatch,
    /// <summary>Cancelled after possible dispatch.</summary>
    CancelledAfterDispatch,
    /// <summary>Deadline before dispatch.</summary>
    TimedOutBeforeDispatch,
    /// <summary>Deadline after possible dispatch.</summary>
    TimedOutAfterDispatch,
    /// <summary>Unknown delivery/completion.</summary>
    DeliveryUncertain,
    /// <summary>Executor violated output contract.</summary>
    InvalidToolResult,
    /// <summary>Execution budget exceeded.</summary>
    TooManyCalls,
    /// <summary>No model continuation round remains.</summary>
    ModelRoundLimit,
    /// <summary>Parallel batch refused before execution.</summary>
    ParallelCallsUnsupported,
    /// <summary>Opaque call ID reused with different arguments.</summary>
    DuplicateConflict,
    /// <summary>Audit retention unavailable.</summary>
    AuditUnavailable,
    /// <summary>Sanitized installation/capability observation, not execution.</summary>
    CodexStatusObserved,
    /// <summary>Approved IDs/names observed, not filesystem contents.</summary>
    WorkspacesListed,
    /// <summary>Proposal awaits a separate Owner action; no execution success.</summary>
    CodexProposalCreated,
    /// <summary>Actual owned task metadata read, no output/source disclosure.</summary>
    CodexTaskObserved,
    /// <summary>Codex metadata/queue/request unavailable.</summary>
    CodexUnavailable
}

/// <summary>Typed JSON Schema string constraint.</summary>
/// <param name="MinLength">Minimum characters.</param>
/// <param name="MaxLength">Maximum characters.</param>
/// <param name="Pattern">Reviewed identifier regex, never executable code.</param>
public sealed record ToolArgumentSchema(int MinLength, int MaxLength, string Pattern)
{
    /// <summary>Only string properties are supported.</summary>
    public string Type => "string";
}
/// <summary>Closed JSON argument object.</summary>
/// <param name="Properties">Reviewed named constraints, copied by registry.</param>
/// <param name="Required">Required property names.</param>
public sealed record ToolInputSchema(IReadOnlyDictionary<string, ToolArgumentSchema> Properties, IReadOnlyList<string> Required)
{
    /// <summary>Root object schema.</summary>
    public string Type => "object";
    /// <summary>Extra fields are always forbidden.</summary>
    public bool AdditionalProperties => false;
}
/// <summary>Trusted registration metadata, never supplied by the model/HTTP client.</summary>
/// <param name="Name">Unique allowlisted name.</param>
/// <param name="Description">Bounded nonsecret explanation.</param>
/// <param name="InputSchema">Closed argument schema.</param>
/// <param name="OutputContract">Reviewed output type.</param>
/// <param name="RequiredRole">Owner only.</param>
/// <param name="Risk">Read-only observation or proposal creation only; never executable approval.</param>
/// <param name="TimeoutMilliseconds">Bounded execution budget.</param>
/// <param name="Location">Cloud or existing Agent.</param>
/// <param name="Allowlisted">Explicit membership, required true.</param>
public sealed record ToolDefinition(string Name, string Description, ToolInputSchema InputSchema,
    ToolOutputContract OutputContract, string RequiredRole, ToolRisk Risk, int TimeoutMilliseconds,
    ToolExecutionLocation Location, bool Allowlisted);

/// <summary>Server-derived caller; never accepted in request JSON.</summary>
/// <param name="OwnerId">Validated identity.</param>
/// <param name="IsAuthenticatedOwner">Server-verified Owner privilege.</param>
public sealed record ConversationCaller(string OwnerId, bool IsAuthenticatedOwner);
/// <summary>Trusted logical-request authorization/deadline boundary.</summary>
/// <param name="OwnerId">Authenticated identity.</param>
/// <param name="IsAuthenticatedOwner">Server-verified privilege.</param>
/// <param name="ConversationId">Store-authorized session.</param>
/// <param name="OperationId">Logical message ID.</param>
/// <param name="ExpiresAtUtc">Absolute UTC operation deadline.</param>
public sealed record ToolExecutionContext(string OwnerId, bool IsAuthenticatedOwner, Guid ConversationId,
    Guid OperationId, DateTimeOffset ExpiresAtUtc)
{
    /// <summary>Separate trusted opt-in to Codex proposal/metadata declarations, never approval.</summary>
    public bool AllowCodexTools { get; init; }
}
/// <summary>Validated typed arguments.</summary>
/// <param name="TargetDeviceId">Target for ping, null for discovery.</param>
public sealed record ToolArguments(string? TargetDeviceId = null)
{
    /// <summary>Validated approved workspace ID, never a filesystem path.</summary>
    public string? WorkspaceId { get; init; }
    /// <summary>Bounded review proposal text; cannot authorize or become CLI arguments.</summary>
    public string? ReviewInstruction { get; init; }
    /// <summary>Owned task identifier for status only.</summary>
    public Guid? CodexTaskId { get; init; }
    /// <summary>Never formats proposed review text.</summary>
    public override string ToString() => "[TYPED TOOL ARGUMENTS]";
}
/// <summary>Application invocation without raw model JSON/signatures.</summary>
/// <param name="InvocationId">Server evidence/deduplication ID.</param>
/// <param name="Name">Known function.</param>
/// <param name="Arguments">Validated input.</param>
public sealed record ToolInvocation(Guid InvocationId, string Name, ToolArguments Arguments);
/// <summary>Minimal live device snapshot.</summary>
/// <param name="DeviceId">Configured authenticated identity.</param>
/// <param name="Connected">Current connection flag.</param>
public sealed record ConnectedDevice(string DeviceId, bool Connected);
/// <summary>Actual verified Agent result.</summary>
/// <param name="TaskId">Correlated Cloud task.</param>
/// <param name="TargetDeviceId">Assigned target.</param>
/// <param name="Output">Fixed pong after verification.</param>
public sealed record PingReceipt(Guid TaskId, string TargetDeviceId, string Output);
/// <summary>Sanitized authoritative evidence, no raw model/credential/protocol metadata.</summary>
/// <param name="OperationId">Logical message ID.</param>
/// <param name="InvocationId">Server invocation ID.</param>
/// <param name="ToolName">Known name or null.</param>
/// <param name="TargetDeviceId">Validated target or null.</param>
/// <param name="TaskId">Reserved task correlation or null.</param>
/// <param name="Status">Actual safe state.</param>
/// <param name="Code">Safe result/reason.</param>
/// <param name="ElapsedMilliseconds">Measured latency.</param>
public sealed record ToolExecutionMetadata(Guid OperationId, Guid InvocationId, string? ToolName,
    string? TargetDeviceId, Guid? TaskId, ToolExecutionStatus Status, ToolResultCode Code, long ElapsedMilliseconds);
/// <summary>Closed typed result; only one successful output type may be populated.</summary>
/// <param name="Metadata">Authoritative evidence.</param>
/// <param name="Devices">Minimal discovery output, otherwise null.</param>
/// <param name="Ping">Verified pong output, otherwise null.</param>
public sealed record ToolExecutionResult(ToolExecutionMetadata Metadata,
    IReadOnlyList<ConnectedDevice>? Devices = null, PingReceipt? Ping = null)
{
    /// <summary>Minimal reviewed metadata only; no instructions, paths, raw output or source.</summary>
    public CodexToolMetadata? Codex { get; init; }
}

/// <summary>Closed model-visible Codex result, with no code/output/approval secret.</summary>
/// <param name="Availability">Sanitized CLI status only.</param>
/// <param name="Workspaces">Approved ID/display names only.</param>
/// <param name="Task">Owned task state/correlation only; no approved request or result content.</param>
public sealed record CodexToolMetadata(CodexAvailability? Availability = null,
    IReadOnlyList<CodexWorkspaceInfo>? Workspaces = null, CodexTaskSummary? Task = null);
