using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Ms2.Formats.Pack;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2Godot.Ui;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Tests;

/// <summary>The two masks of the fields, the engine's beside the movie's, over a light ground: no pixel differs, at each size the window
/// takes one after the other (<c>--sizes 1920x1080,1280x720</c>), and none is drawn again while the size stays. <c>--out DIR</c> keeps the pictures.</summary>
public partial class ScreenMaskLookCheck : Node
{
    readonly List<string> fails = new();
    static void Say(string s) => GD.Print("screen mask look: " + s);
    static string Arg(string name) => MailWindowCheck.Arg(name);
    async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }

    public override void _Ready() => _ = Guarded();

    async Task Guarded()
    {
        try { await Run(); }
        catch (Exception e) { fails.Add(e.ToString()); }
        foreach (var f in fails) Say("FAIL " + f);
        Say(fails.Count == 0 ? "ALL OK" : "FAIL");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    async Task<Image> Drawn()
    {
        await Frames(2);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        var all = GetViewport().GetTexture().GetImage();
        all.Convert(Image.Format.Rgb8);
        return all;
    }

    async Task Run()
    {
        GetWindow().ContentScaleMode = Window.ContentScaleModeEnum.Disabled;
        var sizes = (Arg("--sizes") ?? "1920x1080,1280x720").Split(',').Select(s => s.Split('x')).Select(s => new Vector2I(int.Parse(s[0]), int.Parse(s[1]))).ToArray();
        var assets = UiAssets.Shared(PackSet.Shared(Settings.DataDir));
        UiCode.Load(Settings.DataDir);
        var model = new UiModel(GameTables.Shared(assets.Packs, assets.Language));
        var back = new CanvasLayer { Layer = -5 };
        back.AddChild(new ColorRect { Color = new Color(0.7f, 0.8f, 0.6f), Size = new Vector2(8000, 8000) });
        AddChild(back);
        var layer = new CanvasLayer { Offset = UiScale.MovieOrigin };
        AddChild(layer);
        foreach (string file in new[] { "BG_mask_shadow.swf", "BG_mask_shadow02.swf" })
        {
            GetWindow().Size = sizes[0];
            await Frames(3);
            string name = ScreenMaskCanvas.MovieOf(file);
            ulong from = Time.GetTicksUsec();
            var art = NativeWindowArt.Finish(NativeWindowArt.StartPart(assets, name, ScreenMaskCanvas.Ask), assets, name, ScreenMaskCanvas.Ask);
            if (art.Pictures.Broken is { } broken) { fails.Add(broken); continue; }
            Say($"{name}: the picture is there after {(Time.GetTicksUsec() - from) / 1000.0:0.0} ms");
            var part = new ScreenMaskController(file);
            var its = new MovieDialog(assets, new ScreenMaskController(file), model, sizes[0]) { OwnMovie = true };
            var own = new MovieDialog(assets, part, model, sizes[0], native: NativeScreenMask.NewHost(part));
            own.View.AddNative(part.Native.Root, () => new ScreenMaskCanvas(part.Native, name, assets, art, own.View.ResolveImage, fails.Add));
            layer.AddChild(its);
            layer.AddChild(own);
            foreach (var size in sizes)
            {
                GetWindow().Size = size;
                await Frames(4);
                foreach (var d in new[] { its, own }) d.Relayout(size);
                (its.Visible, own.Visible) = (false, true);
                using var a = await Drawn();
                (its.Visible, own.Visible) = (true, false);
                using var b = await Drawn();
                (its.Visible, own.Visible) = (false, false);
                using var none = await Drawn();
                var (apart, lines, picture) = TargetBarLookDriver.Compare(b, a, true);
                if (Arg("--out") is { } dir) picture.SavePng(Path.Combine(dir, $"{name}-{size.X}.png"));
                picture.Dispose();
                var (shade, more, plain) = TargetBarLookDriver.Compare(none, a, true);
                plain.Dispose();
                Say($"{name} {size}: {apart} pixels differ clearly, {lines} in lines one pixel wide; it changes {shade + more}");
                if (apart + lines > 0) fails.Add($"{name} {size}: {apart + lines} pixels differ");
                if (shade + more == 0) fails.Add($"{name} {size}: nothing is drawn");
                if (part.Native.Dirty) fails.Add($"{name} {size}: drawn again at rest");
            }
            its.QueueFree();
            own.QueueFree();
        }
    }
}
