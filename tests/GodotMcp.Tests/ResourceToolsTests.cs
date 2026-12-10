using GodotMcp.Server;
using GodotMcp.Server.Tools;
using Xunit;

namespace GodotMcp.Tests;

public class ResourceToolsTests : IDisposable
{
    readonly string _root;
    readonly ResourceTools _tools;

    public ResourceToolsTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "godot-mcp-resourcetools-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
        File.WriteAllText(Path.Combine(_root, "project.godot"), "config_version=5\n\n[application]\n\nconfig/name=\"Test\"\n");
        _tools = new ResourceTools(new ProjectLocator(_root));
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    void Write(string relativePath, string content)
    {
        var path = Path.Combine(_root, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }

    string Read(string relativePath) => File.ReadAllText(Path.Combine(_root, relativePath));

    [Fact]
    public async Task MoveResource_NullProjectPath_UsesDefaultRoot()
    {
        Write("enemy.gd", "extends Node\n");
        Write("main.tscn", "[gd_scene format=3]\n\n[ext_resource type=\"Script\" path=\"res://enemy.gd\" id=\"1\"]\n");

        var result = await _tools.MoveResourceAsync(null, "res://enemy.gd", "res://actors/enemy.gd");

        Assert.True(result.Changed);
        Assert.False(File.Exists(Path.Combine(_root, "enemy.gd")));
        Assert.True(File.Exists(Path.Combine(_root, "actors", "enemy.gd")));
        Assert.Contains("path=\"res://actors/enemy.gd\"", Read("main.tscn"));
    }

    [Fact]
    public async Task MoveResource_PrefixCollisions_AreNotRewritten()
    {
        Write("enemy.gd", "extends Node\n");
        Write("ui/a.tscn", "[gd_scene format=3]\n");
        Write("ui/ab.tscn", "[gd_scene format=3]\n");
        Write("refs.gd", """
            var a = preload("res://enemy.gd")
            var b = preload("res://enemy.gd.bak")
            var c = preload("res://enemy.gdshader")
            var d = preload("res://ui/a.tscn")
            var e = preload("res://ui/ab.tscn")
            """);

        await _tools.MoveResourceAsync(null, "res://enemy.gd", "res://moved.gd");
        await _tools.MoveResourceAsync(null, "res://ui/a.tscn", "res://ui/c.tscn");

        var refs = Read("refs.gd");
        Assert.Contains("preload(\"res://moved.gd\")", refs);
        Assert.Contains("preload(\"res://enemy.gd.bak\")", refs);
        Assert.Contains("preload(\"res://enemy.gdshader\")", refs);
        Assert.Contains("preload(\"res://ui/c.tscn\")", refs);
        Assert.Contains("preload(\"res://ui/ab.tscn\")", refs);
    }

    [Fact]
    public async Task MoveResource_ExistingDestination_IsRejectedWithoutChanges()
    {
        Write("a.gd", "extends Node\n");
        Write("b.gd", "extends Control\n");
        Write("main.tscn", "[gd_scene format=3]\n\n[ext_resource type=\"Script\" path=\"res://a.gd\" id=\"1\"]\n");

        await Assert.ThrowsAsync<IOException>(() => _tools.MoveResourceAsync(null, "res://a.gd", "res://b.gd"));

        Assert.Equal("extends Node\n", Read("a.gd"));
        Assert.Equal("extends Control\n", Read("b.gd"));
        Assert.Contains("path=\"res://a.gd\"", Read("main.tscn"));
    }

    [Fact]
    public async Task MoveResource_PreloadAndLoadInScripts_AreUpdated()
    {
        Write("scripts/enemy.gd", "extends Node\n");
        Write("player.gd", """
            const Enemy = preload("res://scripts/enemy.gd")
            var scene = load('res://scripts/enemy.gd')
            """);

        await _tools.MoveResourceAsync(null, "res://scripts/enemy.gd", "res://actors/enemy.gd");

        var player = Read("player.gd");
        Assert.Contains("preload(\"res://actors/enemy.gd\")", player);
        Assert.Contains("load('res://actors/enemy.gd')", player);
        Assert.DoesNotContain("scripts/enemy.gd", player);
    }

    [Fact]
    public async Task MoveResource_MovesImportSidecarAndUpdatesItsSource()
    {
        Write("textures/icon.png", "not-a-real-png");
        Write("textures/icon.png.import", "[remap]\n\nsource_file=\"res://textures/icon.png\"\n");

        await _tools.MoveResourceAsync(null, "res://textures/icon.png", "res://textures/logo.png");

        Assert.False(File.Exists(Path.Combine(_root, "textures", "icon.png.import")));
        Assert.Contains("source_file=\"res://textures/logo.png\"", Read("textures/logo.png.import"));
    }
}
