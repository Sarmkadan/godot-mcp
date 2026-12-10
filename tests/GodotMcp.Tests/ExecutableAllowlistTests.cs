using System.Security;
using GodotMcp.Core.Editor;
using Xunit;

namespace GodotMcp.Tests;

/// <summary>
/// Path identity rules of <see cref="ExecutableAllowlist"/>: exact case on Linux and symlinks resolved to their final target.
/// Symlink and case-sensitivity cases need a Linux host and are no-ops elsewhere.
/// </summary>
[Collection("ExecutableAllowlist")]
public sealed class ExecutableAllowlistTests : IDisposable
{
    private readonly string _tempRoot;

    public ExecutableAllowlistTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), "godot-mcp-allowlist-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempRoot);
    }

    public void Dispose()
    {
        ExecutableAllowlist.Initialize([]);

        try
        {
            if (Directory.Exists(_tempRoot))
            {
                Directory.Delete(_tempRoot, recursive: true);
            }
        }
        catch
        {
            // Ignore cleanup errors
        }
    }

    [Fact]
    public void Validate_DifferentCaseOfAllowlistedName_IsRejectedOnLinux()
    {
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        var godot = CreateFile("godot");
        var otherCase = CreateFile("GODOT");
        ExecutableAllowlist.Initialize([godot]);

        Assert.True(ExecutableAllowlist.IsAllowed(godot));
        Assert.False(ExecutableAllowlist.IsAllowed(otherCase));
        Assert.Throws<SecurityException>(() => ExecutableAllowlist.Validate(otherCase));
    }

    [Fact]
    public void Validate_SymlinkToAllowlistedBinary_IsAccepted()
    {
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        var godot = CreateFile("godot-real");
        var link = CreateSymlink("godot-link", "godot-real"); // relative target, resolved against the link's directory
        ExecutableAllowlist.Initialize([godot]);

        ExecutableAllowlist.Validate(link);
        Assert.True(ExecutableAllowlist.IsAllowed(link));
        Assert.Equal(godot, new GodotExecutable(link).Path);
    }

    [Fact]
    public void Validate_SymlinkToNonAllowlistedFile_IsRejected()
    {
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        var godot = CreateFile("godot-real");
        var other = CreateFile("other-binary");
        var link = CreateSymlink("godot-link", other);
        ExecutableAllowlist.Initialize([godot]);

        Assert.False(ExecutableAllowlist.IsAllowed(link));
        Assert.Throws<SecurityException>(() => ExecutableAllowlist.Validate(link));
        Assert.Throws<SecurityException>(() => _ = new GodotExecutable(link));
    }

    [Fact]
    public void Validate_SymlinkRepointedAfterInitialize_IsRejected()
    {
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        var godot = CreateFile("godot-real");
        var other = CreateFile("other-binary");
        var link = CreateSymlink("godot-link", godot);
        ExecutableAllowlist.Initialize([link]);
        ExecutableAllowlist.Validate(link);

        // Swap the link to a non-allowlisted target after startup.
        File.Delete(link);
        File.CreateSymbolicLink(link, other);

        Assert.Throws<SecurityException>(() => ExecutableAllowlist.Validate(link));
    }

    private string CreateFile(string name)
    {
        var path = Path.Combine(_tempRoot, name);
        File.WriteAllText(path, "");
        return path;
    }

    private string CreateSymlink(string name, string target)
    {
        var path = Path.Combine(_tempRoot, name);
        File.CreateSymbolicLink(path, target);
        return path;
    }
}
