using System.Diagnostics;
using System.Security;
using GodotMcp.Core.Editor;
using Xunit;

namespace GodotMcp.Tests;

/// <summary>
/// Process launch, output capture, exit codes, timeout and cancellation through <see cref="GodotExecutable"/>,
/// plus the allowlist checks that guard it. A small POSIX shell script stands in for Godot and is allowlisted like a real binary.
/// The process cases are no-ops on Windows; the allowlist cases run everywhere.
/// </summary>
[Collection("ExecutableAllowlist")]
public sealed class GodotExecutableProcessTests : IDisposable
{
    private const string Script = """
        #!/bin/sh
        case "$1" in
          ok)
            echo "out-line"
            echo "err-line" 1>&2
            ;;
          fail)
            echo "boom" 1>&2
            exit 3
            ;;
          hang)
            # The grandchild writes the marker only if the tree kill did not reach it.
            (sleep 2; echo leaked > "$2") &
            sleep 30
            ;;
        esac
        """;

    private readonly string _tempRoot;
    private readonly string _fakeGodot;
    private readonly string _unlistedPath;
    private readonly string _leakMarker;
    private readonly string? _originalGodotBin;
    private readonly GodotExecutable _executable;

    public GodotExecutableProcessTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), "godot-mcp-process-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempRoot);

        _fakeGodot = Path.Combine(_tempRoot, "fake-godot.sh");
        _unlistedPath = Path.Combine(_tempRoot, "not-allowlisted");
        _leakMarker = Path.Combine(_tempRoot, "leaked.txt");
        File.WriteAllText(_unlistedPath, "");

        File.WriteAllText(_fakeGodot, OperatingSystem.IsWindows() ? "" : Script.Replace("\r\n", "\n"));
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(_fakeGodot, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        _originalGodotBin = Environment.GetEnvironmentVariable("GODOT_BIN");
        ExecutableAllowlist.Initialize([_fakeGodot]);
        _executable = new GodotExecutable(_fakeGodot);
    }

    public void Dispose()
    {
        ExecutableAllowlist.Initialize([]);
        Environment.SetEnvironmentVariable("GODOT_BIN", _originalGodotBin);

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
    public async Task RunAsync_SuccessfulRun_CapturesStdoutAndStderrSeparately()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var result = await _executable.RunAsync(["ok"], _tempRoot, TimeSpan.FromSeconds(10));

        Assert.True(result.Succeeded);
        Assert.Equal(0, result.ExitCode);
        Assert.False(result.TimedOut);
        Assert.Equal("out-line", result.Stdout);
        Assert.Equal("err-line", result.Stderr);
    }

    [Fact]
    public async Task RunAsync_NonZeroExit_ReportsExitCodeWithoutTimeout()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var result = await _executable.RunAsync(["fail"], _tempRoot, TimeSpan.FromSeconds(10));

        Assert.False(result.Succeeded);
        Assert.Equal(3, result.ExitCode);
        Assert.False(result.TimedOut);
        Assert.Equal("", result.Stdout);
        Assert.Equal("boom", result.Stderr);
    }

    [Fact]
    public async Task RunAsync_WhenTimedOut_ReturnsMinusOneAndKillsChildProcesses()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var result = await _executable.RunAsync(["hang", _leakMarker], _tempRoot, TimeSpan.FromSeconds(1));

        Assert.True(result.TimedOut);
        Assert.Equal(-1, result.ExitCode);
        Assert.False(result.Succeeded);

        // If the grandchild survived the kill, it would have written the marker about one second after the timeout.
        await Task.Delay(TimeSpan.FromSeconds(3));
        Assert.False(File.Exists(_leakMarker), "A child process survived the timeout kill");
    }

    [Fact]
    public async Task RunAsync_WhenCallerCancels_ThrowsOperationCanceledExceptionNotTimeout()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));
        var stopwatch = Stopwatch.StartNew();

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            _executable.RunAsync(
                ["hang", _leakMarker],
                _tempRoot,
                TimeSpan.FromSeconds(30),
                cancellationToken: cts.Token));

        stopwatch.Stop();
        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(15), $"Cancellation waited for the timeout: {stopwatch.Elapsed}");
    }

    [Fact]
    public void Constructor_WhenPathIsNotAllowlisted_ThrowsSecurityException()
    {
        Assert.Throws<SecurityException>(() => new GodotExecutable(_unlistedPath));
    }

    [Fact]
    public void Locate_WhenGodotBinIsNotAllowlisted_ReturnsNull()
    {
        Environment.SetEnvironmentVariable("GODOT_BIN", _unlistedPath);

        Assert.Null(GodotExecutable.Locate());
    }
}
