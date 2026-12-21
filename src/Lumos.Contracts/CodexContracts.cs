using System.Text.Json.Serialization;

namespace Lumos.Contracts;

/// <summary>Separate additive protocol; existing ping version and DTOs remain unchanged.</summary>
public static class CodexProtocol
{
    /// <summary>Typed Codex metadata/review protocol version.</summary>
    public const int Version = 1;
}

/// <summary>Only permitted development operation.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<CodexExecutionKind>))]
public enum CodexExecutionKind
{
    /// <summary>Read-only review, subject to separate owner approval and isolation gate.</summary>
    ReadOnlyReview
}

/// <summary>Application-owned volatile lifecycle; model prose cannot change it.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<CodexTaskState>))]
public enum CodexTaskState
{
    /// <summary>Proposal is being validated.</summary>
    Proposed,
    /// <summary>No process may launch until exact owner approval.</summary>
    AwaitingApproval,
    /// <summary>Owner approval consumed; request immutable.</summary>
    Approved,
    /// <summary>Accepted into the bounded Agent queue.</summary>
    Queued,
    /// <summary>Agent reports actual runtime start.</summary>
    Running,
    /// <summary>Exit and bounded structured result verified.</summary>
    Succeeded,
    /// <summary>Definite safe failure.</summary>
    Failed,
    /// <summary>Owner explicitly rejected proposal.</summary>
    Rejected,
    /// <summary>Cancellation confirmed before execution or owned termination.</summary>
    Cancelled,
    /// <summary>Deadline expired with definite nonexecution/confirmed termination.</summary>
    TimedOut,
    /// <summary>Execution or complete termination cannot be established.</summary>
    Uncertain
}

/// <summary>Allowlisted diagnostics with no prompts, credentials or raw CLI errors.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<CodexErrorCode>))]
public enum CodexErrorCode
{
    /// <summary>No error.</summary>
    None,
    /// <summary>Explicit local executable/configuration absent.</summary>
    NotConfigured,
    /// <summary>Installation probe unavailable.</summary>
    Unavailable,
    /// <summary>Version/help contract not supported.</summary>
    UnsupportedVersion,
    /// <summary>Executable path/hash/identity invalid.</summary>
    InvalidExecutable,
    /// <summary>Workspace not approved, synthetic, canonical or safe.</summary>
    InvalidWorkspace,
    /// <summary>Confidentiality, containment and effective policy not independently verified.</summary>
    IsolationUnverified,
    /// <summary>Configuration sources/extensions/instructions unreviewed.</summary>
    ConfigurationUnreviewed,
    /// <summary>Malformed typed request.</summary>
    InvalidRequest,
    /// <summary>Caller/device/ownership not authorized.</summary>
    Forbidden,
    /// <summary>Unknown or foreign task.</summary>
    NotFound,
    /// <summary>Proposal or task expired.</summary>
    Expired,
    /// <summary>Single-use decision already consumed.</summary>
    AlreadyDecided,
    /// <summary>Bounded task/queue capacity reached.</summary>
    CapacityExceeded,
    /// <summary>Assigned Agent is not currently connected.</summary>
    AgentOffline,
    /// <summary>Delivery may have occurred; never replay automatically.</summary>
    DispatchUncertain,
    /// <summary>Unrelated or contradictory state report.</summary>
    InvalidTransition,
    /// <summary>Trusted process could not start.</summary>
    ProcessStartFailed,
    /// <summary>Owned process returned nonzero exit.</summary>
    NonzeroExit,
    /// <summary>Structured completion invalid or missing.</summary>
    MalformedOutput,
    /// <summary>Stream/event/result resource limit exceeded.</summary>
    OutputLimitExceeded,
    /// <summary>Cancellation requested/confirmed as described by state.</summary>
    Cancelled,
    /// <summary>Task execution deadline reached.</summary>
    TimedOut,
    /// <summary>Entire owned process tree termination not confirmed.</summary>
    TerminationUncertain,
    /// <summary>Owner declined proposal.</summary>
    Rejected,
    /// <summary>No successful typed result available.</summary>
    ResultUnavailable,
    /// <summary>Task identity already reserved; no new execution.</summary>
    DuplicateTask
}

/// <summary>Strict proposal input; neither paths nor CLI options are accepted.</summary>
/// <param name="TargetDeviceId">Registered authenticated target.</param>
/// <param name="WorkspaceId">Locally approved workspace identifier.</param>
/// <param name="Instruction">Untrusted bounded review text, later approved exactly.</param>
/// <param name="TimeoutSeconds">Maximum execution duration,10–300 seconds.</param>
/// <param name="Kind">ReadOnlyReview only.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CodexReviewRequest(string TargetDeviceId, string WorkspaceId, string Instruction,
    int TimeoutSeconds = 120, CodexExecutionKind Kind = CodexExecutionKind.ReadOnlyReview)
{
    /// <summary>Never formats instruction text.</summary>
    public override string ToString() => "[CODEX REVIEW REQUEST]";
}

