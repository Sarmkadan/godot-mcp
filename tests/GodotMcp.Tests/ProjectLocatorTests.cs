using System;
using System.IO;
using GodotMcp.Server;
using Microsoft.Extensions.Options;
using Xunit;

namespace GodotMcp.Tests;

public class ProjectLocatorTests : IDisposable
{
    private readonly string _base;
    private readonly string _proj;
    private readonly string _proj2;

    public ProjectLocatorTests()
    {
        _base = Path.Combine(Path.GetTempPath(), "godot-mcp-locator-tests-" + Guid.NewGuid().ToString("N"));
        _proj = CreateProject("x", "proj");
        _proj2 = CreateProject("x", "proj2");
    }

    public void Dispose() => Directory.Delete(_base, recursive: true);

    private string CreateProject(params string[] segments)
    {
        var dir = Path.Combine(_base, Path.Combine(segments));
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "project.godot"), "config_version=5\n");
        return dir;
    }

    private static ProjectLocator LocatorAllowing(string defaultRoot, params string[] allowedRoots) =>
        new(defaultRoot, Options.Create(new HeadlessRunnerOptions { AllowedProjectRoots = [.. allowedRoots] }));

    [Fact]
    public void Resolve_DefaultRoot_ResolvesProject()
    {
        var locator = new ProjectLocator(_proj);

        var project = locator.Resolve();

        Assert.Equal(_proj, project.RootPath);
    }

    [Fact]
    public void Resolve_SiblingWithSharedPrefix_IsRejected()
    {
        var locator = LocatorAllowing(_proj, _proj);

        Assert.Throws<UnauthorizedAccessException>(() => locator.Resolve(_proj2));
    }

    [Fact]
    public void Resolve_NestedSubproject_IsAccepted()
    {
        var nested = CreateProject("x", "proj", "addons", "sub");
        var locator = LocatorAllowing(_proj, _proj);

        var project = locator.Resolve(nested);

        Assert.Equal(nested, project.RootPath);
    }

    [Fact]
    public void Resolve_DotDotEscape_IsRejected()
    {
        var locator = LocatorAllowing(_proj, _proj);
        var escaped = Path.Combine(_proj, "..", "proj2");

        Assert.Throws<UnauthorizedAccessException>(() => locator.Resolve(escaped));
    }
}
