using GodotMcp.Server;
using Xunit;

namespace GodotMcp.Tests;

public class ExecutableConfigTests
{
    private const string Godot = "/usr/bin/godot";

    [Fact]
    public void FromArgs_RootFirst_IsProjectRootAndAllowlistIsParsed()
    {
        var config = ExecutableConfig.FromArgs(["/my/project", $"--allowlist-executable={Godot}"]);

        Assert.Equal("/my/project", config.ProjectRoot);
        Assert.Equal([Godot], config.AllowedExecutables);
    }

    [Fact]
    public void FromArgs_RootLast_IsProjectRootAndAllowlistIsParsed()
    {
        var config = ExecutableConfig.FromArgs([$"--allowlist-executable={Godot}", "/my/project"]);

        Assert.Equal("/my/project", config.ProjectRoot);
        Assert.Equal([Godot], config.AllowedExecutables);
    }

    [Fact]
    public void FromArgs_RootAbsent_ProjectRootIsNull()
    {
        var config = ExecutableConfig.FromArgs([$"--allowlist-executable={Godot}"]);

        Assert.Null(config.ProjectRoot);
        Assert.Equal([Godot], config.AllowedExecutables);
    }

    [Fact]
    public void FromArgs_SeparatedAllowlistValue_IsNotProjectRoot()
    {
        var config = ExecutableConfig.FromArgs(["--allowlist-executable", Godot, "/my/project"]);

        Assert.Equal("/my/project", config.ProjectRoot);
        Assert.Equal([Godot], config.AllowedExecutables);
    }

    [Fact]
    public void FromArgs_HeadlessRunnerSwitch_IsNotProjectRoot()
    {
        var config = ExecutableConfig.FromArgs(["--HeadlessRunner:TimeoutSeconds=5", "/my/project"]);

        Assert.Equal("/my/project", config.ProjectRoot);
        Assert.Empty(config.AllowedExecutables);
    }

    [Fact]
    public void FromArgs_HeadlessRunnerSwitchOnly_ProjectRootIsNull()
    {
        var config = ExecutableConfig.FromArgs(["--HeadlessRunner:TimeoutSeconds=5"]);

        Assert.Null(config.ProjectRoot);
    }

    [Fact]
    public void FromArgs_SeparatedConfigValue_IsNotProjectRoot()
    {
        var config = ExecutableConfig.FromArgs(["--HeadlessRunner:TimeoutSeconds", "5", "/my/project"]);

        Assert.Equal("/my/project", config.ProjectRoot);
    }
}
