using System.Collections.Generic;
using System.Text.Json.Nodes;
using Godot;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>
/// Windowed check (res://tests/shape_fill_matrix.tscn, needs a display, no game data): a shape's bitmap fill is drawn
/// through its whole matrix (x' = a*u + c*v + tx, y' = b*u + d*v + ty), mirrored and turned fills too, plain and inside a
/// scale-9 grid. The chapter book's background is one image drawn twice in a grid, the right half mirrored (a = -20); its
/// mirror was dropped in the grid and its seam showed, and a turned fill (a = d = 0, the login backgrounds) drew nothing.
/// Each quadrant of a four-colour bitmap must land where the fill matrix and the grid's map put its centre; of two fills
/// the later one draws on top.
/// Quits with 0 when all hold, else 1.
/// </summary>
public partial class ShapeFillMatrixCheck : Node
{
    static readonly Color[] Quad = { new(1, 0, 0), new(0, 1, 0), new(0, 0, 1), new(1, 1, 0) };   // top left, top right, bottom left, bottom right

    /// <summary>A 32x32 atlas: the 16x16 bitmap at (8, 8) in four 8x8 colours, the rest magenta.</summary>
    static Texture2D Atlas()
    {
        var img = Image.CreateEmpty(32, 32, false, Image.Format.Rgba8);
        img.Fill(new Color(1, 0, 1));
        for (int y = 0; y < 16; y++)
            for (int x = 0; x < 16; x++) img.SetPixel(8 + x, 8 + y, Quad[(y < 8 ? 0 : 2) + (x < 8 ? 0 : 1)]);
        return ImageTexture.CreateFromImage(img);
    }

    static JsonObject Fill(double x, double y, double a, double b, double c, double d) => new()
    {
        ["id"] = 1,
        ["matrix"] = new JsonObject { ["x"] = x, ["y"] = y, ["a"] = a, ["b"] = b == 0 ? null : b, ["c"] = c == 0 ? null : c, ["d"] = d },
    };

    static JsonObject Sym(double x, double y, double a, double b, double c, double d) => new() { ["bitmaps"] = new JsonArray(Fill(x, y, a, b, c, d)) };

    static NineCtx Grid() => new() { Grid = new Rect2(20, 20, 24, 24), Bounds = new Rect2(0, 0, 64, 64), Sx = 2.5f, Sy = 1.5f };

    /// <summary>name, fill (16 texels drawn 64 px), grid or none</summary>
    static readonly (string Name, JsonObject Sym, NineCtx Nine)[] Cases =
    {
        ("plain fill", Sym(0, 0, 80, 0, 0, 80), null),
        ("mirrored fill", Sym(64, 0, -80, 0, 0, 80), null),
        ("turned fill", Sym(64, 0, 0, 80, -80, 0), null),
        ("plain fill in a grid", Sym(0, 0, 80, 0, 0, 80), Grid()),
        ("mirrored fill in a grid", Sym(64, 0, -80, 0, 0, 80), Grid()),
        ("both-ways mirrored fill in a grid", Sym(64, 64, -80, 0, 0, -80), Grid()),
        ("turned fill in a grid", Sym(64, 0, 0, 80, -80, 0), Grid()),
        ("mirrored fill in a chained grid", Sym(64, 0, -80, 0, 0, 80),
            Grid().With(new Transform2D(new Vector2(1, 0), new Vector2(0, 1.25f), new Vector2(3, 5)))),
        ("plain fill in a mirrored chained grid", Sym(0, 0, 80, 0, 0, 80),
            Grid().With(new Transform2D(new Vector2(-1, 0), new Vector2(0, 1), new Vector2(64, 0)))),
        // fills draw in their order: the plain fill (the last) covers the mirrored one under it
        ("plain fill over a mirrored one in a grid", new JsonObject { ["bitmaps"] = new JsonArray(Fill(64, 0, -80, 0, 0, 80), Fill(0, 0, 80, 0, 0, 80)) }, Grid()),
    };

    public override async void _Ready()
    {
        var fails = new List<string>();
        GetTree().Root.ContentScaleMode = Window.ContentScaleModeEnum.Disabled;   // a canvas unit is a pixel of the shot
        var tex = Atlas();
        (Texture2D, Rect2)? Bitmap(int id) => id == 1 ? (tex, new Rect2(8, 8, 16, 16)) : null;
        AddChild(new ColorRect { Color = Colors.White, Size = new Vector2(4000, 4000) });
        var shapes = new List<(string Name, Vector2 At, Transform2D Fill, NineCtx Nine)>();
        for (int i = 0; i < Cases.Length; i++)
        {
            var (name, sym, nine) = Cases[i];
            var at = new Vector2(20 + i % 4 * 190, 20 + i / 4 * 190);
            AddChild(new ShapeNode(sym, nine, Bitmap) { Position = at });
            var fills = (JsonArray)sym["bitmaps"];
            shapes.Add((name, at, ShapeNode.FillMatrix(fills[fills.Count - 1]["matrix"]), nine));   // the last fill is the one on top
        }
        for (int i = 0; i < 4; i++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        var img = GetViewport().GetTexture().GetImage();
        foreach (var (name, at, fill, nine) in shapes)
        {
            var bad = new List<string>();
            for (int q = 0; q < 4; q++)
            {
                var texel = new Vector2(q % 2 == 0 ? 4 : 12, q < 2 ? 4 : 12);
                var p = fill * texel;
                if (nine != null) p = nine.MapPoint(p);
                var px = (at + p).Floor();
                var got = img.GetPixel((int)px.X, (int)px.Y);
                if (Mathf.Abs(got.R - Quad[q].R) > 0.1f || Mathf.Abs(got.G - Quad[q].G) > 0.1f || Mathf.Abs(got.B - Quad[q].B) > 0.1f)
                    bad.Add($"texel {texel} at {px} is {got.ToHtml(false)}, not {Quad[q].ToHtml(false)}");
            }
            GD.Print($"shape fill matrix: {name}: {(bad.Count == 0 ? "ok" : string.Join(", ", bad))}");
            if (bad.Count > 0) fails.Add(name);
        }
        GD.Print($"shape fill matrix: {(fails.Count == 0 ? "ok" : "FAIL " + string.Join("; ", fails))}");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }
}
