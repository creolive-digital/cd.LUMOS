using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Lumos.Contracts;

namespace Lumos.Agent;

/// <summary>Nonsecret local settings; no configuration flag enables production generation.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record CodexExecutionOptions
{
    internal const string SupportedVersion = "0.179.0";
    public string? ExecutablePath { get; init; }
    public string? ExecutableSha256 { get; init; }
    public int QueueCapacity { get; init; } = 4;
    public int RecordCapacity { get; init; } = 128;
    public IReadOnlyList<CodexWorkspaceDefinition> Workspaces { get; init; } = [];

    internal void Validate()
    {
        if (QueueCapacity is < 1 or > 8 || RecordCapacity is < 1 or > 256 || RecordCapacity < QueueCapacity
            || Workspaces is null || Workspaces.Count > 8 || Workspaces.Any(w => w is null)
            || Workspaces.Select(w => w.Id).Distinct(StringComparer.Ordinal).Count() != Workspaces.Count)
            throw new InvalidOperationException("Invalid Codex configuration.");
    }

    internal static async Task<CodexExecutionOptions> LoadAsync(string? path, CancellationToken token)
    {
        if (path is null || !File.Exists(path)) return new();
        try
        {
            await using var stream = File.OpenRead(path);
            if (stream.Length > 32768) throw new InvalidOperationException();
            var result = await JsonSerializer.DeserializeAsync<CodexExecutionOptions>(stream,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true }, token);
            if (result is null) throw new InvalidOperationException();
            result.Validate();
            return result;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch (Exception) { throw new InvalidOperationException("Codex configuration unavailable or invalid."); }
    }

    /// <summary>Optional capability failure yields no executable/workspaces; existing ping remains available.</summary>
    internal static async Task<CodexExecutionOptions> LoadOptionalAsync(string? path, CancellationToken token)
    {
        try { return await LoadAsync(path, token); }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch (Exception) { return new(); }
    }
}

/// <summary>Trusted local allowlist entry; never accepted from HTTP or Gemini.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record CodexWorkspaceDefinition(string Id, string DisplayName, string Path, string ExpectedOrigin,
    bool Approved = false, bool Synthetic = false);

/// <summary>Rejects traversal, alternate streams, UNC/network drives and reparse points in any path component.</summary>
internal static class CodexPathPolicy
{
    internal static string? Canonical(string? path, bool directory)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(path) || path.Any(char.IsControl) || !System.IO.Path.IsPathFullyQualified(path)
                || path.StartsWith(@"\\", StringComparison.Ordinal) || path.StartsWith("//", StringComparison.Ordinal)
                || path.Split(['\\', '/']).Any(p => p is "." or "..")
                || path.Skip(2).Contains(':')) return null;
            var canonical = System.IO.Path.GetFullPath(path).TrimEnd(System.IO.Path.DirectorySeparatorChar);
            var root = System.IO.Path.GetPathRoot(canonical)!;
            if (canonical.Length <= root.Length || new DriveInfo(root).DriveType == DriveType.Network
                || !string.Equals(canonical, path.Replace(System.IO.Path.AltDirectorySeparatorChar, System.IO.Path.DirectorySeparatorChar)
                    .TrimEnd(System.IO.Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase)) return null;
            if (directory ? !Directory.Exists(canonical) : !File.Exists(canonical)) return null;
            for (var current = canonical; current is not null; current = System.IO.Path.GetDirectoryName(current))
                if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0) return null;
            return canonical;
        }
        catch (Exception) { return null; }
    }

    internal static async Task<bool> ExecutableAsync(CodexExecutionOptions options, CancellationToken token)
    {
        var path = Canonical(options.ExecutablePath, false);
        if (path is null || !path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
            || options.ExecutableSha256 is not { Length: 64 } hash || !hash.All(Uri.IsHexDigit)) return false;
        try
        {
            await using var stream = File.OpenRead(path);
            var header = new byte[2];
            if (await stream.ReadAsync(header, token) != 2 || header[0] != 'M' || header[1] != 'Z') return false;
            stream.Position = 0;
            var actual = Convert.ToHexString(await SHA256.HashDataAsync(stream, token));
            return string.Equals(actual, hash, StringComparison.OrdinalIgnoreCase);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch (Exception) { return false; }
    }
}

/// <summary>Owner-reviewed synthetic Git fixtures only; actual repository review deliberately ineligible.</summary>
internal sealed class CodexWorkspaceRegistry
{
    private readonly CodexExecutionOptions _options;
    internal CodexWorkspaceRegistry(CodexExecutionOptions options)
    { options.Validate(); _options = options with { Workspaces = Array.AsReadOnly(options.Workspaces.ToArray()) }; }

    internal IReadOnlyList<CodexWorkspaceInfo> List() => _options.Workspaces.Where(IsApproved)
        .Select(w => new CodexWorkspaceInfo(w.Id, w.DisplayName, true)).ToArray();

    internal CodexWorkspaceDefinition? Find(string id) =>
        _options.Workspaces.SingleOrDefault(w => w.Id == id && IsApproved(w));

