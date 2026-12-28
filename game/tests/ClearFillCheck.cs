using System.Collections.Generic;
using System.Text.Json.Nodes;
using Godot;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/clear_fill.tscn) of a shape's fills of alpha 0 (the movies' button and slot hit areas):
/// <see cref="ShapeNode"/> leaves them out under the normal, add, subtract and the movies' multiply blends, where they change no
/// pixel, and draws them under the engine's own multiply, which multiplies the target by the fill's colour whatever its alpha. A blend set on a parent
/// clip after the shape was drawn (<see cref="MovieClipNode.ApplyBlend"/>) or on the shape itself (As3View's content
/// material) draws it again with the other choice. Quits with 0 when all hold, else 1.
/// </summary>
public partial class ClearFillCheck : Node
{
    static readonly CanvasItemMaterial mul = new() { BlendMode = CanvasItemMaterial.BlendModeEnum.Mul };

    readonly List<string> fails = new();
    Node2D holder;
    ShapeNode shape, solid, own;
    int frame;

    static ShapeNode Shape(params string[] fills)
    {
        var paths = new JsonArray();
        foreach (var f in fills) paths.Add(new JsonObject { ["fill"] = f, ["pts"] = new JsonArray(0.0, 0.0, 10.0, 0.0, 10.0, 10.0, 0.0, 10.0) });
        return new ShapeNode(new JsonObject { ["paths"] = paths }, null, _ => null);
    }

    void Is(int want, ShapeNode s, string what)
    {
        if (s.ClearFillsDrawn != want) fails.Add($"{what}: clear fills {s.ClearFillsDrawn}, want {want}");
    }

    public override void _Ready()
    {
        holder = new Node2D();
        AddChild(holder);
        holder.AddChild(shape = Shape("#00000000", "#ff000001"));
        holder.AddChild(solid = Shape("#ff0000ff"));
        AddChild(own = Shape("#20304000"));
    }

    public override void _Process(double delta)
    {
        switch (frame++)
        {
            case 1:
                Is(0, shape, "normal blend");
                Is(-1, solid, "no clear fill");
                Is(0, own, "own shape, normal blend");
                MovieClipNode.ApplyBlend(holder, 3);
                own.Material = mul;
                own.BlendChanged();
                break;
            case 3:
                Is(0, shape, "parent multiply");
                Is(1, own, "own engine multiply");
                MovieClipNode.ApplyBlend(holder, 8);
                own.Material = null;
                own.BlendChanged();
                break;
            case 5:
                Is(0, shape, "parent add");
                Is(0, own, "own multiply taken off");
                MovieClipNode.ApplyBlend(holder, 3);
                break;
            case 7:
                Is(0, shape, "parent multiply again");
                MovieClipNode.ApplyBlend(holder, 9);
                break;
            case 9:
                Is(0, shape, "parent subtract");
                GD.Print(fails.Count == 0 ? "clear fill: ok" : "clear fill: FAIL\n  " + string.Join("\n  ", fails));
                GetTree().Quit(fails.Count == 0 ? 0 : 1);
                break;
        }
    }
}
