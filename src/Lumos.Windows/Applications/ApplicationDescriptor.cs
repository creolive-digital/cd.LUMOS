using System.Text.Json.Serialization;

namespace Lumos.Windows.Applications;

/// <summary>Owner-configured approved application entry. Loaded from config; never from AI or user input.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ApplicationDescriptor
{
    /// <summary>Stable identifier (e.g. "vscode", "notepad"). ASCII letters, digits, hyphen only.</summary>
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    /// <summary>Display name shown to the owner.</summary>
    [JsonPropertyName("displayName")]
    public string DisplayName { get; init; } = string.Empty;

    /// <summary>Approved executable path candidates. First existing path is used.</summary>
    [JsonPropertyName("executablePaths")]
    public IReadOnlyList<string> ExecutablePaths { get; init; } = [];

    /// <summary>Optional approved working directory (absolute path).</summary>
    [JsonPropertyName("workingDirectory")]
    public string? WorkingDirectory { get; init; }

    /// <summary>Approved argument templates. Use {placeholder} for safe substitution.</summary>
    [JsonPropertyName("approvedArgTemplates")]
    public IReadOnlyList<string> ApprovedArgTemplates { get; init; } = [];

    /// <summary>Operations this entry supports: "launch", "close", "status".</summary>
    [JsonPropertyName("supportedOperations")]
    public IReadOnlyList<string> SupportedOperations { get; init; } = ["status"];

    /// <summary>Permission level required for launch.</summary>
    [JsonPropertyName("launchPermissionLevel")]
    public string LaunchPermissionLevel { get; init; } = "L2Controlled";

    /// <summary>Permission level required for close.</summary>
    [JsonPropertyName("closePermissionLevel")]
    public string ClosePermissionLevel { get; init; } = "L3Sensitive";

    /// <summary>Validates that the descriptor has sensible values.</summary>
    public bool IsValid()
        => !string.IsNullOrWhiteSpace(Id)
        && Id.All(c => char.IsAsciiLetterOrDigit(c) || c == '-' || c == '_')
        && !string.IsNullOrWhiteSpace(DisplayName)
        && ExecutablePaths.Count > 0
        && ExecutablePaths.All(p => !string.IsNullOrWhiteSpace(p) && Path.IsPathRooted(p));
}
