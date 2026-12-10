using System.Diagnostics;
using System.IO;
using System.Security;
using System.Text;
using GodotMcp.Core.Project;

namespace GodotMcp.Core.Editor;

public sealed record GodotExecutable
{
    public string Path { get; }

    /// <summary>
    /// Initializes a new Godot executable instance with validation.
    /// </summary>
    /// <param name="path">The absolute path to the Godot executable</param>
    /// <exception cref="ArgumentNullException">Thrown if path is null</exception>
    /// <exception cref="ArgumentException">Thrown if path is empty or not absolute</exception>
    /// <exception cref="SecurityException">Thrown if the executable is not allowlisted</exception>
    public GodotExecutable(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);

        var absolutePath = System.IO.Path.GetFullPath(path);
        if (!System.IO.Path.IsPathRooted(absolutePath))
        {
            throw new ArgumentException(
                $"Executable path must be absolute: '{path}'",
                nameof(path));
        }

        // Launch the resolved file, not the symlink, so a later symlink swap cannot redirect execution.
        Path = ExecutableAllowlist.ResolveAllowlisted(absolutePath);
    }

    /// <summary>
    /// Validates that a scene path resolves to an existing file inside the project.
    /// </summary>
    /// <param name="scenePath">A res:// or project-relative path. Null, empty or whitespace is accepted and skips validation.</param>
    /// <param name="projectRoot">The project root directory</param>
    /// <exception cref="ArgumentException">Thrown if the path resolves outside the project root</exception>
    /// <exception cref="FileNotFoundException">Thrown if the resolved file does not exist</exception>
    public void ValidateScenePath(string? scenePath, string projectRoot)
    {
        if (string.IsNullOrWhiteSpace(scenePath))
        {
            return; // No scene specified, use default
        }

        HeadlessRunner.ValidateResourcePath(new GodotProject(projectRoot), scenePath);
    }

    public static GodotExecutable? Locate()
    {
        var explicitPath = Environment.GetEnvironmentVariable("GODOT_BIN") ?? Environment.GetEnvironmentVariable("GODOT");
        if (!string.IsNullOrEmpty(explicitPath) && File.Exists(explicitPath))
        {
            try
            {
                return new GodotExecutable(explicitPath);
            }
            catch (SecurityException)
            {
                // If explicitly set but not allowlisted, fail closed
                return null;
            }
        }

        var names = OperatingSystem.IsWindows()
            ? new[] { "godot.exe", "godot4.exe", "Godot_v4.exe" }
            : ["godot", "godot4", "godot-mono"];
        var pathVar = Environment.GetEnvironmentVariable("PATH") ?? "";
        foreach (var dir in pathVar.Split(System.IO.Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            foreach (var name in names)
            {
                var candidate = System.IO.Path.Combine(dir, name);
                if (File.Exists(candidate))
                {
                    try
                    {
                        return new GodotExecutable(candidate);
                    }
                    catch (SecurityException)
                    {
                        // Skip candidates that aren't allowlisted
                        continue;
                    }
                }
            }
        }
        return null;
    }

    public async Task<string?> GetVersionAsync(CancellationToken cancellationToken = default)
    {
        var result = await RunAsync(["--version"], workingDirectory: null, timeout: TimeSpan.FromSeconds(30), null, cancellationToken);
        return result.ExitCode == 0 ? result.Stdout.Trim() : null;
    }

    /// <summary>
    /// Runs the executable with the given arguments and captures its output.
    /// </summary>
    /// <param name="arguments">Arguments passed as-is; no shell is involved, so characters such as '&amp;' are literal</param>
    /// <param name="workingDirectory">Working directory for the process, or null for the current directory</param>
    /// <param name="timeout">Time after which the process tree is killed. Output produced until then is returned with <see cref="GodotRunResult.TimedOut"/> set</param>
    /// <param name="onOutputLine">Optional callback invoked for every stdout and stderr line as it arrives; may be called from multiple threads</param>
    /// <param name="cancellationToken">Cancels the run; the process tree is killed and an <see cref="OperationCanceledException"/> is thrown</param>
    /// <param name="maxOutputBytes">Maximum UTF-8 bytes kept for each of stdout and stderr, or null for no limit. Output beyond the limit is dropped and a marker line is appended. <paramref name="onOutputLine"/> still receives every line</param>
    /// <exception cref="ArgumentException">Thrown if arguments contains a null element</exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown if maxOutputBytes is zero or negative</exception>
    public async Task<GodotRunResult> RunAsync(
        IReadOnlyList<string> arguments,
        string? workingDirectory,
        TimeSpan timeout,
        Action<string>? onOutputLine = null,
        CancellationToken cancellationToken = default,
        long? maxOutputBytes = null)
    {
        foreach (var arg in arguments)
        {
            if (arg is null)
            {
                throw new ArgumentException("Arguments collection contains null element", nameof(arguments));
            }
        }

        if (maxOutputBytes is not null)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxOutputBytes.Value);
        }

        var psi = new ProcessStartInfo(Path)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false, // Critical: prevents shell interpretation
            WorkingDirectory = workingDirectory ?? Environment.CurrentDirectory
        };

        foreach (var arg in arguments)
        {
            psi.ArgumentList.Add(arg);
        }

        using var process = new Process { StartInfo = psi };
        var limit = maxOutputBytes ?? long.MaxValue;
        var stdout = new BoundedOutput(limit);
        var stderr = new BoundedOutput(limit);

        process.OutputDataReceived += (_, e) =>
        {
            if (e.Data is null)
            {
                return;
            }

            stdout.Add(e.Data);
            onOutputLine?.Invoke(e.Data);
        };
        process.ErrorDataReceived += (_, e) =>
        {
            if (e.Data is null)
            {
                return;
            }

            stderr.Add(e.Data);
            onOutputLine?.Invoke(e.Data);
        };

        var stopwatch = Stopwatch.StartNew();
        process.Start();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        // Use a more robust timeout mechanism with proper process tree killing
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(timeout);

        var timedOut = false;
        try
        {
            await process.WaitForExitAsync(cts.Token);
        }
        catch (OperationCanceledException)
        {
            timedOut = !cancellationToken.IsCancellationRequested;

            KillProcessTree(process);
            cancellationToken.ThrowIfCancellationRequested();
        }

        // Let the redirected-stream readers reach EOF so the last lines are captured.
        // Bounded so a grandchild that inherited the pipes cannot block the caller forever.
        process.WaitForExit(OutputDrainTimeoutMilliseconds);
        stopwatch.Stop();

        return new GodotRunResult(
            timedOut ? -1 : process.ExitCode,
            stdout.ToString(),
            stderr.ToString(),
            stopwatch.Elapsed,
            timedOut);
    }

    private const int OutputDrainTimeoutMilliseconds = 5000;

    /// <summary>
    /// Kills a process and all of its descendants. Does nothing if the process has already exited.
    /// </summary>
    /// <param name="process">The started process to kill</param>
    private static void KillProcessTree(Process process)
    {
        try
        {
            process.Kill(entireProcessTree: true);
        }
        catch (InvalidOperationException)
        {
            // Process has already exited
        }
    }

    /// <summary>
    /// Thread-safe collector for the lines of one redirected stream. Keeps lines until the byte limit is reached, then drops the rest.
    /// </summary>
    private sealed class BoundedOutput(long maxBytes)
    {
        private readonly object _gate = new();
        private readonly List<string> _lines = [];
        private long _bytes;
        private bool _truncated;

        public void Add(string line)
        {
            lock (_gate)
            {
                if (_truncated)
                {
                    return;
                }

                var size = Encoding.UTF8.GetByteCount(line);
                if (size > maxBytes - _bytes)
                {
                    _truncated = true;
                    _lines.Add($"[output truncated: limit of {maxBytes} bytes reached]");
                    return;
                }

                _bytes += size;
                _lines.Add(line);
            }
        }

        public override string ToString()
        {
            lock (_gate)
            {
                return string.Join('\n', _lines);
            }
        }
    }
}

public sealed record GodotRunResult(int ExitCode, string Stdout, string Stderr, TimeSpan Duration, bool TimedOut)
{
    public bool Succeeded => ExitCode == 0 && !TimedOut;
}