    internal static bool IsApproved(CodexWorkspaceDefinition definition)
    {
        if (!definition.Approved || !definition.Synthetic || !ProtocolRules.IsDeviceId(definition.Id)
            || string.IsNullOrWhiteSpace(definition.DisplayName) || definition.DisplayName.Length > 64
            || definition.DisplayName.Any(char.IsControl)) return false;
        var root = CodexPathPolicy.Canonical(definition.Path, true);
        if (root is null || !Uri.TryCreate(definition.ExpectedOrigin, UriKind.Absolute, out var origin)
            || origin.Scheme != "https" || origin.UserInfo.Length != 0 || origin.Query.Length != 0 || origin.Fragment.Length != 0
            || !Directory.Exists(System.IO.Path.Combine(root, ".git"))) return false;
        try
        {
            // Inspect only bounded fixture metadata, never invoke Git or read Codex authentication/configuration.
            var entries = new Stack<string>();
            entries.Push(root);
            var count = 0;
            while (entries.TryPop(out var directory))
                foreach (var entry in new DirectoryInfo(directory).EnumerateFileSystemInfos())
                {
                    if (++count > 512 || (entry.Attributes & FileAttributes.ReparsePoint) != 0) return false;
                    var name = entry.Name;
                    if (name.Equals(".codex", StringComparison.OrdinalIgnoreCase) || name.Equals(".agents", StringComparison.OrdinalIgnoreCase)
                        || name.Equals("alternates", StringComparison.OrdinalIgnoreCase) || name.Equals("commondir", StringComparison.OrdinalIgnoreCase)
                        || name.Equals("gitdir", StringComparison.OrdinalIgnoreCase) || name.Equals("config.worktree", StringComparison.OrdinalIgnoreCase)
                        || name.Equals("AGENTS.md", StringComparison.OrdinalIgnoreCase) || name.Equals("SKILL.md", StringComparison.OrdinalIgnoreCase)
                        || name.StartsWith(".env", StringComparison.OrdinalIgnoreCase)
                        || name.Equals("auth.json", StringComparison.OrdinalIgnoreCase) || name.Equals("secrets.json", StringComparison.OrdinalIgnoreCase)
                        || new[] { ".key", ".pem", ".pfx", ".p12" }.Contains(entry.Extension, StringComparer.OrdinalIgnoreCase)) return false;
                    if ((entry.Attributes & FileAttributes.Directory) != 0) entries.Push(entry.FullName);
                }
            var git = System.IO.Path.Combine(root, ".git");
            if (Directory.Exists(System.IO.Path.Combine(git, "hooks")) && Directory.EnumerateFileSystemEntries(System.IO.Path.Combine(git, "hooks")).Any()) return false;
            var configFile = new FileInfo(System.IO.Path.Combine(git, "config"));
            if (!configFile.Exists || configFile.Length > 8192) return false;
            var config = File.ReadAllText(configFile.FullName);
            var section = "";
            foreach (var raw in config.Split('\n'))
            {
                var line = raw.Trim();
                if (line.Length == 0 || line.StartsWith('#') || line.StartsWith(';')) continue;
                if (line is "[core]" or "[remote \"origin\"]") { section = line; continue; }
                var separator = line.IndexOf('=');
                if (separator < 1) return false;
                var key = line[..separator].Trim();
                var value = line[(separator + 1)..].Trim();
                if (section == "[core]" && (key == "repositoryformatversion" && value == "0"
                    || key is "bare" or "filemode" or "logallrefupdates" or "ignorecase" && value is "true" or "false")) continue;
                if (section == "[remote \"origin\"]" && (key == "url" && value == definition.ExpectedOrigin
                    || key == "fetch" && value == "+refs/heads/*:refs/remotes/origin/*")) continue;
                return false;
            }
            if (config.Contains("include", StringComparison.OrdinalIgnoreCase) || config.Contains("hooksPath", StringComparison.OrdinalIgnoreCase)
                || config.Contains("sshCommand", StringComparison.OrdinalIgnoreCase) || config.Contains("filter", StringComparison.OrdinalIgnoreCase)
                || config.Contains("fsmonitor", StringComparison.OrdinalIgnoreCase)) return false;
            var sections = Regex.Matches(config, @"(?m)^\s*\[([^\]\r\n]+)\]\s*$", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
            if (sections.Any(s => s.Groups[1].Value is not ("core" or "remote \"origin\""))) return false;
            var urls = Regex.Matches(config, @"(?m)^\s*url\s*=\s*(\S+)\s*$", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
            return urls.Count == 1 && urls[0].Groups[1].Value == definition.ExpectedOrigin;
        }
        catch (Exception) { return false; }
    }
}

/// <summary>Explicit unresolved effective-policy/confidentiality/containment audit, not a bypassable configuration assertion.</summary>
internal interface ICodexIsolationPolicy
{
    CodexErrorCode Check(CodexWorkspaceDefinition workspace);
}

/// <summary>Production remains denied until a separately implemented and verified OS isolation design exists.</summary>
internal sealed class UnverifiedCodexIsolationPolicy : ICodexIsolationPolicy
{
    public CodexErrorCode Check(CodexWorkspaceDefinition workspace) => CodexErrorCode.IsolationUnverified;
}
