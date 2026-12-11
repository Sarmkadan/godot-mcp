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

    public RunToolsTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), "godot-mcp-runtools-tests-" + Guid.NewGuid().ToString("N"));
        _projectRoot = Path.Combine(_tempRoot, "game");
        Directory.CreateDirectory(_projectRoot);
        File.WriteAllText(Path.Combine(_projectRoot, "project.godot"), "config_version=5\n");

        _fakeGodot = Path.Combine(_tempRoot, "fake-godot.sh");
        _unlistedGodot = Path.Combine(_tempRoot, "not-allowlisted");
        File.WriteAllText(_fakeGodot, OperatingSystem.IsWindows() ? "" : SleepScript.Replace("\r\n", "\n"));
        File.WriteAllText(_unlistedGodot, "");
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(_fakeGodot, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            File.SetUnixFileMode(_unlistedGodot, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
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
