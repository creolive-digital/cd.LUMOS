using System.Text.Json.Serialization;

namespace Lumos.Windows.Files;

/// <summary>Owner-configured approved workspace. Loaded from config; never from AI or user input.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record WorkspaceDescriptor
{
    /// <summary>Stable identifier (ASCII letters, digits, hyphen).</summary>
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    /// <summary>Display name shown to the owner.</summary>
    [JsonPropertyName("displayName")]
    public string DisplayName { get; init; } = string.Empty;

    /// <summary>Approved absolute root path. All access is restricted to this tree.</summary>
    [JsonPropertyName("rootPath")]
    public string RootPath { get; init; } = string.Empty;

    /// <summary>Permitted operations: "list", "read", "search", "metadata", "create", "copy".</summary>
    [JsonPropertyName("allowedOperations")]
    public IReadOnlyList<string> AllowedOperations { get; init; } = ["list", "read", "search", "metadata"];

    /// <summary>Maximum file read size in bytes (1KB–50MB).</summary>
    [JsonPropertyName("maxFileSizeBytes")]
    public long MaxFileSizeBytes { get; init; } = 1024 * 1024; // 1 MB

    /// <summary>Maximum directory listing depth (1–20).</summary>
    [JsonPropertyName("maxSearchDepth")]
    public int MaxSearchDepth { get; init; } = 5;

    /// <summary>Allowed file extensions (e.g. ".txt", ".cs"). Empty = all text files.</summary>
    [JsonPropertyName("allowedExtensions")]
    public IReadOnlyList<string> AllowedExtensions { get; init; } = [];

    /// <summary>Explicitly excluded file name patterns (glob-style, case-insensitive).</summary>
    [JsonPropertyName("excludedPatterns")]
    public IReadOnlyList<string> ExcludedPatterns { get; init; } = [];

    /// <summary>Permission level required for read operations.</summary>
    [JsonPropertyName("readPermissionLevel")]
    public string ReadPermissionLevel { get; init; } = "L2Controlled";

    /// <summary>Permission level required for write operations.</summary>
    [JsonPropertyName("writePermissionLevel")]
    public string WritePermissionLevel { get; init; } = "L3Sensitive";

    /// <summary>Validates the descriptor has sensible values.</summary>
    public bool IsValid()
        => !string.IsNullOrWhiteSpace(Id)
        && Id.All(c => char.IsAsciiLetterOrDigit(c) || c == '-' || c == '_')
        && !string.IsNullOrWhiteSpace(DisplayName)
        && !string.IsNullOrWhiteSpace(RootPath)
        && Path.IsPathRooted(RootPath)
        && MaxFileSizeBytes is >= 1024 and <= 50L * 1024 * 1024
        && MaxSearchDepth is >= 1 and <= 20;
}