/// <summary>Server-created immutable proposal reviewed and echoed by Owner.</summary>
/// <param name="TaskId">Unique server correlation.</param>
/// <param name="Request">Exact bounded operation/device/workspace/instruction.</param>
/// <param name="CreatedAtUtc">Server UTC creation.</param>
/// <param name="ApprovalExpiresAtUtc">Single decision must precede this deadline.</param>
/// <param name="ExpiresAtUtc">Absolute queue/execution expiry.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CodexTaskProposal(Guid TaskId, CodexReviewRequest Request, DateTimeOffset CreatedAtUtc,
    DateTimeOffset ApprovalExpiresAtUtc, DateTimeOffset ExpiresAtUtc)
{
    /// <summary>Omits proposal content.</summary>
    public override string ToString() => "[CODEX PROPOSAL]";
}

/// <summary>Dedicated Owner-only approval body, never a Gemini tool.</summary>
/// <param name="Proposal">Exact proposal from Owner GET; any mutation rejected.</param>
/// <param name="ConfirmReadOnlyReview">Explicit owner action required true.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CodexApproveRequest(CodexTaskProposal Proposal, bool ConfirmReadOnlyReview);

/// <summary>Typed server-approved dispatch, additive to existing ping messages.</summary>
/// <param name="ProtocolVersion">Codex protocol1.</param>
/// <param name="ApprovalId">Unique consumed approval.</param>
/// <param name="Proposal">Exact immutable approved request.</param>
/// <param name="ApprovedAtUtc">Server UTC decision time.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CodexDispatch(int ProtocolVersion, Guid ApprovalId, CodexTaskProposal Proposal, DateTimeOffset ApprovedAtUtc);

/// <summary>Dedicated server-authorized cancellation, never an executable command.</summary>
/// <param name="ProtocolVersion">Codex protocol1.</param>
/// <param name="TaskId">Owned assigned task.</param>
/// <param name="ApprovalId">Exact dispatch approval correlation.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CodexCancellation(int ProtocolVersion, Guid TaskId, Guid ApprovalId);

/// <summary>Minimal verified result; raw review/source/thought text is not exposed.</summary>
/// <param name="ExitCode">Actual process exit code.</param>
/// <param name="FindingCount">Validated bounded count from structured final response.</param>
/// <param name="EventCount">Bounded number of parsed protocol events.</param>
public sealed record CodexReviewResult(int ExitCode, int FindingCount, int EventCount);

/// <summary>Correlated Agent state/evidence, without unrestricted output.</summary>
/// <param name="ProtocolVersion">Codex protocol1.</param>
/// <param name="TaskId">Original server task ID.</param>
/// <param name="ApprovalId">Original approval ID.</param>
/// <param name="State">Actual bounded lifecycle state.</param>
/// <param name="Code">Safe reason.</param>
/// <param name="Result">Success-only verified numeric result.</param>
/// <param name="ReportedAtUtc">Agent UTC observation.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CodexTaskUpdate(int ProtocolVersion, Guid TaskId, Guid ApprovalId, CodexTaskState State,
    CodexErrorCode Code, CodexReviewResult? Result, DateTimeOffset ReportedAtUtc);

/// <summary>Owner-only full task snapshot for exact review and safe results.</summary>
/// <param name="Proposal">Immutable request, never forwarded wholesale to Gemini.</param>
/// <param name="State">Application-owned state.</param>
/// <param name="Code">Safe reason.</param>
/// <param name="ApprovalId">Consumed approval or null.</param>
/// <param name="Result">Safe success result or null.</param>
/// <param name="CancellationRequested">Owner cancellation intent, separate from termination proof.</param>
public sealed record CodexTaskSnapshot(CodexTaskProposal Proposal, CodexTaskState State, CodexErrorCode Code,
    Guid? ApprovalId = null, CodexReviewResult? Result = null, bool CancellationRequested = false)
{
    /// <summary>Omits instruction content.</summary>
    public override string ToString() => $"CodexTask: {State}/{Code}";
}

/// <summary>Safe API response/error, not raw process diagnostics.</summary>
/// <param name="Code">Safe operation outcome.</param>
/// <param name="Task">Owned task if available.</param>
public sealed record CodexTaskOutcome(CodexErrorCode Code, CodexTaskSnapshot? Task = null);

/// <summary>Minimal model-visible task metadata; excludes request and results.</summary>
/// <param name="TaskId">Server ID.</param>
/// <param name="TargetDeviceId">Assigned safe identity.</param>
/// <param name="WorkspaceId">Approved identifier.</param>
/// <param name="State">Authoritative lifecycle.</param>
/// <param name="Code">Safe reason.</param>
public sealed record CodexTaskSummary(Guid TaskId, string TargetDeviceId, string WorkspaceId, CodexTaskState State, CodexErrorCode Code);

