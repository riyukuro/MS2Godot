using System;
using System.Collections.Generic;
using System.Text.Json.Nodes;
using Godot;
using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using Ms2Godot.Ui;
using FlashPlayer = Ms2.Avm2.Flash.Player;

namespace Ms2Godot.Tests;

/// <summary>
/// Render check (res://tests/color_map.tscn, needs the game data for the view's assets and a GPU, not headless; run with
/// MS2_PERF_SYNCCHECK=1): <see cref="As3View"/> draws colour transforms with offsets and ColorMatrix filters as the
/// renderer does (<see cref="ColorMap"/>), read back from a SubViewport over red Graphics boxes. CommonSlot's gray icon
/// (setTint(0x666666, 0.9): mul 0.1, offset 91.8) draws 0.1·c + 0.36, not 0.46·c; mul 0 with offset 255 is a white
/// silhouette; a script gray-scale ColorMatrixFilter on a parent and a placement's colorMatrix filter draw the box gray;
/// a parent's offset reaches a child under it; taking the offset off draws the plain box again with no material left. A
/// transform without offsets stays a plain modulate (no material: the boxes still batch). After every sync the full check
/// sync finds nothing left to change. Quits with 0 when all hold, else 1.
/// </summary>
public partial class ColorMapCheck : Node
{
    const int W = 256, H = 32;
    Runtime rt;

    public override async void _Ready()
    {
        var fails = new List<string>();
        void Is(bool ok, string what) { if (!ok) fails.Add(what); }
        try
        {
            if (System.Environment.GetEnvironmentVariable("MS2_PERF_SYNCCHECK") == null) { GD.PrintErr("color map: set MS2_PERF_SYNCCHECK=1"); GetTree().Quit(2); return; }
            var assets = new UiAssets(PackSet.Shared(Settings.DataDir));
            rt = new Runtime();
            var layout = new JsonObject { ["movie"] = "t", ["stage"] = new JsonObject { ["width"] = W, ["height"] = H }, ["symbols"] = new JsonObject(), ["root"] = new JsonObject() };
            var player = new FlashPlayer(rt, layout);
            player.Start();
            var vp = new SubViewport { Size = new Vector2I(W, H), RenderTargetUpdateMode = SubViewport.UpdateMode.Always, TransparentBg = false };
            AddChild(vp);
            var view = new As3View(player, assets) { AutoPlay = false };
            vp.AddChild(view);
            var stage = player.Stage;
            long diffs0 = As3View.CheckDiffs;

            // 0: gray slot tint; 1: white silhouette; 2: script gray matrix on a parent; 3: placement matrix; 4: a parent's
            // offset over a child; 5: multipliers only
            var tint = Box(stage, 0);
            tint.Color = new Cx(0.1, 0.1, 0.1, 1, 91.8, 91.8, 91.8, 0);
            var white = Box(stage, 32);
            white.Color = new Cx(0, 0, 0, 1, 255, 255, 255, 0);
            var grayParent = Sprite(stage, 64);
            Box(grayParent, 0);
            var gray = new double[] { 0.3086, 0.6094, 0.082, 0, 0, 0.3086, 0.6094, 0.082, 0, 0, 0.3086, 0.6094, 0.082, 0, 0, 0, 0, 0, 1, 0 };
            var cmf = (AsColorMatrixFilter)rt.GetClass("flash.filters.ColorMatrixFilter").Construct();
            cmf.matrix = new AsArray(rt, Array.ConvertAll(gray, v => (object)v));
            grayParent.filters = new AsArray(rt, new object[] { cmf });
            var placed = Box(stage, 96);
            var jm = new JsonArray(); foreach (var v in gray) jm.Add(v);
            placed.PlaceFilters = new JsonArray(new JsonObject { ["type"] = "colorMatrix", ["matrix"] = jm });
            var outer = Sprite(stage, 128);
            outer.Color = new Cx(1, 1, 1, 1, 0, 0, 255, 0);
            var inner = Box(outer, 0);
            inner.Color = new Cx(0.5, 1, 1, 1, 0, 0, 0, 0);
            var plain = Box(stage, 160);
            plain.Color = new Cx(0.5, 0.5, 0.5, 1, 0, 0, 0, 0);
            await Frames(view);

            var img = vp.GetTexture().GetImage();
            Color Px(int x) => img.GetPixel(x + 10, H / 2);
            void Near(Color got, Color want, string what) => Is(Math.Abs(got.R - want.R) < 0.02f && Math.Abs(got.G - want.G) < 0.02f && Math.Abs(got.B - want.B) < 0.02f,
                $"{what}: drew {got} where the renderer draws {want}");
            Near(Px(0), new Color(0.46f, 0.36f, 0.36f), "gray slot tint (mul 0.1, offset 91.8)");
            Near(Px(32), new Color(1, 1, 1), "mul 0 offset 255");
            Near(Px(64), new Color(0.3086f, 0.3086f, 0.3086f), "script gray ColorMatrixFilter on the parent");
            Near(Px(96), new Color(0.3086f, 0.3086f, 0.3086f), "placement colorMatrix filter");
            Near(Px(128), new Color(0.5f, 0, 1), "a parent's blue offset after the child's red multiplier");
            Near(Px(160), new Color(0.5f, 0, 0), "multipliers only");
            Is(Content(view, plain)?.Material == null, "a transform without offsets got a material");
            Is(Holder(view, tint)?.Modulate == Colors.White, "a mapped holder is still modulated");

            // the offset taken off: the plain box again, its material gone
            tint.Color = Cx.Identity;
            outer.Color = Cx.Identity;
            await Frames(view);
            img = vp.GetTexture().GetImage();
            Near(Px(0), new Color(1, 0, 0), "offset taken off");
            Near(Px(128), new Color(0.5f, 0, 0), "parent offset taken off (the child's multiplier stays)");
            Is(Content(view, tint)?.Material == null && Content(view, inner)?.Material == null, "a material stayed after the offset was taken off");
            Is(Holder(view, inner)?.Modulate == new Color(0.5f, 1, 1), "the child's own multiplier is not its modulate again");

            // a map in a blend draws with that blend
            white.blendMode = "add";
            await Frames(view);
            Is(Content(view, white)?.Material is ShaderMaterial { Shader: { } sh } && sh.Code.Contains("blend_add"), "a map in an add blend lost the blend");
            Is(As3View.CheckDiffs == diffs0, $"the full check sync found {As3View.CheckDiffs - diffs0} changes the marked sync missed");
        }
        catch (Exception e) { fails.Add(e.ToString()); }
        foreach (var f in fails) GD.PrintErr($"color map: {f}");
        GD.Print(fails.Count == 0 ? "color map: OK" : $"color map: {fails.Count} failed");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    static Node2D Holder(As3View v, AsDisplayObject o) => v.HolderOf(o);
    static Node2D Content(As3View v, AsDisplayObject o) => v.ContentOf(o);

    async System.Threading.Tasks.Task Frames(As3View v)
    {
        v.Sync();
        for (int i = 0; i < 4; i++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
    }

    int n;
    AsSprite Sprite(AsContainer parent, double x)
    {
        var s = (AsSprite)rt.GetClass("flash.display.Sprite").Construct();
        s.name = "s" + n++;
        s.x = x;
        parent.addChild(s);
        return s;
    }

    AsSprite Box(AsContainer parent, double x)
    {
        var s = Sprite(parent, x);
        s.graphics.beginFill(0xff0000);
        s.graphics.drawRect(0, 0, 20, H);
        return s;
    }
}
