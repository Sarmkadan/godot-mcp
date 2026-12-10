using System.Collections.Frozen;
using System.Security;

namespace GodotMcp.Core.Editor;

/// <summary>
/// Provides executable path allowlisting to prevent arbitrary command execution.
/// Executables must be explicitly allowlisted at server startup via configuration.
/// </summary>
public static class ExecutableAllowlist
{
    private static FrozenSet<string> _allowedExecutables = FrozenSet<string>.Empty;

    /// <summary>
    /// Comparer for executable paths. Windows and macOS file systems are case-insensitive by default, so
    /// case is ignored there; elsewhere paths are compared exactly so that 'godot' and 'GODOT' are different files.
    /// </summary>
    internal static readonly StringComparer PathComparer = OperatingSystem.IsWindows() || OperatingSystem.IsMacOS()
        ? StringComparer.OrdinalIgnoreCase
        : StringComparer.Ordinal;

    /// <summary>
    /// Initializes the allowlist with the specified executable paths. A symlink is stored as its final target,
    /// so the allowlist holds the file that will actually run.
    /// </summary>
    /// <param name="allowedExecutablePaths">Collection of absolute paths to allowed executables</param>
    /// <exception cref="ArgumentNullException">Thrown if allowedExecutablePaths is null</exception>
    /// <exception cref="ArgumentException">Thrown if any path is null, empty, or not absolute</exception>
    /// <exception cref="IOException">Thrown if a symlink chain for an entry cannot be resolved, for example because it loops</exception>
    public static void Initialize(IEnumerable<string> allowedExecutablePaths)
    {
        ArgumentNullException.ThrowIfNull(allowedExecutablePaths);

        var normalizedPaths = new HashSet<string>(PathComparer);
        foreach (var path in allowedExecutablePaths)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                throw new ArgumentException("Executable path cannot be null or whitespace", nameof(allowedExecutablePaths));
            }

            var absolutePath = Path.GetFullPath(path.Trim());
            if (!Path.IsPathRooted(absolutePath))
            {
                throw new ArgumentException(
                    $"Executable path must be absolute: '{path}'",
                    nameof(allowedExecutablePaths));
            }

            if (!File.Exists(absolutePath))
            {
                throw new FileNotFoundException(
                    $"Allowlisted executable not found: '{absolutePath}'",
                    absolutePath);
            }

            var resolvedPath = ResolveExecutablePath(absolutePath)
                ?? throw new IOException($"Cannot resolve symbolic link for allowlisted executable: '{absolutePath}'");

            normalizedPaths.Add(resolvedPath);
        }

        _allowedExecutables = normalizedPaths.ToFrozenSet(PathComparer);
    }

    /// <summary>
    /// Checks if an executable path is allowlisted. A symlink is allowed when its final target is allowlisted.
    /// </summary>
    /// <param name="executablePath">The executable path to check</param>
    /// <returns>True if the executable is allowlisted; otherwise false</returns>
    /// <exception cref="ArgumentNullException">Thrown if executablePath is null</exception>
    public static bool IsAllowed(string executablePath)
    {
        ArgumentNullException.ThrowIfNull(executablePath);
        var resolvedPath = ResolveExecutablePath(Path.GetFullPath(executablePath));
        return resolvedPath is not null && _allowedExecutables.Contains(resolvedPath);
    }

    /// <summary>
    /// Gets the count of allowlisted executables.
    /// </summary>
    public static int Count => _allowedExecutables.Count;

    /// <summary>
    /// Validates that the executable is allowlisted and throws if not.
    /// </summary>
    /// <param name="executablePath">The executable path to validate</param>
    /// <exception cref="SecurityException">Thrown if the executable is not allowlisted</exception>
    /// <exception cref="ArgumentNullException">Thrown if executablePath is null</exception>
    public static void Validate(string executablePath) => _ = ResolveAllowlisted(executablePath);

    /// <summary>
    /// Validates that the executable is allowlisted and returns the final target that must be launched.
    /// Symlinks are followed, so the returned path is the file the check was made against.
    /// </summary>
    /// <param name="executablePath">The executable path to validate</param>
    /// <returns>The absolute path of the resolved executable file</returns>
    /// <exception cref="SecurityException">Thrown if the executable is not allowlisted</exception>
    /// <exception cref="ArgumentNullException">Thrown if executablePath is null</exception>
    internal static string ResolveAllowlisted(string executablePath)
    {
        ArgumentNullException.ThrowIfNull(executablePath);

        var absolutePath = Path.GetFullPath(executablePath);
        var resolvedPath = ResolveExecutablePath(absolutePath);
        if (resolvedPath is null || !_allowedExecutables.Contains(resolvedPath))
        {
            throw new SecurityException(
                $"Executable not allowlisted: '{absolutePath}'. " +
                "Only allowlisted executables can be executed for security reasons.");
        }

        return resolvedPath;
    }

    /// <summary>
    /// Follows the symlink chain of an absolute path to its final target. A path that is not a link is returned unchanged.
    /// </summary>
    /// <param name="absolutePath">An absolute path</param>
    /// <returns>The absolute path of the final target, or null if the symlink chain cannot be resolved (for example a loop)</returns>
    private static string? ResolveExecutablePath(string absolutePath)
    {
        try
        {
            var target = new FileInfo(absolutePath).ResolveLinkTarget(returnFinalTarget: true);
            return target is null ? absolutePath : Path.GetFullPath(target.FullName);
        }
        catch (IOException)
        {
            return null;
        }
    }

    /// <summary>
    /// Gets the allowlist as a read-only collection.
    /// </summary>
    public static IReadOnlyCollection<string> GetAllowlist() => _allowedExecutables;
}