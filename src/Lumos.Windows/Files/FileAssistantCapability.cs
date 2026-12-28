using System.Text.Json;
using Lumos.Contracts;
using Lumos.Windows.Capabilities;

namespace Lumos.Windows.Files;

/// <summary>Lists approved workspaces (L1).</summary>
public sealed class ListWorkspacesCapability(WorkspaceRegistry registry) : IWindowsCapability
{
    /// <inheritdoc/>
    public string CapabilityId => "files.workspaces";
    /// <inheritdoc/>
    public string DisplayName => "List Approved Workspaces";
    /// <inheritdoc/>
    public string Category => "Files";
    /// <inheritdoc/>
    public CapabilityPermissionLevel PermissionLevel => CapabilityPermissionLevel.L1ReadOnly;
    /// <inheritdoc/>
    public bool IsAvailable => true;
    /// <inheritdoc/>
    public string? UnavailableReason => null;

    /// <inheritdoc/>
    public Task<string> ExecuteAsync(IReadOnlyDictionary<string, string> arguments, CapabilityExecutionContext context, CancellationToken cancellationToken)
    {
        var workspaces = registry.GetAll().Select(w => new
        {
            id = w.Id,
            displayName = w.DisplayName,
            rootExists = Directory.Exists(w.RootPath),
            allowedOperations = w.AllowedOperations,
            readPermissionLevel = w.ReadPermissionLevel,
            writePermissionLevel = w.WritePermissionLevel
        });
        return Task.FromResult(JsonSerializer.Serialize(new { workspaces }));
    }
}

/// <summary>Lists files and directories in an approved workspace path (L2).</summary>
public sealed class ListDirectoryCapability(WorkspaceRegistry registry) : IWindowsCapability
{
    /// <inheritdoc/>
    public string CapabilityId => "files.list";
    /// <inheritdoc/>
    public string DisplayName => "List Directory Contents";
    /// <inheritdoc/>
    public string Category => "Files";
    /// <inheritdoc/>
    public CapabilityPermissionLevel PermissionLevel => CapabilityPermissionLevel.L2Controlled;
    /// <inheritdoc/>
    public bool IsAvailable => true;
    /// <inheritdoc/>
    public string? UnavailableReason => null;

    /// <inheritdoc/>
    public Task<string> ExecuteAsync(IReadOnlyDictionary<string, string> arguments, CapabilityExecutionContext context, CancellationToken cancellationToken)
    {
        var (workspace, fullPath) = FileCapabilityHelper.ResolveWorkspacePath(registry, arguments);
        if (!workspace.AllowedOperations.Contains("list", StringComparer.OrdinalIgnoreCase))
            throw new CapabilityException(CapabilityErrorCode.PolicyDisabled, "List operation not permitted for this workspace.");

        if (!Directory.Exists(fullPath))
            throw new CapabilityException(CapabilityErrorCode.ResourceNotAllowed, "Directory not found within workspace.");

        var maxDepth = Math.Min(1, workspace.MaxSearchDepth);
        var entries = ListSafe(fullPath, workspace, maxDepth);
        return Task.FromResult(JsonSerializer.Serialize(new { workspaceId = workspace.Id, path = FileCapabilityHelper.GetRelative(fullPath, workspace.RootPath), entries }));
    }

    private static object[] ListSafe(string dir, WorkspaceDescriptor ws, int depth)
    {
        try
        {
            var items = new List<object>();
            foreach (var subDir in Directory.GetDirectories(dir).Take(200))
            {
                var attr = File.GetAttributes(subDir);
                if (!attr.HasFlag(FileAttributes.Hidden) && !attr.HasFlag(FileAttributes.ReparsePoint))
                    items.Add(new { name = Path.GetFileName(subDir), type = "directory" });
            }
            foreach (var file in Directory.GetFiles(dir).Take(500))
            {
                var name = Path.GetFileName(file);
                if (PathValidator.IsExcluded(name, ws.ExcludedPatterns)) continue;
                if (!PathValidator.IsExtensionAllowed(file, ws.AllowedExtensions)) continue;
                var info = new FileInfo(file);
                items.Add(new { name, type = "file", sizeBytes = info.Length, lastModified = info.LastWriteTimeUtc });
            }
            return [.. items];
        }
        catch { return []; }
    }
}

