using GodotMcp.Core.Parsing;
using GodotMcp.Core.Project;
using GodotMcp.Core.Scenes;
using Xunit;

namespace GodotMcp.Tests;

public class SceneEditorAddExtResourceTests : IDisposable
{
    const string Scene = """
        [gd_scene load_steps=3 format=3]

        [ext_resource type="Texture2D" path="res://icon.svg" id="1_abc"]

        [sub_resource type="RectangleShape2D" id="RectangleShape2D_1"]
        size = Vector2(4, 4)

        [node name="Main" type="Node2D"]

        [node name="Sprite" type="Sprite2D" parent="."]
        texture = ExtResource("1_abc")
        """;

    readonly string _root;
    readonly GodotProject _project;

    public SceneEditorAddExtResourceTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "godot-mcp-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
        File.WriteAllText(Path.Combine(_root, "project.godot"), "config_version=5\n\n[application]\n\nconfig/name=\"Test\"\n");
        File.WriteAllText(Path.Combine(_root, "main.tscn"), Scene);
        _project = GodotProject.Open(_root);
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    SceneEditor OpenEditor(string? scene = null)
    {
        if (scene is not null)
        {
            File.WriteAllText(Path.Combine(_root, "main.tscn"), scene);
        }

        return new SceneEditor(_project, "res://main.tscn");
    }

    [Fact]
    public void AddExtResource_ReturnsExistingIdForAlreadyReferencedPath()
    {
        var editor = OpenEditor();
        var id = editor.AddExtResource("Texture2D", "res://icon.svg");
        Assert.Equal("1_abc", id);
        Assert.Single(editor.Document.ExtResources, s => s.GetAttributeString("path") == "res://icon.svg");
        Assert.Equal(3, editor.Document.Descriptor.GetAttributeInt("load_steps"));
    }

    [Fact]
    public void AddExtResource_GeneratesUniqueIdWhenCountBasedIdIsTaken()
    {
        // One existing resource with id "2_enemy": the count-based candidate for a new
        // "enemy.gd" would be "2_enemy" again, which must not be emitted.
        var editor = OpenEditor("""
            [gd_scene load_steps=2 format=3]

            [ext_resource type="Script" path="res://other/enemy.gd" id="2_enemy"]

            [node name="Main" type="Node2D"]
            """);
        var id = editor.AddExtResource("Script", "res://enemy.gd");
        Assert.NotEqual("2_enemy", id);
        Assert.Equal(2, editor.Document.ExtResources.Select(s => s.GetAttributeString("id")).Distinct().Count());
        Assert.NotNull(editor.Document.FindExtResource(id));
        Assert.Equal("res://other/enemy.gd", editor.Document.FindExtResource("2_enemy")!.GetAttributeString("path"));
    }

    [Fact]
    public void AddExtResource_BumpsLoadStepsOnlyWhenDescriptorHasIt()
    {
        var editor = OpenEditor("""
            [gd_scene format=3]

            [node name="Main" type="Node2D"]
            """);
        editor.AddExtResource("Script", "res://enemy.gd");
        Assert.Null(editor.Document.Descriptor.GetAttribute("load_steps"));
    }

    [Fact]
    public void AddExtResource_InsertsBeforeSubResourceAndNodeSections()
    {
        var editor = OpenEditor();
        var id = editor.AddExtResource("Script", "res://enemy.gd");
        editor.Save();

        var names = editor.Document.Sections.Select(s => s.Name).ToList();
        var newIndex = editor.Document.Sections.FindIndex(s => s.GetAttributeString("id") == id);
        var lastExt = names.FindLastIndex(n => n == "ext_resource");
        Assert.Equal(lastExt, newIndex);
        Assert.True(names.IndexOf("sub_resource") > newIndex);
        Assert.True(names.IndexOf("node") > newIndex);

        var reparsed = TscnParser.Parse(File.ReadAllText(Path.Combine(_root, "main.tscn")));
        Assert.Equal(id, reparsed.FindExtResource(id)!.GetAttributeString("id"));
    }

    [Fact]
    public void AddExtResource_WithoutExtResources_PlacesSectionFirstAfterDescriptor()
    {
        var editor = OpenEditor("""
            [gd_scene load_steps=1 format=3]

            [node name="Main" type="Node2D"]
            """);
        var id = editor.AddExtResource("Script", "res://enemy.gd");
        Assert.Equal("ext_resource", editor.Document.Sections[0].Name);
        Assert.Equal(id, editor.Document.Sections[0].GetAttributeString("id"));
        Assert.Equal(2, editor.Document.Descriptor.GetAttributeInt("load_steps"));
    }
}
