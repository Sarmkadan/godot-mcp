using System.Globalization;
using GodotMcp.Core.Project;

namespace GodotMcp.Core.Editor;

public sealed class HeadlessRunner(GodotProject project, GodotExecutable executable)
{
    public GodotProject Project { get; } = project;
    public GodotExecutable Executable { get; } = executable;
    public TimeSpan DefaultTimeout { get; set; } = TimeSpan.FromMinutes(2);

    public Task<GodotRunResult> RunProjectAsync(string? scene = null, IReadOnlyList<string>? extraArgs = null, Action<string>? onOutputLine = null, CancellationToken cancellationToken = default)
    {
        // Validate scene path before adding to arguments
        ValidateResourcePath(Project, scene);

        var args = new List<string> { "--headless", "--path", Project.RootPath };
        if (scene is not null)
        {
            args.Add(scene);
        }

        if (extraArgs is not null)
        {
            args.AddRange(extraArgs);
        }

        return Executable.RunAsync(args, Project.RootPath, DefaultTimeout, onOutputLine, cancellationToken);
    }

    public Task<GodotRunResult> RunScriptAsync(string scriptResPath, Action<string>? onOutputLine = null, CancellationToken cancellationToken = default)
    {
        // Validate script resource path; the original res:// form is what Godot receives
        ValidateResourcePath(Project, scriptResPath);

        return Executable.RunAsync(
            ["--headless", "--path", Project.RootPath, "--script", scriptResPath],
            Project.RootPath,
            DefaultTimeout,
            onOutputLine,
            cancellationToken);
    }

    /// <summary>
    /// Confirms that a res:// or project-relative path points to an existing file inside the project.
    /// </summary>
    /// <param name="project">The project that the path is resolved against</param>
    /// <param name="resPath">The path to check. Null, empty or whitespace skips validation.</param>
    /// <exception cref="ArgumentException">Thrown if the path resolves outside the project root</exception>
    /// <exception cref="FileNotFoundException">Thrown if the resolved file does not exist</exception>
    internal static void ValidateResourcePath(GodotProject project, string? resPath)
    {
        if (string.IsNullOrWhiteSpace(resPath))
        {
            return;
        }

        var absolutePath = project.ResolveResPath(resPath);
        if (!File.Exists(absolutePath))
        {
            throw new FileNotFoundException(
                $"Resource file not found: '{resPath}'",
                absolutePath);
        }
    }

    public Task<GodotRunResult> ImportResourcesAsync(CancellationToken cancellationToken = default)
    {
        return Executable.RunAsync(
            ["--headless", "--path", Project.RootPath, "--import"],
            Project.RootPath,
            DefaultTimeout,
            null,
            cancellationToken);
    }

    public Task<GodotRunResult> QuitAfterFramesAsync(int frames, CancellationToken cancellationToken = default)
    {
        return Executable.RunAsync(
            ["--headless", "--path", Project.RootPath, "--quit-after", frames.ToString(CultureInfo.InvariantCulture)],
            Project.RootPath,
            DefaultTimeout,
            null,
            cancellationToken);
    }
}