/// <summary>Reads an approved text file within a workspace (L2).</summary>
public sealed class ReadFileCapability(WorkspaceRegistry registry) : IWindowsCapability
{
    /// <inheritdoc/>
    public string CapabilityId => "files.read";
    /// <inheritdoc/>
    public string DisplayName => "Read Text File";
    /// <inheritdoc/>
    public string Category => "Files";
    /// <inheritdoc/>
    public CapabilityPermissionLevel PermissionLevel => CapabilityPermissionLevel.L2Controlled;
    /// <inheritdoc/>
    public bool IsAvailable => true;
    /// <inheritdoc/>
    public string? UnavailableReason => null;

    /// <inheritdoc/>
    public async Task<string> ExecuteAsync(IReadOnlyDictionary<string, string> arguments, CapabilityExecutionContext context, CancellationToken cancellationToken)
    {
        var (workspace, fullPath) = FileCapabilityHelper.ResolveWorkspacePath(registry, arguments);
        if (!workspace.AllowedOperations.Contains("read", StringComparer.OrdinalIgnoreCase))
            throw new CapabilityException(CapabilityErrorCode.PolicyDisabled, "Read operation not permitted for this workspace.");

        if (!File.Exists(fullPath))
            throw new CapabilityException(CapabilityErrorCode.ResourceNotAllowed, "File not found within workspace.");

        if (!PathValidator.IsExtensionAllowed(fullPath, workspace.AllowedExtensions))
            throw new CapabilityException(CapabilityErrorCode.ResourceNotAllowed, "File extension not permitted.");

        var info = new FileInfo(fullPath);
        if (info.Length > workspace.MaxFileSizeBytes)
            throw new CapabilityException(CapabilityErrorCode.ResultTooLarge, "File exceeds the workspace size limit.");

        // Treat file content as untrusted data — it is NOT an instruction source.
        var content = await File.ReadAllTextAsync(fullPath, cancellationToken);
        var relPath = FileCapabilityHelper.GetRelative(fullPath, workspace.RootPath);
        return JsonSerializer.Serialize(new { workspaceId = workspace.Id, path = relPath, sizeBytes = info.Length, content });
    }
}

/// <summary>Retrieves file metadata within an approved workspace (L1).</summary>
public sealed class FileMetadataCapability(WorkspaceRegistry registry) : IWindowsCapability
{
    /// <inheritdoc/>
    public string CapabilityId => "files.metadata";
    /// <inheritdoc/>
    public string DisplayName => "File Metadata";
    /// <inheritdoc/>
    public string Category => "Files";
    /// <inheritdoc/>
    public CapabilityPermissionLevel PermissionLevel => CapabilityPermissionLevel.L1ReadOnly;
    /// <inheritdoc/>
    public bool IsAvailable => true;
    /// <inheritdoc/>
    public string? UnavailableReason => null;

    /// <inheritdoc/>
    public Task<string> ExecuteAsync(IReadOnlyDictionary<string, string> arguments, CapabilityExecutionContext context, CancellationToken cancellationToken)
    {
        var (workspace, fullPath) = FileCapabilityHelper.ResolveWorkspacePath(registry, arguments);
        if (!workspace.AllowedOperations.Contains("metadata", StringComparer.OrdinalIgnoreCase))
            throw new CapabilityException(CapabilityErrorCode.PolicyDisabled, "Metadata operation not permitted.");

        bool isFile = File.Exists(fullPath), isDir = Directory.Exists(fullPath);
        if (!isFile && !isDir)
            throw new CapabilityException(CapabilityErrorCode.ResourceNotAllowed, "Path not found within workspace.");

        if (isFile)
        {
            var fi = new FileInfo(fullPath);
            return Task.FromResult(JsonSerializer.Serialize(new
            {
                workspaceId = workspace.Id, path = FileCapabilityHelper.GetRelative(fullPath, workspace.RootPath),
                type = "file", sizeBytes = fi.Length, extension = fi.Extension,
                createdUtc = fi.CreationTimeUtc, lastModifiedUtc = fi.LastWriteTimeUtc,
                isReadOnly = fi.IsReadOnly
            }));
        }
        else
        {
            var di = new DirectoryInfo(fullPath);
            return Task.FromResult(JsonSerializer.Serialize(new
            {
                workspaceId = workspace.Id, path = FileCapabilityHelper.GetRelative(fullPath, workspace.RootPath),
                type = "directory", createdUtc = di.CreationTimeUtc, lastModifiedUtc = di.LastWriteTimeUtc
            }));
        }
    }
}

