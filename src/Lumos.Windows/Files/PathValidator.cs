namespace Lumos.Windows.Files;

/// <summary>Path validation and canonicalization to prevent directory traversal and injection attacks.</summary>
public static class PathValidator
{
    private static readonly string[] s_sensitiveRoots =
    [
        Environment.GetFolderPath(Environment.SpecialFolder.Windows),
        Environment.GetFolderPath(Environment.SpecialFolder.System),
        Environment.GetFolderPath(Environment.SpecialFolder.SystemX86),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".ssh"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Microsoft", "Credentials"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Microsoft", "Protect"),
    ];

    /// <summary>
    /// Validates that <paramref name="requestedPath"/> is safely within <paramref name="approvedRoot"/>.
    /// </summary>
    /// <param name="requestedPath">Raw user/AI-supplied path string.</param>
    /// <param name="approvedRoot">The workspace root (must be a canonical absolute path).</param>
    /// <returns>Canonical full path if valid; throws <see cref="PathValidationException"/> otherwise.</returns>
    public static string Validate(string requestedPath, string approvedRoot)
    {
        if (string.IsNullOrWhiteSpace(requestedPath))
            throw new PathValidationException("Path must not be empty.");

        // Reject absolute paths from the user — only relative paths within the workspace are accepted.
        if (Path.IsPathRooted(requestedPath) || requestedPath.StartsWith("\\\\"))
            throw new PathValidationException("Absolute paths are not permitted; use a relative path within the workspace.");

        // Reject UNC references and alternate data stream markers.
        if (requestedPath.Contains(':') || requestedPath.Contains('\0'))
            throw new PathValidationException("Path contains disallowed characters.");

        var canonical = Path.GetFullPath(Path.Combine(approvedRoot, requestedPath));

        // Canonical root must end with separator for prefix check to be exact.
        var root = approvedRoot.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            + Path.DirectorySeparatorChar;

        if (!canonical.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            throw new PathValidationException("Path traversal detected: resolved path is outside the approved workspace.");

        // Reject junction/reparse points anywhere on the validated path.
        var current = canonical;
        while (true)
        {
            if (Directory.Exists(current) || File.Exists(current))
            {
                var attr = File.GetAttributes(current);
                if (attr.HasFlag(FileAttributes.ReparsePoint))
                    throw new PathValidationException("Path contains a symbolic link or junction that could escape the workspace.");
            }
            var parent = Path.GetDirectoryName(current);
            if (parent is null || parent == current) break;
            current = parent;
            if (!current.StartsWith(root, StringComparison.OrdinalIgnoreCase)) break;
        }

        // Reject access to known sensitive directories.
        foreach (var sensitive in s_sensitiveRoots)
        {
            if (!string.IsNullOrWhiteSpace(sensitive)
                && canonical.StartsWith(sensitive.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar,
                    StringComparison.OrdinalIgnoreCase))
                throw new PathValidationException("Path resolves to a protected system directory.");
        }

        return canonical;
    }

    /// <summary>Returns true if the file extension is in the allowed list (case-insensitive), or if the list is empty.</summary>
    public static bool IsExtensionAllowed(string filePath, IReadOnlyList<string> allowedExtensions)
    {
        if (allowedExtensions.Count == 0) return true;
        var ext = Path.GetExtension(filePath);
        return allowedExtensions.Any(a => string.Equals(a, ext, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Returns true if the file name matches any excluded pattern (glob-style, case-insensitive).</summary>
    public static bool IsExcluded(string fileName, IReadOnlyList<string> excludedPatterns)
    {
        if (excludedPatterns.Count == 0) return false;
        var lower = fileName.ToLowerInvariant();
        return excludedPatterns.Any(p => MatchGlob(p.ToLowerInvariant(), lower));
    }

    private static bool MatchGlob(string pattern, string value)
    {
        if (pattern == "*") return true;
        if (pattern.StartsWith('*') && pattern.EndsWith('*'))
            return value.Contains(pattern[1..^1]);
        if (pattern.StartsWith('*'))
            return value.EndsWith(pattern[1..]);
        if (pattern.EndsWith('*'))
            return value.StartsWith(pattern[..^1]);
        return value == pattern;
    }
}

/// <summary>Thrown when a path fails security validation.</summary>
public sealed class PathValidationException(string message) : Exception(message) { }
