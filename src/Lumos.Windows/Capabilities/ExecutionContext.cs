namespace Lumos.Windows.Capabilities;

/// <summary>Immutable context passed to every capability execution. Never contains credentials.</summary>
/// <param name="RequestId">Correlation ID from the original capability request.</param>
/// <param name="DeviceId">Server-validated device identity.</param>
/// <param name="InitiatorType">Who triggered this execution: "owner", "scheduler", or "workflow".</param>
/// <param name="WorkflowExecutionId">Parent workflow execution ID, if applicable.</param>
public sealed record CapabilityExecutionContext(
    Guid RequestId,
    string DeviceId,
    string InitiatorType = "owner",
    Guid? WorkflowExecutionId = null);
