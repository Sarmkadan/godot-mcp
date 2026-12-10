namespace GodotMcp.Server;

/// <summary>
/// Configuration for executable allowlisting and security settings.
/// </summary>
public sealed record ExecutableConfig
{
    /// <summary>
    /// Gets or sets the collection of allowlisted executable paths.
    /// </summary>
    public IReadOnlyList<string> AllowedExecutables { get; init; } = Array.Empty<string>();

    /// <summary>
    /// Gets or sets the default timeout for executable runs in seconds.
    /// </summary>
    public int DefaultTimeoutSeconds { get; init; } = 120;

    /// <summary>
    /// Gets the project path given as the first positional argument, or null when none was given.
    /// Options and their values are never taken as the project path.
    /// </summary>
    public string? ProjectRoot { get; init; }

    /// <summary>
    /// Creates a default configuration with no allowlisted executables (fail closed).
    /// </summary>
    public static ExecutableConfig Default() => new()
    {
        AllowedExecutables = Array.Empty<string>(),
        DefaultTimeoutSeconds = 120
    };

    /// <summary>
    /// Creates a configuration from command line arguments. The first argument that is neither an option nor the
    /// value of one becomes <see cref="ProjectRoot"/>. An option starting with <c>-</c> is skipped. A bare
    /// <c>--name</c> with no <c>=</c> also consumes the following argument when that argument does not start with
    /// <c>-</c>, so <c>--allowlist-executable /usr/bin/godot</c> and <c>--HeadlessRunner:TimeoutSeconds 5</c> keep
    /// their values out of the project path.
    /// </summary>
    /// <param name="args">Command line arguments</param>
    /// <returns>Configured ExecutableConfig</returns>
    public static ExecutableConfig FromArgs(string[] args)
    {
        var config = new ExecutableConfig();

        // Parse command line arguments for executable paths
        // Format: --allowlist-executable=/path/to/godot or --allowlist-executable=/path/to/godot --allowlist-executable=/path/to/other
        var allowlist = new List<string>();
        string? projectRoot = null;
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i].StartsWith("--allowlist-executable=", StringComparison.Ordinal))
            {
                var path = args[i]["--allowlist-executable=".Length..];
                if (!string.IsNullOrWhiteSpace(path))
                {
                    allowlist.Add(path);
                }
            }
            else if (args[i] == "--allowlist-executable" && i + 1 < args.Length)
            {
                allowlist.Add(args[i + 1]);
                i++; // Skip next arg
            }
            else if (args[i].StartsWith('-'))
            {
                // Other options, such as --HeadlessRunner:TimeoutSeconds=5. A bare option takes the next
                // argument as its value unless that argument is another option.
                if (!args[i].Contains('=') && args[i].StartsWith("--", StringComparison.Ordinal)
                    && i + 1 < args.Length && !args[i + 1].StartsWith('-'))
                {
                    i++;
                }
            }
            else
            {
                projectRoot ??= args[i];
            }
        }

        return config with
        {
            AllowedExecutables = allowlist.Count > 0 ? allowlist.AsReadOnly() : config.AllowedExecutables,
            ProjectRoot = projectRoot
        };
    }
}