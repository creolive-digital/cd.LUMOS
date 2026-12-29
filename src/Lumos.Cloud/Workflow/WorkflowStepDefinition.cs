using System.Text.Json.Serialization;

namespace Lumos.Cloud.Workflow;

/// <summary>
/// One step in a workflow definition. References a capability by ID with pre-validated arguments.
/// No shell commands, arbitrary code, or unrestricted looping allowed.
/// </summary>
public sealed record WorkflowStepDefinition
{
    /// <summary>Zero-based position within the workflow.</summary>
    [JsonPropertyName("stepIndex")]
    public int StepIndex { get; init; }

    /// <summary>Capability to execute (must be L1 or L2; L3 requires pre-staged approval).</summary>
    [JsonPropertyName("capabilityId")]
    public string CapabilityId { get; init; } = string.Empty;

    /// <summary>Target device (defaults to workflow's defaultTargetDeviceId when empty).</summary>
    [JsonPropertyName("targetDeviceId")]
    public string? TargetDeviceId { get; init; }

    /// <summary>Arguments dictionary passed to the capability. Must not contain shell metacharacters.</summary>
    [JsonPropertyName("arguments")]
    public IReadOnlyDictionary<string, string>? Arguments { get; init; }

    /// <summary>Per-step timeout in seconds (1–300; defaults to 30).</summary>
    [JsonPropertyName("timeoutSeconds")]
    public int TimeoutSeconds { get; init; } = 30;

    /// <summary>Whether to continue the workflow on this step's failure. Default: false (stop on failure).</summary>
    [JsonPropertyName("continueOnFailure")]
    public bool ContinueOnFailure { get; init; }

    /// <summary>Human-readable step label shown in the execution report.</summary>
    [JsonPropertyName("label")]
    public string? Label { get; init; }

    /// <summary>Validates the step definition. Throws <see cref="InvalidOperationException"/> on failure.</summary>
    public void Validate()
    {
        if (StepIndex < 0 || StepIndex > 99)
            throw new InvalidOperationException($"Step index out of range: {StepIndex}.");
        if (string.IsNullOrWhiteSpace(CapabilityId) || CapabilityId.Length > 128)
            throw new InvalidOperationException($"Step {StepIndex}: invalid capability ID.");
        if (TargetDeviceId is not null && TargetDeviceId.Length > 64)
            throw new InvalidOperationException($"Step {StepIndex}: target device ID too long.");
        if (TimeoutSeconds is < 1 or > 300)
            throw new InvalidOperationException($"Step {StepIndex}: timeoutSeconds must be 1–300.");
        if (Arguments is not null && Arguments.Count > 32)
            throw new InvalidOperationException($"Step {StepIndex}: too many arguments (max 32).");
        if (Arguments is not null)
            foreach (var (k, v) in Arguments)
            {
                if (k.Length > 128 || v.Length > 1024)
                    throw new InvalidOperationException($"Step {StepIndex}: argument key/value too long.");
            }
    }
}
