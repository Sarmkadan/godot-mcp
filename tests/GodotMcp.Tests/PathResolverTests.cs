using GodotMcp.Core.Project;
using Xunit;

namespace GodotMcp.Tests;

public sealed class PathResolverTests : IDisposable
{
    private readonly string _tempDir;
    private readonly PathResolver _resolver;

    public PathResolverTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
        Directory.CreateDirectory(_tempDir);
        _resolver = new PathResolver(_tempDir);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_tempDir, true);
        }
        catch
        {
            // Best effort cleanup
        }
    }

    [Fact]
    public void Resolve_ResPath_ReturnsAbsolutePathWithinProject()
    {
        // Arrange
        var subDir = Path.Combine(_tempDir, "scripts");
        Directory.CreateDirectory(subDir);
        var resPath = "res://scripts/player.gd";

        // Act
        var absolutePath = _resolver.Resolve(resPath);

        // Assert
        Assert.StartsWith(_tempDir, absolutePath);
        Assert.EndsWith("scripts/player.gd", absolutePath.Replace('\\', '/'));
        Assert.Contains("scripts", absolutePath);
    }

    [Fact]
    public void Resolve_PathWithParentDirectory_ThrowsArgumentException()
    {
        // Arrange
        var maliciousPath = "res://scripts/../../../etc/passwd";

        // Act & Assert
        var exception = Assert.Throws<ArgumentException>(() => _resolver.Resolve(maliciousPath));
        Assert.Contains("outside the project root", exception.Message);
        Assert.Contains("traversal", exception.Message);
    }

    [Fact]
    public void Resolve_PathWithDoubleDots_ThrowsArgumentException()
    {
        // Arrange
        var maliciousPath = "res://../scripts/player.gd";

        // Act & Assert
        var exception = Assert.Throws<ArgumentException>(() => _resolver.Resolve(maliciousPath));
        Assert.Contains("outside the project root", exception.Message);
    }

    [Fact]
    public void Resolve_AbsolutePathOutsideProject_ThrowsArgumentException()
    {
        // Arrange
        var absolutePath = "/etc/passwd";

        // Act & Assert
        var exception = Assert.Throws<ArgumentException>(() => _resolver.Resolve(absolutePath));
        Assert.Contains("outside the project root", exception.Message);
    }

    [Fact]
    public void Resolve_EmptyPath_ThrowsArgumentException()
    {
        // Arrange
        var emptyPath = "";

        // Act & Assert
        Assert.Throws<ArgumentException>(() => _resolver.Resolve(emptyPath));
    }

    [Fact]
    public void Resolve_NullPath_ThrowsArgumentNullException()
    {
        // Arrange
        string? nullPath = null;

        // Act & Assert
        // Null is passed on purpose to exercise the guard; the "!" silences CS8604 for this call only.
        Assert.Throws<ArgumentNullException>(() => _resolver.Resolve(nullPath!));
    }

    [Fact]
    public void ToResPath_AbsolutePathWithinProject_ReturnsResPath()
    {
        // Arrange
        var subDir = Path.Combine(_tempDir, "scripts");
        Directory.CreateDirectory(subDir);
        var absolutePath = Path.Combine(subDir, "player.gd");
        File.WriteAllText(absolutePath, "# test");

        // Act
        var resPath = _resolver.ToResPath(absolutePath);

        // Assert
        Assert.Equal("res://scripts/player.gd", resPath);

        // Cleanup
        File.Delete(absolutePath);
    }

    [Fact]
    public void ToResPath_PathOutsideProject_ThrowsArgumentException()
    {
        // Arrange
        var outsidePath = Path.Combine(Path.GetTempPath(), "outside", "file.txt");
        Directory.CreateDirectory(Path.GetDirectoryName(outsidePath)!);
        File.WriteAllText(outsidePath, "test");

        // Act & Assert
        var exception = Assert.Throws<ArgumentException>(() => _resolver.ToResPath(outsidePath));
        Assert.Contains("outside the project root", exception.Message);

        // Cleanup
        File.Delete(outsidePath);
        Directory.Delete(Path.GetDirectoryName(outsidePath)!);
    }

    [Fact]
    public void IsPathSafe_MaliciousPaths_ReturnsFalse()
    {
        // Arrange
        var maliciousPaths = new[] { "res://scripts/../../../etc/passwd", "../../../etc/passwd",
                                   "res://../scripts/player.gd", "scripts/../../player.gd",
                                   "/etc/passwd" };

        // Act & Assert
        foreach (var path in maliciousPaths)
        {
            Assert.False(_resolver.IsPathSafe(path));
        }
    }

    [Fact]
    public void RootPath_ReturnsProjectRoot()
    {
        // Act
        var rootPath = _resolver.RootPath;

        // Assert
        Assert.Equal(_tempDir, rootPath);
        Assert.StartsWith(_tempDir, rootPath);
    }

    [Fact]
    public void Resolve_AbsoluteSiblingPrefixDirectory_ThrowsArgumentException()
    {
        // Arrange: "<root>2" shares the root as a string prefix but is a different directory
        var siblingPath = Path.Combine(_tempDir + "2", "a.tscn");

        // Act & Assert
        var exception = Assert.Throws<ArgumentException>(() => _resolver.Resolve(siblingPath));
        Assert.Contains("outside the project root", exception.Message);
    }

    [Fact]
    public void Resolve_ResPathEscapingAfterNestedParent_ThrowsArgumentException()
    {
        // Arrange
        var maliciousPath = "res://a/../../x";

        // Act & Assert
        var exception = Assert.Throws<ArgumentException>(() => _resolver.Resolve(maliciousPath));
        Assert.Contains("outside the project root", exception.Message);
    }

    [Fact]
    public void Resolve_BackslashTraversal_ThrowsArgumentException()
    {
        // Arrange: backslashes are treated as separators, so this is the same as res://../x
        var maliciousPath = "res://..\\x";

        // Act & Assert
        var exception = Assert.Throws<ArgumentException>(() => _resolver.Resolve(maliciousPath));
        Assert.Contains("outside the project root", exception.Message);
    }

    [Fact]
    public void Resolve_ResRootAlone_ReturnsProjectRoot()
    {
        // Act
        var absolutePath = _resolver.Resolve("res://");

        // Assert
        Assert.Equal(_tempDir, absolutePath);
    }

    [Fact]
    public void ToResPath_ProjectRootItself_ReturnsResRoot()
    {
        // Act
        var resPath = _resolver.ToResPath(_tempDir);

        // Assert
        Assert.Equal("res://", resPath);
    }

    [Fact]
    public void Resolve_RootWithTrailingSeparator_ResolvesInsideRoot()
    {
        // Arrange
        var resolver = new PathResolver(_tempDir + Path.DirectorySeparatorChar);
        var siblingPath = Path.Combine(_tempDir + "2", "a.tscn");

        // Act
        var absolutePath = resolver.Resolve("res://scripts/player.gd");

        // Assert
        Assert.Equal(Path.Combine(_tempDir, "scripts", "player.gd"), absolutePath);
        Assert.Equal("res://", resolver.ToResPath(_tempDir));
        Assert.Throws<ArgumentException>(() => resolver.Resolve(siblingPath));
    }

    [Theory]
    [InlineData("a/..")]
    [InlineData("res://a/..")]
    [InlineData("..")]
    [InlineData("res://..")]
    public void IsPathSafe_TrailingParentSegment_ReturnsFalse(string path)
    {
        // Act & Assert
        Assert.False(_resolver.IsPathSafe(path));
        Assert.False(PathResolver.IsTraversalFree(path));
    }
}