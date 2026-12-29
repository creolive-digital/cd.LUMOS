using System.Xml.Linq;

namespace Lumos.Tests;

/// <summary>Guards the foundation's allowed project dependency directions.</summary>
public sealed class ProjectStructureTests
{
    /// <summary>Checks each project references exactly the permitted local projects.</summary>
    /// <param name="projectPath">Repository-relative project file under test.</param>
    /// <param name="expectedReferences">Permitted repository-relative project files.</param>
    /// <remarks>
    /// Reads only checkout metadata; requires source files beside the build tree.
    /// Missing or malformed files and unexpected dependencies fail the test.
    /// Paths are fixed by the theory data, never supplied by remote input.
    /// </remarks>
    [Theory]
    [InlineData("src/Lumos.Contracts/Lumos.Contracts.csproj", new string[] { })]
    [InlineData("src/Lumos.Desktop/Lumos.Desktop.csproj", new string[] { })]
    [InlineData("src/Lumos.Mobile/Lumos.Mobile.csproj", new string[] { })]
    [InlineData("src/Lumos.Persistence/Lumos.Persistence.csproj", new[] { "src/Lumos.Contracts/Lumos.Contracts.csproj" })]
    [InlineData("src/Lumos.Cloud/Lumos.Cloud.csproj", new[] { "src/Lumos.Contracts/Lumos.Contracts.csproj", "src/Lumos.Brain/Lumos.Brain.csproj", "src/Lumos.Persistence/Lumos.Persistence.csproj" })]
    [InlineData("src/Lumos.Windows/Lumos.Windows.csproj", new[] { "src/Lumos.Contracts/Lumos.Contracts.csproj", "src/Lumos.Persistence/Lumos.Persistence.csproj" })]
    [InlineData("src/Lumos.Agent/Lumos.Agent.csproj", new[] { "src/Lumos.Contracts/Lumos.Contracts.csproj", "src/Lumos.Windows/Lumos.Windows.csproj" })]
    [InlineData("src/Lumos.Brain/Lumos.Brain.csproj", new[] { "src/Lumos.Contracts/Lumos.Contracts.csproj", "src/Lumos.Persistence/Lumos.Persistence.csproj" })]
    [InlineData("tools/Lumos.GeminiVerify/Lumos.GeminiVerify.csproj", new[] { "src/Lumos.Brain/Lumos.Brain.csproj" })]
    [InlineData("tests/Lumos.Tests/Lumos.Tests.csproj", new[]
    {
        "src/Lumos.Cloud/Lumos.Cloud.csproj",
        "src/Lumos.Agent/Lumos.Agent.csproj",
        "src/Lumos.Brain/Lumos.Brain.csproj",
        "src/Lumos.Contracts/Lumos.Contracts.csproj",
        "src/Lumos.Persistence/Lumos.Persistence.csproj",
        "src/Lumos.Windows/Lumos.Windows.csproj"
    })]
    public void ProjectReferencesRespectLayerBoundaries(string projectPath, string[] expectedReferences)
    {
        var repositoryRoot = FindRepositoryRoot();
        var projectFile = Path.GetFullPath(projectPath, repositoryRoot);
        var projectDirectory = Path.GetDirectoryName(projectFile)!;
        var project = XDocument.Load(projectFile);

        var actual = project.Descendants("ProjectReference")
            .Select(reference =>
            {
                var include = reference.Attribute("Include")?.Value;
                Assert.False(string.IsNullOrWhiteSpace(include), $"Missing reference path in {projectPath}.");
                return Path.GetFullPath(include!, projectDirectory);
            })
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var expected = expectedReferences
            .Select(reference => Path.GetFullPath(reference, repositoryRoot))
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        Assert.Equal(expected, actual, StringComparer.OrdinalIgnoreCase);
    }

    // Start at the compiled test assembly so discovery does not depend on the shell's directory.
    private static string FindRepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory);
             directory is not null;
             directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "Lumos.slnx")))
            {
                return directory.FullName;
            }
        }

        throw new DirectoryNotFoundException("Lumos.slnx must be present above the test build directory.");
    }
}
