using GodotMcp.Core.Editor;
using GodotMcp.Core.Project;
using Xunit;

namespace GodotMcp.Tests;

/// <summary>
/// Scene and script path validation before a headless run. No Godot process is started:
/// every case either throws before launch or returns from validation.
/// </summary>
[Collection("ExecutableAllowlist")]
public sealed class GodotExecutableScenePathTests : IDisposable
{
    private readonly string _tempRoot;
    private readonly string _projectRoot;
    private readonly string _siblingRoot;
    private readonly GodotExecutable _executable;

    public GodotExecutableScenePathTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), "godot-mcp-scenepath-tests-" + Guid.NewGuid().ToString("N"));
        _projectRoot = Path.Combine(_tempRoot, "game");
        _siblingRoot = Path.Combine(_tempRoot, "game2");
        Directory.CreateDirectory(Path.Combine(_projectRoot, "scenes"));
        Directory.CreateDirectory(_siblingRoot);

        File.WriteAllText(Path.Combine(_projectRoot, "main.tscn"), "[gd_scene format=3]\n");
        File.WriteAllText(Path.Combine(_projectRoot, "scenes", "level.tscn"), "[gd_scene format=3]\n");
        File.WriteAllText(Path.Combine(_siblingRoot, "x.tscn"), "[gd_scene format=3]\n");

        // The executable only has to exist to pass the allowlist; it is never launched here.
        var fakeGodot = Path.Combine(_tempRoot, "godot-fake");
        File.WriteAllText(fakeGodot, "");
        ExecutableAllowlist.Initialize([fakeGodot]);
        _executable = new GodotExecutable(fakeGodot);
    }

    public void Dispose()
    {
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
    public void ValidateScenePath_ResPathToExistingScene_IsAccepted()
    {
        _executable.ValidateScenePath("res://main.tscn", _projectRoot);
    }

    [Fact]
    public void ValidateScenePath_ProjectRelativePathToExistingScene_IsAccepted()
    {
        _executable.ValidateScenePath("scenes/level.tscn", _projectRoot);
    }

    [Fact]
    public void ValidateScenePath_SiblingPrefixDirectoryViaTraversal_IsRejected()
    {
        Assert.Throws<ArgumentException>(() => _executable.ValidateScenePath("../game2/x.tscn", _projectRoot));
        Assert.Throws<ArgumentException>(() => _executable.ValidateScenePath("res://../game2/x.tscn", _projectRoot));
    }

    [Fact]
    public void ValidateScenePath_SiblingPrefixDirectoryByAbsolutePath_IsRejected()
    {
        var siblingScene = Path.Combine(_siblingRoot, "x.tscn");

        Assert.Throws<ArgumentException>(() => _executable.ValidateScenePath(siblingScene, _projectRoot));
    }

    [Fact]
    public void ValidateScenePath_MissingScene_ThrowsFileNotFound()
    {
        Assert.Throws<FileNotFoundException>(() => _executable.ValidateScenePath("res://missing.tscn", _projectRoot));
    }

    [Fact]
    public async Task RunProjectAsync_MissingScene_ThrowsFileNotFoundBeforeLaunch()
    {
        var runner = new HeadlessRunner(new GodotProject(_projectRoot), _executable);

        await Assert.ThrowsAsync<FileNotFoundException>(() => runner.RunProjectAsync("res://missing.tscn"));
    }

    [Fact]
    public async Task RunScriptAsync_MissingScript_ThrowsFileNotFoundBeforeLaunch()
    {
        var runner = new HeadlessRunner(new GodotProject(_projectRoot), _executable);

        await Assert.ThrowsAsync<FileNotFoundException>(() => runner.RunScriptAsync("res://missing.gd"));
    }
}