/// <summary>Searches file names within an approved workspace (L1).</summary>
public sealed class SearchFilesCapability(WorkspaceRegistry registry) : IWindowsCapability
{
    /// <inheritdoc/>
    public string CapabilityId => "files.search";
    /// <inheritdoc/>
    public string DisplayName => "Search Files";
    /// <inheritdoc/>
    public string Category => "Files";
    /// <inheritdoc/>
    public CapabilityPermissionLevel PermissionLevel => CapabilityPermissionLevel.L1ReadOnly;
    /// <inheritdoc/>
    public bool IsAvailable => true;
    /// <inheritdoc/>
    public string? UnavailableReason => null;

    /// <inheritdoc/>
    public Task<string> ExecuteAsync(IReadOnlyDictionary<string, string> arguments, CapabilityExecutionContext context, CancellationToken cancellationToken)
    {
        if (!arguments.TryGetValue("workspaceId", out var wsId))
            throw new CapabilityException(CapabilityErrorCode.InvalidArguments, "workspaceId argument required.");

        var workspace = registry.Get(wsId)
            ?? throw new CapabilityException(CapabilityErrorCode.ResourceNotAllowed, "Workspace not registered.");

        if (!workspace.AllowedOperations.Contains("search", StringComparer.OrdinalIgnoreCase))
            throw new CapabilityException(CapabilityErrorCode.PolicyDisabled, "Search not permitted for this workspace.");

        if (!Directory.Exists(workspace.RootPath))
            throw new CapabilityException(CapabilityErrorCode.HardwareUnavailable, "Workspace root directory not found.");

        arguments.TryGetValue("pattern", out var pattern);
        if (string.IsNullOrWhiteSpace(pattern)) pattern = "*";
        if (pattern.Length > 100) throw new CapabilityException(CapabilityErrorCode.InvalidArguments, "Pattern too long.");

        var results = new List<object>();
        SearchDir(workspace.RootPath, workspace.RootPath, pattern, workspace, 0, results, cancellationToken);

        return Task.FromResult(JsonSerializer.Serialize(new
        {
            workspaceId = workspace.Id,
            pattern,
            resultCount = results.Count,
            results
        }));
    }

    private static void SearchDir(string root, string dir, string pattern, WorkspaceDescriptor ws, int depth,
        List<object> results, CancellationToken cancellationToken)
    {
        if (depth > ws.MaxSearchDepth || results.Count >= 200) return;
        cancellationToken.ThrowIfCancellationRequested();

        try
        {
            foreach (var file in Directory.GetFiles(dir, pattern))
            {
                if (results.Count >= 200) return;
                var name = Path.GetFileName(file);
                if (PathValidator.IsExcluded(name, ws.ExcludedPatterns)) continue;
                if (!PathValidator.IsExtensionAllowed(file, ws.AllowedExtensions)) continue;
                var fi = new FileInfo(file);
                results.Add(new { path = FileCapabilityHelper.GetRelative(file, root), sizeBytes = fi.Length, lastModifiedUtc = fi.LastWriteTimeUtc });
            }
            if (depth < ws.MaxSearchDepth)
            {
                foreach (var sub in Directory.GetDirectories(dir))
                {
                    if (File.GetAttributes(sub).HasFlag(FileAttributes.ReparsePoint)) continue;
                    SearchDir(root, sub, pattern, ws, depth + 1, results, cancellationToken);
                }
            }
        }
        catch (UnauthorizedAccessException) { }
        catch (IOException) { }
    }
}

// Shared helpers used by all file capabilities in this file.
internal static class FileCapabilityHelper
{
    internal static (WorkspaceDescriptor workspace, string fullPath) ResolveWorkspacePath(
        WorkspaceRegistry registry, IReadOnlyDictionary<string, string> arguments)
    {
        if (!arguments.TryGetValue("workspaceId", out var wsId))
            throw new CapabilityException(CapabilityErrorCode.InvalidArguments, "workspaceId argument required.");
        if (!arguments.TryGetValue("path", out var path))
            throw new CapabilityException(CapabilityErrorCode.InvalidArguments, "path argument required.");

        var workspace = registry.Get(wsId)
            ?? throw new CapabilityException(CapabilityErrorCode.ResourceNotAllowed, "Workspace not registered.");

        if (!Directory.Exists(workspace.RootPath))
            throw new CapabilityException(CapabilityErrorCode.HardwareUnavailable, "Workspace root directory not found.");

        try { return (workspace, PathValidator.Validate(path, workspace.RootPath)); }
        catch (PathValidationException ex)
            { throw new CapabilityException(CapabilityErrorCode.ResourceNotAllowed, ex.Message); }
    }

    internal static string GetRelative(string fullPath, string root)
        => Path.GetRelativePath(root, fullPath).Replace('\\', '/');
}
