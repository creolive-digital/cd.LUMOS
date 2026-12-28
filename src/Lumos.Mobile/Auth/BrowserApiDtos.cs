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
