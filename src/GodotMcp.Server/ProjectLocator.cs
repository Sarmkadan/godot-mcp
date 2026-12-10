using GodotMcp.Core.Project;
using Microsoft.Extensions.Options;

namespace GodotMcp.Server;

public sealed class ProjectLocator
{
    private readonly string[] _allowedRoots;

    /// <summary>
    /// Creates a locator that only allows <paramref name="defaultRoot"/> itself and its subdirectories.
    /// </summary>
    public ProjectLocator(string defaultRoot)
        : this(defaultRoot, [defaultRoot])
    {
    }

    /// <summary>
    /// Creates a locator whose allowed roots come from <see cref="HeadlessRunnerOptions.AllowedProjectRoots"/>.
    /// </summary>
    public ProjectLocator(string defaultRoot, IOptions<HeadlessRunnerOptions> options)
        : this(defaultRoot, (options ?? throw new ArgumentNullException(nameof(options))).Value.AllowedProjectRoots)
    {
    }

    private ProjectLocator(string defaultRoot, IEnumerable<string> allowedRoots)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(defaultRoot);
        DefaultRoot = defaultRoot;
        _allowedRoots = allowedRoots.Select(root => Path.TrimEndingDirectorySeparator(Path.GetFullPath(root))).ToArray();
    }

    public string DefaultRoot { get; }

    /// <summary>
    /// Opens the Godot project at <paramref name="projectPath"/>, or at <see cref="DefaultRoot"/> when it is null or blank.
    /// </summary>
    /// <exception cref="UnauthorizedAccessException">The resolved path is not an allowed project root or lies beneath one.</exception>
    public GodotProject Resolve(string? projectPath = null)
    {
        var fullPath = Path.GetFullPath(string.IsNullOrWhiteSpace(projectPath) ? DefaultRoot : projectPath);
        if (!_allowedRoots.Any(root => IsWithinRoot(fullPath, root)))
        {
            throw new UnauthorizedAccessException("Project path is outside the allowed project roots.");
        }

        return GodotProject.Open(fullPath);
    }

    private static bool IsWithinRoot(string absolutePath, string root)
    {
        // Ordinal prefix match plus a separator check, so '/x/proj2' is not treated as being under '/x/proj'.
        return absolutePath.StartsWith(root, StringComparison.Ordinal) &&
               (absolutePath.Length == root.Length ||
                Path.EndsInDirectorySeparator(root) ||
                absolutePath[root.Length] == Path.DirectorySeparatorChar ||
                absolutePath[root.Length] == Path.AltDirectorySeparatorChar);
    }
}
