using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using Godot;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>
/// Windowed check (res://tests/shape_rect_fill.tscn, needs a display, no game data): a movie shape's vector fills that are
/// one axis-aligned rectangle batch into one canvas draw, and the shape draws the same pixels as the same fills drawn as
/// polygons (plain and through a scale-9 grid). Most of the HUD's fills are hit-area rectangles: a quick slot has three,
/// and each polygon took a draw call of its own. Quits with 0 when both hold, else 1.
/// </summary>
public partial class ShapeRectFillCheck : Node
{
    // three rectangles (one closed with a repeated first point, one wound the other way, one at alpha 1/255 like the
    // slots' hit areas) and a triangle, which stays a polygon
    static readonly (string Fill, float[] Pts)[] Fills =
    {
        ("#ff0000ff", new float[] { 10, 10, 90, 10, 90, 60, 10, 60, 10, 10 }),
        ("#00ff0080", new float[] { 40, 30, 40, 110, 140, 110, 140, 30 }),
        ("#00000001", new float[] { 0, 0, 160, 0, 160, 130, 0, 130 }),
        ("#0000ffff", new float[] { 100, 10, 150, 10, 125, 50 }),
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
                DrawColoredPolygon(pts, Color.FromHtml(fill));
            }
        }
    }

    public override async void _Ready()
    {
        var fails = new List<string>();
        var vp = GetViewport().GetViewportRid();
        AddChild(new ColorRect { Color = Colors.White, Size = new Vector2(4000, 4000) });
        foreach (var grid in new[] { false, true })
        {
            var shape = new ShapeNode(null, Sym(), grid ? Nine() : null) { Position = new Vector2(20, 20) };
            var polys = new Polygons { Grid = grid ? Nine() : null, Position = new Vector2(20, 20), Visible = false };
            AddChild(shape);
            AddChild(polys);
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
            string what = grid ? "scale-9 shape" : "shape";
            // the background, one batch for the three rectangles, one for the triangle (the polygons: one each)
            if (da > db - 2) fails.Add($"{what}: {da} canvas draws, polygons {db} (the three rectangles not one draw)");
            byte[] pa = a.GetData(), pb = b.GetData();
            int diff = pa.Length == pb.Length ? 0 : -1;
            for (int i = 0; diff >= 0 && i < pa.Length; i++) if (pa[i] != pb[i]) diff++;
            if (diff < 0) diff = int.MaxValue;
            if (diff > 0) fails.Add($"{what}: {diff} pixels differ from the polygons");
            GD.Print($"shape rect fill: {what} draws {da} vs polygons {db}, pixels differing {diff}");
            shape.QueueFree();
            polys.QueueFree();
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
        GD.Print($"shape rect fill: {(fails.Count == 0 ? "ok" : "FAIL " + string.Join("; ", fails))}");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }
}
