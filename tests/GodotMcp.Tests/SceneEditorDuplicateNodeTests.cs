using GodotMcp.Core.Parsing;
using GodotMcp.Core.Project;
using GodotMcp.Core.Scenes;
using Xunit;

namespace GodotMcp.Tests;

public class SceneEditorDuplicateNodeTests : IDisposable
{
    // "Enemy2" shares a prefix with "Enemy" and has its own child, so a prefix-based
    // subtree match would wrongly pull "Enemy2/Child" into a copy of "Enemy".
    const string Scene = """
        [gd_scene load_steps=2 format=3]

        [ext_resource type="Script" path="res://player.gd" id="1_player"]

        [node name="Main" type="Node2D"]

        [node name="Enemy" type="CharacterBody2D" parent="."]
        script = ExtResource("1_player")

        [node name="Sprite" type="Sprite2D" parent="Enemy"]

        [node name="Hitbox" type="Area2D" parent="Enemy/Sprite"]

        [node name="Enemy2" type="Node2D" parent="."]

        [node name="Child" type="Node" parent="Enemy2"]

        [node name="Button" type="Button" parent="."]

        [connection signal="area_entered" from="Enemy/Sprite/Hitbox" to="Enemy" method="_on_hit"]

        [connection signal="pressed" from="Button" to="Enemy" method="_on_pressed"]
        """;

    readonly string _root;
    readonly GodotProject _project;

    public SceneEditorDuplicateNodeTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "godot-mcp-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
        File.WriteAllText(Path.Combine(_root, "project.godot"), "config_version=5\n\n[application]\n\nconfig/name=\"Test\"\n");
        File.WriteAllText(Path.Combine(_root, "main.tscn"), Scene);
        File.WriteAllText(Path.Combine(_root, "player.gd"), "extends CharacterBody2D\n");
        _project = GodotProject.Open(_root);
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    SceneEditor OpenEditor() => new(_project, "res://main.tscn");

    static List<string> NodePaths(TscnDocument document) =>
        document.Nodes.Select(n => n.GetAttributeString("parent") switch
        {
            null => ".",
            "." => n.GetAttributeString("name")!,
            var parent => $"{parent}/{n.GetAttributeString("name")}"
        }).ToList();

    [Fact]
    public void DuplicateNode_CopiesDescendantsWithRewrittenParents()
    {
        var editor = OpenEditor();
        editor.DuplicateNode("Enemy", "Enemy3");
        editor.Save();

        var tree = _project.LoadScene("res://main.tscn");
        Assert.NotNull(tree.FindNode("Enemy3"));
        Assert.NotNull(tree.FindNode("Enemy3/Sprite"));
        Assert.NotNull(tree.FindNode("Enemy3/Sprite/Hitbox"));
        Assert.Equal("CharacterBody2D", tree.FindNode("Enemy3")!.Type);
        Assert.Equal("Area2D", tree.FindNode("Enemy3/Sprite/Hitbox")!.Type);
    }

    [Fact]
    public void DuplicateNode_InsertsCopyAfterOriginalSubtree()
    {
        var editor = OpenEditor();
        editor.DuplicateNode("Enemy", "Enemy3");

        var paths = NodePaths(editor.Document);
        var copyStart = paths.IndexOf("Enemy3");
        Assert.Equal(paths.IndexOf("Enemy/Sprite/Hitbox") + 1, copyStart);
        Assert.Equal(new[] { "Enemy3", "Enemy3/Sprite", "Enemy3/Sprite/Hitbox" }, paths.GetRange(copyStart, 3));
        Assert.Equal("Enemy2", paths[copyStart + 3]);
    }

    [Fact]
    public void DuplicateNode_DoesNotPullPrefixSiblingChildrenIntoCopy()
    {
        var editor = OpenEditor();
        editor.DuplicateNode("Enemy", "Enemy3");

        var paths = NodePaths(editor.Document);
        Assert.Contains("Enemy2/Child", paths);
        Assert.DoesNotContain("Enemy3/Child", paths);
        Assert.Equal(1, paths.Count(p => p == "Enemy2/Child"));
        Assert.Equal(3, paths.Count(p => p.StartsWith("Enemy3", StringComparison.Ordinal)));
    }

    [Fact]
    public void DuplicateNode_DuplicatesConnectionsInsideSubtree()
    {
        var editor = OpenEditor();
        editor.DuplicateNode("Enemy", "Enemy3");
        editor.Save();

        var tree = _project.LoadScene("res://main.tscn");
        Assert.Contains(tree.Connections, c => c is { Signal: "area_entered", From: "Enemy3/Sprite/Hitbox", To: "Enemy3", Method: "_on_hit" });
        Assert.Contains(tree.Connections, c => c is { Signal: "area_entered", From: "Enemy/Sprite/Hitbox", To: "Enemy", Method: "_on_hit" });
    }

    [Fact]
    public void DuplicateNode_DoesNotDuplicateConnectionsCrossingSubtreeBoundary()
    {
        var editor = OpenEditor();
        editor.DuplicateNode("Enemy", "Enemy3");

        var pressed = editor.Document.Connections.Where(c => c.GetAttributeString("signal") == "pressed").ToList();
        Assert.Single(pressed);
        Assert.Equal("Button", pressed[0].GetAttributeString("from"));
        Assert.Equal("Enemy", pressed[0].GetAttributeString("to"));
    }

    [Fact]
    public void DuplicateNode_RejectsNameCollidingWithSibling()
    {
        var editor = OpenEditor();
        Assert.Throws<InvalidOperationException>(() => editor.DuplicateNode("Enemy", "Enemy2"));
        Assert.Throws<InvalidOperationException>(() => editor.DuplicateNode("Enemy", "Button"));
    }

    [Fact]
    public void DuplicateNode_RejectsInvalidName()
    {
        var editor = OpenEditor();
        Assert.Throws<ArgumentException>(() => editor.DuplicateNode("Enemy", "Bad/Name"));
    }

    [Fact]
    public void DuplicateNode_MissingNode_Throws()
    {
        var editor = OpenEditor();
        Assert.Throws<InvalidOperationException>(() => editor.DuplicateNode("Ghost", "Copy"));
    }

    [Fact]
    public void DuplicateNode_NestedNode_KeepsParentAndRewritesChildren()
    {
        var editor = OpenEditor();
        editor.DuplicateNode("Enemy/Sprite", "Sprite2");
        editor.Save();

        var tree = _project.LoadScene("res://main.tscn");
        Assert.NotNull(tree.FindNode("Enemy/Sprite2"));
        Assert.NotNull(tree.FindNode("Enemy/Sprite2/Hitbox"));
        Assert.NotNull(tree.FindNode("Enemy/Sprite"));
        Assert.Null(tree.FindNode("Enemy/Sprite2/Child"));
    }
}
