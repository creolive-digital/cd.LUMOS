using Lumos.Windows.Files;

namespace Lumos.Tests;

/// <summary>Unit tests for PathValidator — directory traversal, injection, and sensitivity guards.</summary>
public sealed class PathValidatorTests
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "lumos-test-workspace-" + Guid.NewGuid().ToString("N"));

    public PathValidatorTests() => Directory.CreateDirectory(_root);

    // --- Happy path ---

    [Fact]
    public void ValidRelativePathReturnsCanonical()
    {
        var result = PathValidator.Validate("file.txt", _root);
        Assert.Equal(Path.Combine(_root, "file.txt"), result);
    }

    [Fact]
    public void ValidSubdirectoryPathReturnsCanonical()
    {
        var result = PathValidator.Validate("sub/file.txt", _root);
        Assert.Equal(Path.Combine(_root, "sub", "file.txt"), result);
    }

    // --- Traversal attacks ---

    [Fact]
    public void DotDotTraversalThrows()
    {
        var ex = Assert.Throws<PathValidationException>(() => PathValidator.Validate("../secret.txt", _root));
        Assert.Contains("traversal", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void DeepDotDotTraversalThrows()
    {
        var ex = Assert.Throws<PathValidationException>(() => PathValidator.Validate("sub/../../secret.txt", _root));
        Assert.Contains("traversal", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void AbsolutePathThrows()
    {
        var ex = Assert.Throws<PathValidationException>(() => PathValidator.Validate(@"C:\Windows\System32\cmd.exe", _root));
        Assert.Contains("Absolute", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void UncPathThrows()
    {
        var ex = Assert.Throws<PathValidationException>(() => PathValidator.Validate(@"\\server\share\file.txt", _root));
        Assert.Contains("Absolute", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void NullBytesThrow()
    {
        var ex = Assert.Throws<PathValidationException>(() => PathValidator.Validate("file\0.txt", _root));
        Assert.Contains("disallowed", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void AlternateDataStreamThrows()
    {
        var ex = Assert.Throws<PathValidationException>(() => PathValidator.Validate("file.txt:ads", _root));
        Assert.Contains("disallowed", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void EmptyPathThrows()
    {
        Assert.Throws<PathValidationException>(() => PathValidator.Validate("", _root));
    }

    [Fact]
    public void WhitespacePathThrows()
    {
        Assert.Throws<PathValidationException>(() => PathValidator.Validate("   ", _root));
    }

    // --- Extension checks ---

    [Theory]
    [InlineData(".txt", true)]
    [InlineData(".TXT", true)]
    [InlineData(".md", true)]
    [InlineData(".exe", false)]
    [InlineData(".bat", false)]
    public void ExtensionCheckRespectsCaseSensitivity(string ext, bool expected)
    {
        var allowed = new[] { ".txt", ".md", ".json" };
        var path = "file" + ext;
        Assert.Equal(expected, PathValidator.IsExtensionAllowed(path, allowed));
    }

    [Fact]
    public void EmptyExtensionListAllowsAll()
    {
        Assert.True(PathValidator.IsExtensionAllowed("file.exe", []));
    }

    // --- Exclusion patterns ---

    [Theory]
    [InlineData("*.tmp", "cache.tmp", true)]
    [InlineData("*.tmp", "cache.txt", false)]
    [InlineData("*secret*", "my-secret-key", true)]
    [InlineData("*secret*", "public-key", false)]
    [InlineData("thumbs.db", "thumbs.db", true)]
    [InlineData("thumbs.db", "Thumbs.db", true)]  // case-insensitive
    [InlineData("thumbs.db", "other.db", false)]
    public void ExclusionPatternMatching(string pattern, string fileName, bool expected)
    {
        Assert.Equal(expected, PathValidator.IsExcluded(fileName, [pattern]));
    }

    [Fact]
    public void EmptyExclusionListExcludesNothing()
    {
        Assert.False(PathValidator.IsExcluded("secret.txt", []));
    }
}
