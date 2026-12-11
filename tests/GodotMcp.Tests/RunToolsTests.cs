using System.Security;
using GodotMcp.Core.Editor;
using GodotMcp.Server;
using GodotMcp.Server.Tools;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace GodotMcp.Tests;

/// <summary>
/// <see cref="RunTools"/> honours <see cref="HeadlessRunnerOptions"/>: the configured GodotPath must pass the allowlist,
/// and run timeouts default to and are capped by HeadlessRunner:TimeoutSeconds. The timeout cases launch a POSIX
/// shell script that sleeps far longer than the configured timeout, so they only pass when the timeout is applied.
/// </summary>
[Collection("ExecutableAllowlist")]
public sealed class RunToolsTests : IDisposable
{
    private const string SleepScript = """
        #!/bin/sh
        sleep 30
        """;

    private readonly string _tempRoot;
    private readonly string _projectRoot;
    private readonly string _fakeGodot;
    private readonly string _unlistedGodot;
    private readonly string _recordingGodot;
    private readonly string _argsFile;

    public RunToolsTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), "godot-mcp-runtools-tests-" + Guid.NewGuid().ToString("N"));
        _projectRoot = Path.Combine(_tempRoot, "game");
        Directory.CreateDirectory(_projectRoot);
        File.WriteAllText(Path.Combine(_projectRoot, "project.godot"), "config_version=5\n");

        _fakeGodot = Path.Combine(_tempRoot, "fake-godot.sh");
        _unlistedGodot = Path.Combine(_tempRoot, "not-allowlisted");
        _recordingGodot = Path.Combine(_tempRoot, "recording-godot.sh");
        _argsFile = Path.Combine(_tempRoot, "args.txt");
        File.WriteAllText(_fakeGodot, OperatingSystem.IsWindows() ? "" : SleepScript.Replace("\r\n", "\n"));
        File.WriteAllText(_unlistedGodot, "");
        File.WriteAllText(_recordingGodot, OperatingSystem.IsWindows() ? "" : RecordArgsScript(_argsFile));
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(_fakeGodot, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            File.SetUnixFileMode(_unlistedGodot, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            File.SetUnixFileMode(_recordingGodot, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    /// <summary>
    /// A shell script that writes its arguments, one per line, to <paramref name="argsFile"/> and exits at once.
    /// </summary>
    private static string RecordArgsScript(string argsFile) => $"#!/bin/sh\nprintf '%s\\n' \"$@\" > '{argsFile}'\n";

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
    public async Task RunHeadless_GodotPathNotAllowlisted_ThrowsSecurityException()
    {
        ExecutableAllowlist.Initialize([_fakeGodot]);
        var tools = CreateTools(_unlistedGodot, timeoutSeconds: 1);

        await Assert.ThrowsAsync<SecurityException>(() => tools.RunHeadless());
    }

    [Fact]
    public async Task ImportResources_GodotPathNotAllowlisted_ThrowsSecurityException()
    {
        ExecutableAllowlist.Initialize([_fakeGodot]);
        var tools = CreateTools(_unlistedGodot, timeoutSeconds: 1);

        await Assert.ThrowsAsync<SecurityException>(() => tools.ImportResources());
    }

    [Fact]
    public async Task BinaryInfo_GodotPathNotAllowlisted_ThrowsSecurityException()
    {
        ExecutableAllowlist.Initialize([_fakeGodot]);
        var tools = CreateTools(_unlistedGodot, timeoutSeconds: 1);

        await Assert.ThrowsAsync<SecurityException>(() => tools.BinaryInfo(CancellationToken.None));
    }

    [Fact]
    public async Task RunHeadless_WithoutRequestedTimeout_UsesConfiguredTimeout()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        ExecutableAllowlist.Initialize([_fakeGodot]);
        var tools = CreateTools(_fakeGodot, timeoutSeconds: 1);

        var result = await tools.RunHeadless();

        Assert.True(result.TimedOut);
        Assert.True(result.DurationSeconds < 20);
    }

    [Fact]
    public async Task RunHeadless_RequestedTimeoutAboveConfiguredMaximum_IsCappedAtConfiguredTimeout()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        ExecutableAllowlist.Initialize([_fakeGodot]);
        var tools = CreateTools(_fakeGodot, timeoutSeconds: 1);

        var result = await tools.RunHeadless(timeoutSeconds: 600);

        Assert.True(result.TimedOut);
        Assert.True(result.DurationSeconds < 20);
    }

    [Fact]
    public async Task ImportResources_UsesConfiguredTimeout()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        ExecutableAllowlist.Initialize([_fakeGodot]);
        var tools = CreateTools(_fakeGodot, timeoutSeconds: 1);

        var result = await tools.ImportResources();

        Assert.True(result.TimedOut);
        Assert.True(result.DurationSeconds < 20);
    }

    [Fact]
    public async Task RunHeadless_QuitAfterFrames_AppendsQuitAfterArgument()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        ExecutableAllowlist.Initialize([_recordingGodot]);
        var tools = CreateTools(_recordingGodot, timeoutSeconds: 10);

        var result = await tools.RunHeadless(quitAfterFrames: 600);

        Assert.True(result.Succeeded);
        Assert.Equal(
            ["--headless", "--path", Path.GetFullPath(_projectRoot), "--quit-after", "600"],
            File.ReadAllLines(_argsFile));
    }

    [Fact]
    public async Task RunHeadless_WithoutQuitAfterFrames_OmitsQuitAfterArgument()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        ExecutableAllowlist.Initialize([_recordingGodot]);
        var tools = CreateTools(_recordingGodot, timeoutSeconds: 10);

        await tools.RunHeadless();

        Assert.DoesNotContain("--quit-after", File.ReadAllLines(_argsFile));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(100_001)]
    public async Task RunHeadless_QuitAfterFramesOutOfRange_ThrowsBeforeLaunch(int frames)
    {
        ExecutableAllowlist.Initialize([_recordingGodot]);
        var tools = CreateTools(_recordingGodot, timeoutSeconds: 10);

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => tools.RunHeadless(quitAfterFrames: frames));
        Assert.False(File.Exists(_argsFile));
    }

    [Fact]
    public async Task RunScript_RunsScriptAsScriptArgument()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        Directory.CreateDirectory(Path.Combine(_projectRoot, "tools"));
        File.WriteAllText(Path.Combine(_projectRoot, "tools", "smoke.gd"), "extends SceneTree\n");
        ExecutableAllowlist.Initialize([_recordingGodot]);
        var tools = CreateTools(_recordingGodot, timeoutSeconds: 10);

        var result = await tools.RunScript("res://tools/smoke.gd");

        Assert.True(result.Succeeded);
        Assert.Equal(
            ["--headless", "--path", Path.GetFullPath(_projectRoot), "--script", "res://tools/smoke.gd"],
            File.ReadAllLines(_argsFile));
    }

    [Theory]
    [InlineData("res://../outside.gd")]
    [InlineData("res://tools/../../outside.gd")]
    public async Task RunScript_PathOutsideProject_ThrowsBeforeLaunch(string scriptPath)
    {
        // The file exists next to the project, so only the containment check can reject it.
        File.WriteAllText(Path.Combine(_tempRoot, "outside.gd"), "extends SceneTree\n");
        ExecutableAllowlist.Initialize([_recordingGodot]);
        var tools = CreateTools(_recordingGodot, timeoutSeconds: 10);

        await Assert.ThrowsAsync<ArgumentException>(() => tools.RunScript(scriptPath));
        Assert.False(File.Exists(_argsFile));
    }

    [Theory]
    [InlineData("tools/smoke.gd")]
    [InlineData("/etc/passwd")]
    [InlineData("")]
    public async Task RunScript_PathNotResPrefixed_ThrowsBeforeLaunch(string scriptPath)
    {
        ExecutableAllowlist.Initialize([_recordingGodot]);
        var tools = CreateTools(_recordingGodot, timeoutSeconds: 10);

        await Assert.ThrowsAsync<ArgumentException>(() => tools.RunScript(scriptPath));
        Assert.False(File.Exists(_argsFile));
    }

    [Fact]
    public async Task RunScript_MissingScript_ThrowsFileNotFound()
    {
        ExecutableAllowlist.Initialize([_recordingGodot]);
        var tools = CreateTools(_recordingGodot, timeoutSeconds: 10);

        await Assert.ThrowsAsync<FileNotFoundException>(() => tools.RunScript("res://missing.gd"));
        Assert.False(File.Exists(_argsFile));
    }

    private RunTools CreateTools(string godotPath, int timeoutSeconds)
    {
        var options = Options.Create(new HeadlessRunnerOptions
        {
            GodotPath = godotPath,
            TimeoutSeconds = timeoutSeconds
        });
        return new RunTools(new ProjectLocator(_projectRoot), options, NullLogger<RunTools>.Instance);
    }
}
