using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using Godot;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>
/// Windowed check (res://tests/shape_rect_fill.tscn, needs a display, no game data): a movie shape's vector fills that are
/// one axis-aligned rectangle batch into one canvas draw, and the shape draws the same pixels as the same fills drawn as
/// polygons (plain and through a scale-9 grid, each also under a rotated, mirrored, non-uniformly scaled and sub-pixel
/// placed parent). Most of the HUD's fills are hit-area rectangles: a quick slot has three, and each polygon took a draw
/// call of its own. Quits with 0 when both hold, else 1.
/// </summary>
public partial class ShapeRectFillCheck : Node
{
    // five rectangles (one closed with a repeated first point, one wound the other way, one at alpha 1/255 like the
    // slots' hit areas, one on fractional coordinates, one at alpha 0), a triangle, which stays a polygon, and an
    // out-and-back spur, which outlines no area and draws nothing either way
    static readonly (string Fill, float[] Pts)[] Fills =
    {
        ("#ff0000ff", new float[] { 10, 10, 90, 10, 90, 60, 10, 60, 10, 10 }),
        ("#00ff0080", new float[] { 40, 30, 40, 110, 140, 110, 140, 30 }),
        ("#00000001", new float[] { 0, 0, 160, 0, 160, 130, 0, 130 }),
        ("#ff00ffc0", new float[] { 12.5f, 70.25f, 33.75f, 70.25f, 33.75f, 95.5f, 12.5f, 95.5f }),
        ("#ffff0000", new float[] { 5, 100, 50, 100, 50, 125, 5, 125 }),
        ("#0000ffff", new float[] { 100, 10, 150, 10, 125, 50 }),
        ("#000000ff", new float[] { 60, 115, 150, 115, 150, 125, 150, 115 }),
    };

    /// <summary>The parents both routes are drawn under: none, rotated, mirrored, non-uniformly scaled, at a sub-pixel offset.</summary>
    static readonly (string Name, Transform2D T)[] Parents =
    {
        ("", Transform2D.Identity),
        (" rotated", new Transform2D(0.35f, new Vector2(120, 10))),
        (" mirrored", new Transform2D(new Vector2(-1, 0), new Vector2(0, 1), new Vector2(420, 0))),
        (" scaled 1.7x0.6", new Transform2D(new Vector2(1.7f, 0), new Vector2(0, 0.6f), Vector2.Zero)),
        (" at a sub-pixel offset", new Transform2D(new Vector2(1, 0), new Vector2(0, 1), new Vector2(0.37f, 0.81f))),
    };

    static JsonObject Sym()
    {
        var paths = new JsonArray();
        foreach (var (fill, pts) in Fills) paths.Add(new JsonObject { ["fill"] = fill, ["pts"] = new JsonArray(pts.Select(p => (JsonNode)(double)p).ToArray()) });
        return new JsonObject { ["paths"] = paths };
    }

    static NineCtx Nine() => new() { Grid = new Rect2(30, 20, 100, 90), Bounds = new Rect2(0, 0, 160, 130), Sx = 1.5f, Sy = 1.25f };

    /// <summary>The same fills drawn as polygons, through the same grid.</summary>
    partial class Polygons : Node2D
    {
        public NineCtx Grid;
        public override void _Draw()
        {
            foreach (var (fill, a) in Fills)
            {
                var pts = new Vector2[a.Length / 2];
                for (int i = 0; i < pts.Length; i++) pts[i] = new Vector2(a[2 * i], a[2 * i + 1]);
                if (Grid != null) pts = pts.Select(Grid.MapPoint).ToArray();
                if (Geometry2D.TriangulatePolygon(pts).Length > 0) DrawColoredPolygon(pts, Color.FromHtml(fill));
            }
        }
    }

    public override async void _Ready()
    {
        var fails = new List<string>();
        var vp = GetViewport().GetViewportRid();
        AddChild(new ColorRect { Color = Colors.White, Size = new Vector2(4000, 4000) });
        foreach (var (parentName, parentAt) in Parents)
        foreach (var grid in new[] { false, true })
        {
            var parent = new Node2D { Transform = parentAt };
            var shape = new ShapeNode(null, Sym(), grid ? Nine() : null) { Position = new Vector2(20, 20) };
            var polys = new Polygons { Grid = grid ? Nine() : null, Position = new Vector2(20, 20), Visible = false };
            AddChild(parent);
            parent.AddChild(shape);
            parent.AddChild(polys);
            async System.Threading.Tasks.Task<(Image Img, long Draws)> Shot()
            {
                long draws = 0;
                for (int i = 0; i < 4; i++)
                {
                    await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                    draws = RenderingServer.ViewportGetRenderInfo(vp, RenderingServer.ViewportRenderInfoType.Canvas, RenderingServer.ViewportRenderInfo.DrawCallsInFrame);
                }
                return (GetViewport().GetTexture().GetImage(), draws);
            }
            var (a, da) = await Shot();
            shape.Visible = false;
            polys.Visible = true;
            var (b, db) = await Shot();
            string what = (grid ? "scale-9 shape" : "shape") + parentName;
            // the rectangles batch (the shape takes 2 draws in all here, with the background); the polygons take one each
            if (da > db - 2) fails.Add($"{what}: {da} canvas draws, polygons {db} (the rectangles not one draw)");
            byte[] pa = a.GetData(), pb = b.GetData();
            int diff = pa.Length == pb.Length ? 0 : -1;
            for (int i = 0; diff >= 0 && i < pa.Length; i++) if (pa[i] != pb[i]) diff++;
            if (diff < 0) diff = int.MaxValue;
            if (diff > 0) fails.Add($"{what}: {diff} pixels differ from the polygons");
            GD.Print($"shape rect fill: {what} draws {da} vs polygons {db}, pixels differing {diff}");
            parent.QueueFree();
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
        GD.Print($"shape rect fill: {(fails.Count == 0 ? "ok" : "FAIL " + string.Join("; ", fails))}");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }
}
