using Godot;
using Ms2.Formats.Options;

namespace Ms2Godot.Tests;

/// <summary>
/// Check (res://tests/brightness_check.tscn, needs a display) of the brightness option on the drawn screen: a mid-grey
/// (128) screen shows 128 at the default 1, 168 at 41 and 88 at -39 (the client's gamma ramp, input + n - 1 over
/// the client's reset value), and 255 / 0 clamped at the extremes. Quits with 0 when it holds, else 1.
///   godot-mono --path . res://tests/brightness_check.tscn [-- --shots &lt;dir&gt;]
/// </summary>
public partial class BrightnessCheck : Node
{
    public override async void _Ready()
    {
        var back = new CanvasLayer { Layer = 0 };
        var grey = new ColorRect { Color = new Color(128 / 255f, 128 / 255f, 128 / 255f) };
        grey.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        back.AddChild(grey);
        AddChild(back);
        var overlay = GetNode<ScreenBrightness>("/root/ScreenBrightness");
        string shots = null;
        var args = OS.GetCmdlineUserArgs();
        for (int i = 0; i + 1 < args.Length; i++) if (args[i] == "--shots") shots = args[i + 1];
        int fails = 0;
        foreach (var (n, expect) in new[] { (1, 128), (41, 168), (-39, 88), (300, 255), (-300, 0), (1, 128) })
        {
            overlay.Apply(n);
            for (int f = 0; f < 4; f++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            var img = GetViewport().GetTexture().GetImage();
            var px = img.GetPixel(img.GetWidth() / 2, img.GetHeight() / 2);
            int got = Mathf.RoundToInt(px.R * 255f);
            bool ok = System.Math.Abs(got - expect) <= 1 && System.Math.Abs(Mathf.RoundToInt(px.B * 255f) - expect) <= 1;
            if (!ok) fails++;
            GD.Print($"brightness: {(ok ? "ok" : "FAIL")} n {n} expect {expect} got {got} (ramp {GraphicBrightness.Ramp(n - GraphicBrightness.Baseline, 128)})");
            if (shots != null) img.SavePng($"{shots}/brightness_{n}.png");
        }
        GD.Print(fails == 0 ? "brightness: PASS" : "brightness: FAIL");
        GetTree().Quit(fails == 0 ? 0 : 1);
    }
}
