using GodotMcp.Core.Parsing;
using GodotMcp.Core.Project;
using GodotMcp.Server;
using GodotMcp.Server.Tools;
using Xunit;

namespace GodotMcp.Tests;

public class AtomicWriteTests : IDisposable
{
    const string Original = "[gd_scene format=3]\n\n[node name=\"Root\" type=\"Node\"]\n";

    readonly string _root;

    public AtomicWriteTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "godot-mcp-atomicwrite-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
        File.WriteAllText(Path.Combine(_root, "project.godot"), "config_version=5\n");
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    string Full(string relativePath) => Path.Combine(_root, relativePath);

    [Fact]
    public void SaveDocument_TempPathBlocked_LeavesOriginalIntact()
    {
        File.WriteAllText(Full("main.tscn"), Original);
        // The temp file cannot be created when a directory occupies its name, which simulates a failed write.
        Directory.CreateDirectory(Full("main.tscn.tmp"));
        var project = new GodotProject(_root);
        var document = TscnParser.Parse(Original);

        Assert.ThrowsAny<Exception>(() => project.SaveDocument("res://main.tscn", document));

        Assert.Equal(Original, File.ReadAllText(Full("main.tscn")));
        Assert.True(Directory.Exists(Full("main.tscn.tmp")));
    }

    [Fact]
    public void SaveDocument_Success_ReplacesContentAndLeavesNoTempFile()
    {
        File.WriteAllText(Full("main.tscn"), Original);
        var project = new GodotProject(_root);
        var document = TscnParser.Parse(Original);
        document.Sections.Add(new TscnSection("node"));
        document.Sections[^1].SetAttribute("name", new GodotString("Child"));

        project.SaveDocument("res://main.tscn", document);

        Assert.Contains("name=\"Child\"", File.ReadAllText(Full("main.tscn")));
        Assert.False(File.Exists(Full("main.tscn.tmp")));
    }

    [Theory]
    [InlineData("res://addons/x.gd")]
    [InlineData("res://ui/notes.txt")]
    [InlineData("res://icon.png")]
    [InlineData("res://main.tscn.bak")]
    public void WriteResourceText_UnsupportedExtension_IsRejectedWithoutWriting(string resPath)
    {
        var project = new GodotProject(_root);

        Assert.Throws<ArgumentException>(() => project.WriteResourceText(resPath, Original));

        Assert.False(File.Exists(Path.Combine(_root, resPath.Replace("res://", ""))));
    }

    [Fact]
    public void WriteResource_UnsupportedExtension_IsRejectedAndExistingFileUntouched()
    {
        File.WriteAllText(Full("helper.gd"), "extends Node\n");
        var tools = new ResourceTools(new ProjectLocator(_root));

        Assert.Throws<ArgumentException>(() => tools.WriteResource("res://helper.gd", Original));

        Assert.Equal("extends Node\n", File.ReadAllText(Full("helper.gd")));
    }

    [Theory]
    [InlineData("res://ui/menu.tscn")]
    [InlineData("res://ui/menu.TRES")]
    public void WriteResource_SupportedExtension_WritesContentAtomically(string resPath)
    {
        var tools = new ResourceTools(new ProjectLocator(_root));

        var result = tools.WriteResource(resPath, Original);

        Assert.True(result.Changed);
        Assert.Equal(Original, File.ReadAllText(Path.Combine(_root, resPath.Replace("res://", "").Replace('/', Path.DirectorySeparatorChar))));
        Assert.Empty(Directory.GetFiles(_root, "*.tmp", SearchOption.AllDirectories));
    }
}