/// <summary>Sanitized installation/capability observation, never authentication status.</summary>
/// <param name="Installed">Explicit trusted executable validated.</param>
/// <param name="Version">Validated version only.</param>
/// <param name="NonInteractiveSupported">Help/version contract supported.</param>
/// <param name="ReadOnlySupported">Flag available, not proof of confidentiality.</param>
/// <param name="LiveExecutionEnabled">False until independent effective isolation established.</param>
/// <param name="Code">Safe blocker/reason.</param>
public sealed record CodexAvailability(bool Installed, string? Version, bool NonInteractiveSupported,
    bool ReadOnlySupported, bool LiveExecutionEnabled, CodexErrorCode Code);

/// <summary>Approved workspace discovery without paths.</summary>
/// <param name="Id">Local configured identifier.</param>
/// <param name="DisplayName">Owner-reviewed nonsecret label.</param>
/// <param name="Synthetic">Only synthetic fixtures eligible in Task02.04.</param>
public sealed record CodexWorkspaceInfo(string Id, string DisplayName, bool Synthetic);

/// <summary>Assigned Agent metadata returned over authenticated SignalR.</summary>
/// <param name="ProtocolVersion">Codex protocol1.</param>
/// <param name="DeviceId">Must match server-authenticated target.</param>
/// <param name="Availability">Sanitized installation status.</param>
/// <param name="Workspaces">Bounded approved IDs/names only.</param>
public sealed record CodexAgentInfo(int ProtocolVersion, string DeviceId, CodexAvailability Availability,
    IReadOnlyList<CodexWorkspaceInfo> Workspaces);

/// <summary>Pure validation shared by Cloud and Agent; never executes input.</summary>
public static class CodexRules
{
    /// <summary>Checks bounded review shape and explicit operation kind.</summary>
    /// <param name="request">Untrusted proposal.</param>
    /// <returns>True for valid typed review input; no path/flag interpretation.</returns>
    public static bool ValidRequest(CodexReviewRequest? request) => request is not null
        && ProtocolRules.IsDeviceId(request.TargetDeviceId) && ProtocolRules.IsDeviceId(request.WorkspaceId)
        && request.Kind == CodexExecutionKind.ReadOnlyReview && request.TimeoutSeconds is >= 10 and <= 300
        && request.Instruction is { Length: > 0 and <= 1024 } && !string.IsNullOrWhiteSpace(request.Instruction)
        && !request.Instruction.Any(c => char.IsControl(c) && c is not ('\n' or '\r' or '\t'));

    /// <summary>Validates immutable timestamps and task identity independently of approval.</summary>
    /// <param name="proposal">Untrusted wire proposal.</param>
    /// <returns>True only for bounded UTC proposal.</returns>
    public static bool ValidProposal(CodexTaskProposal? proposal) => proposal is not null && proposal.TaskId != Guid.Empty
        && ValidRequest(proposal.Request) && proposal.CreatedAtUtc != default
        && proposal.CreatedAtUtc.Offset == TimeSpan.Zero && proposal.ApprovalExpiresAtUtc.Offset == TimeSpan.Zero
        && proposal.ExpiresAtUtc.Offset == TimeSpan.Zero && proposal.ApprovalExpiresAtUtc > proposal.CreatedAtUtc
        && proposal.ApprovalExpiresAtUtc <= proposal.CreatedAtUtc.AddMinutes(2)
        && proposal.ExpiresAtUtc > proposal.ApprovalExpiresAtUtc && proposal.ExpiresAtUtc <= proposal.CreatedAtUtc.AddMinutes(10);

    /// <summary>Checks server approval correlation, assigned device and expiration; never authorizes model text.</summary>
    /// <param name="dispatch">Typed server dispatch.</param>
    /// <param name="deviceId">Locally authenticated Agent identity.</param>
    /// <param name="now">Trusted UTC now.</param>
    /// <returns>Safe validation code.</returns>
    public static CodexErrorCode Validate(CodexDispatch? dispatch, string deviceId, DateTimeOffset now)
    {
        if (dispatch is null || dispatch.ProtocolVersion != CodexProtocol.Version || dispatch.ApprovalId == Guid.Empty
            || !ValidProposal(dispatch.Proposal) || dispatch.ApprovedAtUtc.Offset != TimeSpan.Zero
            || dispatch.ApprovedAtUtc < dispatch.Proposal.CreatedAtUtc
            || dispatch.ApprovedAtUtc >= dispatch.Proposal.ApprovalExpiresAtUtc
            || dispatch.ApprovedAtUtc > now.AddSeconds(5) || dispatch.Proposal.CreatedAtUtc > now.AddSeconds(5))
            return CodexErrorCode.InvalidRequest;
        if (dispatch.Proposal.Request.TargetDeviceId != deviceId) return CodexErrorCode.Forbidden;
        return dispatch.Proposal.ExpiresAtUtc <= now ? CodexErrorCode.Expired : CodexErrorCode.None;
    }

    /// <summary>Determines terminal/no-replay states.</summary>
    /// <param name="state">Application state.</param>
    /// <returns>True once work cannot be newly started again.</returns>
    public static bool IsTerminal(CodexTaskState state) => state is CodexTaskState.Succeeded or CodexTaskState.Failed
        or CodexTaskState.Rejected or CodexTaskState.Cancelled or CodexTaskState.TimedOut or CodexTaskState.Uncertain;
}
