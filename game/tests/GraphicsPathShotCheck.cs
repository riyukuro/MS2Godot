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
/// Shot check (res://tests/graphics_path_shot.tscn, a display: needs the game data for the view's assets; args
/// <c>--dir DIR</c> for the PNG): draws the Graphics path callers' sequences through <see cref="As3View"/> and checks the
/// pixels. A filled moveTo / lineTo square with no endFill (the fill closes it), a filled triangle, a 4 px stroked line, a
/// filled quadratic, one fill over two rectangles (even-odd: a hole), the minimap storm ring (controls.Storm.drawCircle:
/// an alpha 0 fill under a 3 px ring), a letterbox bar with its hairline (entity.Matinee) and the trigger editor's
/// connection curve and state ellipse (TriggerState: 2 px strokes). Saves graphics_paths.png; quits 0 when every probe
/// holds, else 1.
/// </summary>
public partial class GraphicsPathShotCheck : Node
{
    readonly List<string> fails = new();
    string dir = "user://";

    public override async void _Ready()
    {
        var args = OS.GetCmdlineUserArgs();
        for (int i = 0; i + 1 < args.Length; i++) if (args[i] == "--dir") dir = args[i + 1];
        DirAccess.MakeDirRecursiveAbsolute(dir);
        RenderingServer.SetDefaultClearColor(new Color(0.25f, 0.25f, 0.25f));

        var rt = new Runtime();
        var layout = new JsonObject { ["movie"] = "t", ["stage"] = new JsonObject { ["width"] = 800, ["height"] = 600 }, ["symbols"] = new JsonObject(), ["root"] = new JsonObject() };
        var player = new FlashPlayer(rt, layout);
        player.Start();
        var view = new As3View(player, new UiAssets(PackSet.Shared(Settings.DataDir))) { AutoPlay = false };
        AddChild(view);

        AsSprite At(double x, double y)
        {
            var s = (AsSprite)rt.GetClass("flash.display.Sprite").Construct();
            s.x = x; s.y = y;
            player.Stage.addChild(s);
            return s;
        }

        // the repro: a filled square from moveTo / lineTo, no endFill
        var g = At(20, 20).graphics;
        g.beginFill(0xff0000);
        g.moveTo(0, 0); g.lineTo(100, 0); g.lineTo(100, 100); g.lineTo(0, 100);
        // a filled triangle
        g = At(150, 20).graphics;
        g.beginFill(0x00ff00);
        g.moveTo(0, 0); g.lineTo(100, 0); g.lineTo(0, 100); g.endFill();
        // a stroked line
        g = At(280, 20).graphics;
        g.lineStyle(4.0, 0xffff00u);
        g.moveTo(0, 50); g.lineTo(100, 50);
        // a filled curve
        g = At(410, 20).graphics;
        g.beginFill(0x0000ff);
        g.moveTo(0, 0); g.curveTo(100, 50, 0, 100); g.endFill();
        // even-odd: one fill over two rectangles
        g = At(540, 20).graphics;
        g.beginFill(0xff00ff);
        g.drawRect(0, 0, 100, 100); g.drawRect(25, 25, 50, 50); g.endFill();
        // controls.Storm.drawCircle
        g = At(100, 250).graphics;
        g.clear(); g.beginFill(0, 0); g.lineStyle(3.0, 0xffu); g.drawCircle(0, 0, 80); g.endFill();
        // entity.Matinee bar
        g = At(220, 200).graphics;
        g.lineStyle(1.0); g.beginFill(0); g.drawRect(0, 0, 200, 60);
        // TriggerState: a connection curve and a state ellipse
        g = At(460, 200).graphics;
        g.lineStyle(2.0, 0x004dffu, 1.0);
        g.moveTo(0, 0); g.curveTo(100, 150, 200, 0);
        g.drawEllipse(0, 100, 60, 45);

        view.Sync();
        for (int i = 0; i < 4; i++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        var img = GetViewport().GetTexture().GetImage();
        img.SavePng(System.IO.Path.Combine(dir, "graphics_paths.png"));

        var bg = new Color(0.25f, 0.25f, 0.25f);
        // stage points to image pixels: the window's content scale (the stretch to the design size) and the view's own
        var toImage = GetViewport().GetFinalTransform() * view.GetGlobalTransformWithCanvas();
        void Px(string what, int sx, int sy, Color want)
        {
            var at = toImage * new Vector2(sx, sy);
            int x = Math.Clamp((int)at.X, 0, img.GetWidth() - 1), y = Math.Clamp((int)at.Y, 0, img.GetHeight() - 1);
            var c = img.GetPixel(x, y);
            if (Math.Abs(c.R - want.R) + Math.Abs(c.G - want.G) + Math.Abs(c.B - want.B) > 0.1f) fails.Add($"{what} at ({sx}, {sy}): {c} not {want}");
        }
        Px("square", 70, 70, Colors.Red);
        Px("right of the square", 125, 70, bg);
        Px("triangle", 170, 40, new Color(0, 1, 0));
        Px("outside the triangle", 240, 110, bg);
        Px("stroked line", 330, 70, Colors.Yellow);
        Px("above the line", 330, 60, bg);
        Px("curve", 425, 70, Colors.Blue);
        Px("outside the curve", 470, 70, bg);
        Px("frame", 550, 30, Colors.Magenta);
        Px("hole", 590, 70, bg);
        Px("storm ring", 180, 250, Colors.Blue);
        Px("inside the storm ring", 100, 250, bg);
        Px("matinee bar", 320, 230, Colors.Black);
        Px("trigger curve", 560, 275, new Color(0, 0x4d / 255f, 1));
        GD.Print($"graphics paths shot: {(fails.Count == 0 ? "ok" : "FAIL " + string.Join("; ", fails))}");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }
}
