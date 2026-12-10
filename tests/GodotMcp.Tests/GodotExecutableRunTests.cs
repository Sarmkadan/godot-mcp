using GodotMcp.Core.Editor;
using Xunit;

namespace GodotMcp.Tests;

/// <summary>
/// Process execution through <see cref="GodotExecutable.RunAsync"/> using a small POSIX shell script in place of Godot.
/// The script is allowlisted like a real binary, so these tests need a Unix-like host and are no-ops elsewhere.
/// </summary>
[Collection("ExecutableAllowlist")]
public sealed class GodotExecutableRunTests : IDisposable
{
    private const string Script = """
        #!/bin/sh
        echo "arg: $1"
        echo "to stderr" 1>&2
        i=0
        while [ $i -lt 2000 ]; do
            echo "line $i"
            i=$((i+1))
        done
        sleep 30
        """;

    private readonly string _tempRoot;
    private readonly GodotExecutable? _executable;

    public GodotExecutableRunTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), "godot-mcp-run-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempRoot);

        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var scriptPath = Path.Combine(_tempRoot, "fake-godot.sh");
        File.WriteAllText(scriptPath, Script.Replace("\r\n", "\n"));
        File.SetUnixFileMode(scriptPath, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);

        // The allowlist is process-wide, so both classes that touch it share one xunit collection.
        ExecutableAllowlist.Initialize([scriptPath]);
        _executable = new GodotExecutable(scriptPath);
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
    public async Task RunAsync_WhenTimedOut_ReturnsPartialOutputWithoutThrowing()
    {
        if (_executable is null)
        {
            return;
        }

        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        var result = await _executable.RunAsync(
            ["plain"],
            _tempRoot,
            TimeSpan.FromSeconds(3));
        stopwatch.Stop();

        Assert.True(result.TimedOut);
        Assert.Equal(-1, result.ExitCode);
        Assert.False(result.Succeeded);
        Assert.Contains("line 0", result.Stdout);
        Assert.Contains("line 1999", result.Stdout);
        Assert.Contains("to stderr", result.Stderr);
        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(25), $"Run did not stop at the timeout: {stopwatch.Elapsed}");
    }

    [Fact]
    public async Task RunAsync_PassesAmpersandInArgumentLiterally()
    {
        if (_executable is null)
        {
            return;
        }

        var result = await _executable.RunAsync(
            ["Tom&Jerry"],
            _tempRoot,
            TimeSpan.FromSeconds(3));

        Assert.Contains("arg: Tom&Jerry", result.Stdout);
    }

    [Fact]
    public async Task RunAsync_WithMaxOutputBytes_TruncatesStdoutAndAppendsMarker()
    {
        if (_executable is null)
        {
            return;
        }

        var lines = new List<string>();
        var result = await _executable.RunAsync(
            ["plain"],
            _tempRoot,
            TimeSpan.FromSeconds(3),
            lines.Add,
            maxOutputBytes: 100);

        Assert.True(result.TimedOut);
        Assert.Contains("[output truncated: limit of 100 bytes reached]", result.Stdout);
        Assert.DoesNotContain("line 1999", result.Stdout);
        Assert.True(result.Stdout.Length < 200, $"Stdout was not capped: {result.Stdout.Length} chars");

        // The callback still sees every line even when the captured output is capped.
        Assert.Contains("line 1999", lines);
    }

    [Fact]
    public async Task RunAsync_WithNonPositiveMaxOutputBytes_Throws()
    {
        if (_executable is null)
        {
            return;
        }

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            _executable.RunAsync(["plain"], _tempRoot, TimeSpan.FromSeconds(1), maxOutputBytes: 0));
    }
}
