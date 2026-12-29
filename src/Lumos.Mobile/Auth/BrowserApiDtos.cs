using System.Text.Json.Serialization;

namespace Lumos.Mobile.Auth;

// DTOs for browser-authenticated Cloud API responses (Task03.08).
// Properties use camelCase to match the Cloud JSON serialization.

/// <summary>Connected agent device as returned by /api/browser/devices.</summary>
/// <param name="DeviceId">Server-validated device identity.</param>
/// <param name="ProtocolVersion">Supported wire version.</param>
/// <param name="ConnectedAtUtc">UTC registration time.</param>
public sealed record BrowserDeviceInfo(
    [property: JsonPropertyName("deviceId")] string DeviceId,
    [property: JsonPropertyName("protocolVersion")] int ProtocolVersion,
    [property: JsonPropertyName("connectedAtUtc")] DateTimeOffset ConnectedAtUtc);

/// <summary>List of connected devices from /api/browser/devices.</summary>
/// <param name="Devices">Connected devices, ordered by device ID.</param>
public sealed record BrowserDeviceList(
    [property: JsonPropertyName("devices")] BrowserDeviceInfo[] Devices);

/// <summary>Task snapshot as returned by /api/browser/tasks.</summary>
/// <param name="TaskId">Task GUID.</param>
/// <param name="Tool">Tool name (e.g. system.ping).</param>
/// <param name="TargetDeviceId">Device the task was dispatched to.</param>
/// <param name="Status">Current lifecycle status string.</param>
/// <param name="CreatedAtUtc">UTC creation time.</param>
/// <param name="ExpiresAtUtc">UTC expiry deadline.</param>
/// <param name="Output">Terminal output, if available.</param>
/// <param name="ErrorCode">Terminal error code string, if available.</param>
public sealed record BrowserTaskSummary(
    [property: JsonPropertyName("taskId")] Guid TaskId,
    [property: JsonPropertyName("tool")] string Tool,
    [property: JsonPropertyName("targetDeviceId")] string TargetDeviceId,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("createdAtUtc")] DateTimeOffset CreatedAtUtc,
    [property: JsonPropertyName("expiresAtUtc")] DateTimeOffset ExpiresAtUtc,
    [property: JsonPropertyName("output")] string? Output,
    [property: JsonPropertyName("errorCode")] string? ErrorCode);

/// <summary>Recent task list from /api/browser/tasks.</summary>
/// <param name="Tasks">Tasks ordered most recent first (up to 50).</param>
public sealed record BrowserTaskList(
    [property: JsonPropertyName("tasks")] BrowserTaskSummary[] Tasks);

// --- Phase 05: Capability Engine ---

/// <summary>Windows capability descriptor from /api/browser/capabilities.</summary>
public sealed record CapabilityDescriptorDto(
    [property: JsonPropertyName("capabilityId")] string CapabilityId,
    [property: JsonPropertyName("displayName")] string DisplayName,
    [property: JsonPropertyName("category")] string Category,
    [property: JsonPropertyName("permissionLevel")] string PermissionLevel,
    [property: JsonPropertyName("isAvailable")] bool IsAvailable,
    [property: JsonPropertyName("unavailableReason")] string? UnavailableReason);

/// <summary>Capability list from /api/browser/capabilities.</summary>
public sealed record CapabilityListDto(
    [property: JsonPropertyName("capabilities")] CapabilityDescriptorDto[] Capabilities,
    [property: JsonPropertyName("deviceId")] string? DeviceId);

/// <summary>Capability execution snapshot from /api/browser/capabilities/executions.</summary>
public sealed record CapabilityExecutionDto(
    [property: JsonPropertyName("requestId")] Guid RequestId,
    [property: JsonPropertyName("capabilityId")] string CapabilityId,
    [property: JsonPropertyName("targetDeviceId")] string TargetDeviceId,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("payload")] string? Payload,
    [property: JsonPropertyName("errorCode")] string? ErrorCode,
    [property: JsonPropertyName("createdAtUtc")] DateTimeOffset CreatedAtUtc,
    [property: JsonPropertyName("completedAtUtc")] DateTimeOffset? CompletedAtUtc);

/// <summary>Capability execution list.</summary>
public sealed record CapabilityExecutionListDto(
    [property: JsonPropertyName("executions")] CapabilityExecutionDto[] Executions);

// --- Phase 05: Scheduler ---

/// <summary>Scheduled task from /api/browser/scheduler/tasks.</summary>
public sealed record ScheduledTaskDto(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("capabilityId")] string CapabilityId,
    [property: JsonPropertyName("targetDeviceId")] string TargetDeviceId,
    [property: JsonPropertyName("nextFireAtUtc")] DateTimeOffset NextFireAtUtc,
    [property: JsonPropertyName("recurrenceRule")] string? RecurrenceRule,
    [property: JsonPropertyName("isActive")] bool IsActive,
    [property: JsonPropertyName("requiresApproval")] bool RequiresApproval);

