using Lumos.Windows.Applications;

namespace Lumos.Tests;

/// <summary>Unit tests for ApplicationRegistry loading, lookup, and allowlist enforcement.</summary>
public sealed class ApplicationRegistryTests
{
    private static readonly string FakeExe = Path.Combine(Path.GetTempPath(), "lumos-test-fake.exe");
    private static readonly string FakeExeJson = FakeExe.Replace("\\", "\\\\");

    private static string MakeJson(string id, string displayName, string? exe = null, string[]? ops = null)
    {
        var exePath = exe ?? FakeExe.Replace("\\", "\\\\");
        var operations = ops is null ? "\"launch\",\"close\"" : string.Join(",", ops.Select(o => $"\"{o}\""));
        return $$"""
        {
            "applications": [
                {
                    "id": "{{id}}",
                    "displayName": "{{displayName}}",
                    "executablePaths": ["{{exePath}}"],
                    "supportedOperations": [{{operations}}],
                    "launchPermissionLevel": "L2Controlled",
                    "closePermissionLevel": "L3Sensitive",
                    "approvedArgTemplates": []
                }
            ]
        }
        """;
    }

    [Fact]
    public async Task EmptyRegistryHasNoApps()
    {
        var registry = await ApplicationRegistry.LoadAsync(null);
        Assert.Empty(registry.GetAll());
    }

    [Fact]
    public async Task LoadsFromJsonFile()
    {
        var file = Path.GetTempFileName();
        try
        {
            await File.WriteAllTextAsync(file, MakeJson("notepad", "Notepad"));
            var registry = await ApplicationRegistry.LoadAsync(file);
            Assert.Single(registry.GetAll());
            Assert.True(registry.Contains("notepad"));
            Assert.Equal("Notepad", registry.Get("notepad")?.DisplayName);
        }
        finally { File.Delete(file); }
    }

    [Fact]
    public async Task LookupIsCaseInsensitive()
    {
        var file = Path.GetTempFileName();
        try
        {
            await File.WriteAllTextAsync(file, MakeJson("Notepad", "Notepad"));
            var registry = await ApplicationRegistry.LoadAsync(file);
            Assert.True(registry.Contains("notepad"));
            Assert.True(registry.Contains("NOTEPAD"));
            Assert.NotNull(registry.Get("NOTEPAD"));
        }
        finally { File.Delete(file); }
    }

    [Fact]
    public async Task MissingFileReturnsEmptyRegistry()
    {
        var registry = await ApplicationRegistry.LoadAsync("/nonexistent/path/that/does/not/exist.json");
        Assert.Empty(registry.GetAll());
    }

    [Fact]
    public async Task ResolveExecutableReturnsFirstExistingPath()
    {
        // Use the actual dotnet process as the "existing" path.
        var actualExe = Environment.ProcessPath;
        if (actualExe is null || !File.Exists(actualExe))
        {
            // Skip on platforms where ProcessPath is unavailable.
            return;
        }
        var actualExeJson = actualExe.Replace("\\", "\\\\");
        var json = $$"""{"applications":[{"id":"app1","displayName":"App","executablePaths":["/nonexistent_first.exe","{{actualExeJson}}"],"supportedOperations":["launch"],"launchPermissionLevel":"L2Controlled","closePermissionLevel":"L3Sensitive","approvedArgTemplates":[]}]}""";
        var file = Path.GetTempFileName();
        try
        {
            await File.WriteAllTextAsync(file, json);
            var registry = await ApplicationRegistry.LoadAsync(file);
            var resolved = registry.ResolveExecutable("app1");
            Assert.Equal(actualExe, resolved);
        }
        finally { File.Delete(file); }
    }

    [Fact]
    public async Task ResolveExecutableReturnsNullWhenNoneExist()
    {
        var json = """{"applications":[{"id":"app1","displayName":"App","executablePaths":["/absolute/nonexistent1.exe","/absolute/nonexistent2.exe"],"supportedOperations":["launch"],"launchPermissionLevel":"L2Controlled","closePermissionLevel":"L3Sensitive","approvedArgTemplates":[]}]}""";
        var file = Path.GetTempFileName();
        try
        {
            await File.WriteAllTextAsync(file, json);
            var registry = await ApplicationRegistry.LoadAsync(file);
            Assert.Null(registry.ResolveExecutable("app1"));
        }
        finally { File.Delete(file); }
    }

    [Fact]
    public async Task UnknownAppGetReturnsNull()
    {
        var registry = await ApplicationRegistry.LoadAsync(null);
        Assert.Null(registry.Get("unknown"));
    }

    [Fact]
    public async Task UnknownAppContainsReturnsFalse()
    {
        var registry = await ApplicationRegistry.LoadAsync(null);
        Assert.False(registry.Contains("unknown"));
    }

    [Fact]
    public async Task InvalidEntriesAreFilteredOut()
    {
        // Entry with empty ID is invalid and should be filtered.
        const string json = """{"applications":[{"id":"","displayName":"No ID","executablePaths":["/path/app.exe"],"supportedOperations":["launch"],"launchPermissionLevel":"L2Controlled","closePermissionLevel":"L3Sensitive","approvedArgTemplates":[]}]}""";
        var file = Path.GetTempFileName();
        try
        {
            await File.WriteAllTextAsync(file, json);
            var registry = await ApplicationRegistry.LoadAsync(file);
            Assert.Empty(registry.GetAll());
        }
        finally { File.Delete(file); }
    }
}
