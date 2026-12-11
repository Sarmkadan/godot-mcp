using System.ComponentModel;
using GodotMcp.Core.Editor;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ModelContextProtocol.Server;

namespace GodotMcp.Server.Tools;

[McpServerToolType]
public sealed class RunTools(ProjectLocator locator, IOptions<HeadlessRunnerOptions> options, ILogger<RunTools> logger)
{
    [McpServerTool(Name = "godot_binary_info"), Description("Locate the installed godot binary and report its path and version, if any.")]
    public async Task<Dictionary<string, string?>> BinaryInfo(CancellationToken cancellationToken)
    {
        var executable = ResolveExecutable();
        if (executable is null)
        {
            logger.LogWarning("Godot binary not found");
        }
        else
        {
            logger.LogInformation("Godot binary located: {Path}", executable.Path);
        }
        return new Dictionary<string, string?>
        {
            ["path"] = executable?.Path,
            ["version"] = executable is null ? null : await executable.GetVersionAsync(cancellationToken)
        };
    }

    [McpServerTool(Name = "godot_run_headless"), Description("Run the project headlessly with the godot binary and return exit code plus captured output.")]
    public async Task<RunResult> RunHeadless([Description("Optional scene to run instead of the main scene")] string? scene = null, [Description("Timeout in seconds; defaults to and is capped at the configured HeadlessRunner:TimeoutSeconds")] int? timeoutSeconds = null, string? projectPath = null, CancellationToken cancellationToken = default)
    {
        var executable = RequireExecutable();
        var resolvedPath = locator.Resolve(projectPath);
        var timeout = ResolveTimeout(timeoutSeconds);
        logger.LogInformation("Starting headless run: Scene={Scene}, ProjectPath={ProjectPath}, Timeout={TimeoutSeconds}s", scene ?? "main scene", resolvedPath, timeout.TotalSeconds);
        var runner = new HeadlessRunner(resolvedPath, executable)
        {
            DefaultTimeout = timeout
        };
        var result = await runner.RunProjectAsync(scene, null, null, cancellationToken);
        LogRunFinished("Headless run", result);
        return new RunResult(result.ExitCode, result.Succeeded, result.TimedOut, result.Duration.TotalSeconds, result.Stdout, result.Stderr);
    }

    [McpServerTool(Name = "godot_import_resources"), Description("Run 'godot --headless --import' to (re)import project resources.")]
    public async Task<RunResult> ImportResources(string? projectPath = null, CancellationToken cancellationToken = default)
    {
        var executable = RequireExecutable();
        var resolvedPath = locator.Resolve(projectPath);
        var timeout = TimeSpan.FromSeconds(options.Value.TimeoutSeconds);
        logger.LogInformation("Starting resource import: ProjectPath={ProjectPath}, Timeout={TimeoutSeconds}s", resolvedPath, timeout.TotalSeconds);
        var runner = new HeadlessRunner(resolvedPath, executable)
        {
            DefaultTimeout = timeout
        };
        var result = await runner.ImportResourcesAsync(cancellationToken);
        LogRunFinished("Resource import", result);
        return new RunResult(result.ExitCode, result.Succeeded, result.TimedOut, result.Duration.TotalSeconds, result.Stdout, result.Stderr);
    }

    /// <summary>
    /// Returns the godot binary from <see cref="HeadlessRunnerOptions.GodotPath"/> when it is configured, otherwise the one found by <see cref="GodotExecutable.Locate"/>.
    /// </summary>
    /// <returns>The executable, or null when no binary is configured and none is found.</returns>
    /// <exception cref="System.Security.SecurityException">The configured GodotPath is not allowlisted.</exception>
    private GodotExecutable? ResolveExecutable()
    {
        var godotPath = options.Value.GodotPath;
        return godotPath is null ? GodotExecutable.Locate() : new GodotExecutable(godotPath);
    }

    /// <summary>
    /// Same as <see cref="ResolveExecutable"/>, but throws when no binary is available.
    /// </summary>
    /// <exception cref="InvalidOperationException">No godot binary is configured or found.</exception>
    /// <exception cref="System.Security.SecurityException">The configured GodotPath is not allowlisted.</exception>
    private GodotExecutable RequireExecutable() =>
        ResolveExecutable() ?? throw new InvalidOperationException("godot binary not found; set GODOT_BIN or add godot to PATH");

    /// <summary>
    /// Picks the run timeout: the requested value clamped to 1..HeadlessRunner:TimeoutSeconds, or the configured value when none is requested.
    /// </summary>
    /// <param name="requestedSeconds">The timeout requested by the caller, or null to use the configured default.</param>
    private TimeSpan ResolveTimeout(int? requestedSeconds)
    {
        var maxSeconds = options.Value.TimeoutSeconds;
        return TimeSpan.FromSeconds(Math.Clamp(requestedSeconds ?? maxSeconds, 1, maxSeconds));
    }

    /// <summary>
    /// Logs the outcome of a godot run: a warning when it timed out or exited non-zero, information otherwise.
    /// </summary>
    /// <param name="operation">Name of the operation for the log message, for example "Headless run".</param>
    /// <param name="result">The finished run.</param>
    private void LogRunFinished(string operation, GodotRunResult result)
    {
        if (result.TimedOut || result.ExitCode != 0)
        {
            logger.LogWarning("{Operation} finished: ExitCode={ExitCode}, TimedOut={TimedOut}, Duration={DurationSeconds}s", operation, result.ExitCode, result.TimedOut, result.Duration.TotalSeconds);
        }
        else
        {
            logger.LogInformation("{Operation} finished: ExitCode={ExitCode}, TimedOut={TimedOut}, Duration={DurationSeconds}s", operation, result.ExitCode, result.TimedOut, result.Duration.TotalSeconds);
        }
    }
}