/// <summary>Scheduled task list.</summary>
public sealed record ScheduledTaskListDto(
    [property: JsonPropertyName("tasks")] ScheduledTaskDto[] Tasks);

/// <summary>Reminder from /api/browser/scheduler/reminders.</summary>
public sealed record ReminderDto(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("body")] string? Body,
    [property: JsonPropertyName("fireAtUtc")] DateTimeOffset FireAtUtc,
    [property: JsonPropertyName("nextFireAtUtc")] DateTimeOffset? NextFireAtUtc,
    [property: JsonPropertyName("recurrenceRule")] string? RecurrenceRule,
    [property: JsonPropertyName("isActive")] bool IsActive,
    [property: JsonPropertyName("deliveryCount")] int DeliveryCount,
    [property: JsonPropertyName("lastDeliveredAtUtc")] DateTimeOffset? LastDeliveredAtUtc);

/// <summary>Reminder list.</summary>
public sealed record ReminderListDto(
    [property: JsonPropertyName("reminders")] ReminderDto[] Reminders);

// --- Phase 05: Workflows ---

/// <summary>Workflow definition from /api/browser/workflows.</summary>
public sealed record WorkflowDefinitionDto(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("description")] string? Description,
    [property: JsonPropertyName("isActive")] bool IsActive,
    [property: JsonPropertyName("stepCount")] int StepCount,
    [property: JsonPropertyName("maxDurationSeconds")] int MaxDurationSeconds);

/// <summary>Workflow definition list.</summary>
public sealed record WorkflowDefinitionListDto(
    [property: JsonPropertyName("definitions")] WorkflowDefinitionDto[] Definitions);

/// <summary>Workflow execution from /api/browser/workflows/{id}/executions.</summary>
public sealed record WorkflowExecutionDto(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("workflowDefinitionId")] Guid WorkflowDefinitionId,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("lastCompletedStepIndex")] int LastCompletedStepIndex,
    [property: JsonPropertyName("startedAtUtc")] DateTimeOffset StartedAtUtc,
    [property: JsonPropertyName("completedAtUtc")] DateTimeOffset? CompletedAtUtc,
    [property: JsonPropertyName("elapsedMs")] long? ElapsedMs);

// --- Phase 05: Approvals ---

/// <summary>Action approval from /api/browser/approvals.</summary>
public sealed record ActionApprovalDto(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("capabilityId")] string CapabilityId,
    [property: JsonPropertyName("targetDeviceId")] string TargetDeviceId,
    [property: JsonPropertyName("description")] string Description,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("isConsumed")] bool IsConsumed,
    [property: JsonPropertyName("requestedAtUtc")] DateTimeOffset RequestedAtUtc,
    [property: JsonPropertyName("expiresAtUtc")] DateTimeOffset ExpiresAtUtc,
    [property: JsonPropertyName("decidedAtUtc")] DateTimeOffset? DecidedAtUtc);

/// <summary>Approval list.</summary>
public sealed record ActionApprovalListDto(
    [property: JsonPropertyName("approvals")] ActionApprovalDto[] Approvals);

/// <summary>Response from /api/browser/approvals/{id}/approve containing the single-use token.</summary>
public sealed record ApproveActionResponse(
    [property: JsonPropertyName("approvalId")] Guid ApprovalId,
    [property: JsonPropertyName("approvalToken")] string ApprovalToken);

/// <summary>Response from POST /api/browser/approvals (create approval request).</summary>
public sealed record CreateApprovalResponse(
    [property: JsonPropertyName("approvalId")] Guid ApprovalId,
    [property: JsonPropertyName("status")] string Status);

// --- Milestone 2: Device pairing ---

/// <summary>Registered device from /api/browser/registered-devices.</summary>
public sealed record RegisteredDeviceDto(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("deviceId")] string DeviceId,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("isOnline")] bool IsOnline,
    [property: JsonPropertyName("isRevoked")] bool IsRevoked,
    [property: JsonPropertyName("registeredAtUtc")] DateTimeOffset RegisteredAtUtc,
    [property: JsonPropertyName("lastSeenAtUtc")] DateTimeOffset? LastSeenAtUtc);

/// <summary>List of registered devices.</summary>
public sealed record RegisteredDeviceListDto(
    [property: JsonPropertyName("devices")] RegisteredDeviceDto[] Devices);

/// <summary>Pairing code from POST /api/browser/pairing/create.</summary>
public sealed record PairingCodeDto(
    [property: JsonPropertyName("pairingCode")] string PairingCode,
    [property: JsonPropertyName("expiresAtUtc")] DateTimeOffset ExpiresAtUtc);
