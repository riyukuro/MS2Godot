using System;
using System.Collections.Generic;
using Godot;
using Ms2.Formats.Options;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>
/// Field check (res://tests/shadow_switch.tscn) of the shadow rows changed in play. It opens field.tscn (args after `--`: --field XBLOCK
/// --spawn x,y,z, --mobs id[xN],..., --start LEVEL the shadowLevel the field loads with, --turn DEGREES the view turned round, --small for a card
/// that keeps the client's square, --fault one frame without the sun's shadow after each change, which must fail, --dir FOLDER for the pictures of a failed step), stops the clock and goes through the
/// choices as Apply sets them. Of every change it reads the next frames one by one: each part of each frame must look like it did before
/// or like it does after, so a frame that is black, or has no shadow where both have one, shows; and the new look must be there by the second frame.
/// Prints a line for each change; quits with 0, 1 when one fails, 2 when the field does not load.
/// </summary>
public partial class ShadowSwitchCheck : Node
{
    const int LoadFrames = 60 * 300, SettleFrames = 45, Watched = 8, By = 2, Block = 8;
    const float Off = 5f;            // of 255, the mean of a block
    const int MaxBlocks = 3;         // of 32,400: a pixel of noise is no block, a character's shadow is ten and more
    int frames;
    int start = 3;
    float turn;
    string dir, mobs;
    bool running, failed, fault;

    static readonly (int Level, int Quality)[] Steps =
    {
        (3, ShadowOptions.Medium), (3, ShadowOptions.Low), (3, ShadowOptions.High), (3, ShadowOptions.Low), (3, ShadowOptions.Medium), (3, ShadowOptions.High),
        (2, ShadowOptions.High), (2, ShadowOptions.Low), (1, ShadowOptions.Low), (2, ShadowOptions.Medium), (0, ShadowOptions.Medium), (3, ShadowOptions.High),
        (0, ShadowOptions.High), (1, ShadowOptions.High), (3, ShadowOptions.Low), (2, ShadowOptions.High), (3, ShadowOptions.High),
    };

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        var args = OS.GetCmdlineUserArgs();
        for (int i = 0; i < args.Length; i++)
            if (args[i] == "--small") Field.SunSmallSquare = true;
            else if (args[i] == "--fault") fault = true;
            else if (i + 1 == args.Length) break;
            else if (args[i] == "--start") start = args[i + 1].ToInt();
            else if (args[i] == "--turn") turn = args[i + 1].ToFloat();
            else if (args[i] == "--dir") dir = args[i + 1];
            else if (args[i] == "--mobs") mobs = args[i + 1];
        GameOptions.Current.GraphicOption.ShadowLevel = start;
        GameOptions.Current.GraphicOption.DisplayHdr = false;
        CallDeferred(MethodName.Move);
    }

    void Move()
    {
        var root = GetTree().Root;
        GetParent().RemoveChild(this);
        root.AddChild(this);
        GetTree().ChangeSceneToFile("res://field.tscn");
    }

    public override void _Process(double delta)
    {
        if (running) return;
        frames++;
        if (GetTree().CurrentScene is not Field f || !Field.LoadComplete)
        {
            if (frames > LoadFrames) { GD.Print("shadow switch: FAIL the field did not load"); GetTree().Quit(2); }
            return;
        }
        running = true;
        Run(f);
    }

    async void Run(Field f)
    {
        try
        {
            if (mobs != null) GD.Print($"shadow switch: {StandingMobs.Add(f, mobs)} monsters");
            if (turn != 0) f.SetCameraView(f.CameraDistance, null, turn);
            await ToSignal(GetTree().CreateTimer(6), SceneTreeTimer.SignalName.Timeout);
            Engine.TimeScale = 0;    // the field runs on, nothing in it moves
            await Frames(SettleFrames);
            var sun = (DirectionalLight3D)typeof(Field).GetField("sunLight", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(f);
            var before = await Picture();
            float still = Worst(await Picture(), before, before, out _, out _);
            GD.Print($"shadow switch: level {start}, {ShadowOptions.ConfigName(Settings.ShadowQuality)}, map {Field.SunMapNow}; a still picture differs by {still:F1}");
            int level = start;
            foreach (var (to, quality) in Steps)
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                if (to != level) f.ApplyShadowLevel(level = to);
                if (quality != Settings.ShadowQuality) { Settings.ShadowQuality = quality; f.ApplyShadowQuality(); }
                double apply = clock.Elapsed.TotalMilliseconds;
                var seen = new List<Image>();
                for (int i = 0; i < Watched; i++)
                {
                    if (fault && i is (3 or 4) && ShadowOptions.SunCasts(level)) sun.ShadowEnabled = i == 4;
                    seen.Add(await Picture());
                }
                await Frames(SettleFrames);
                var after = await Picture();
                int there = Watched, bright = 0, dark = 0;
                for (int i = Watched - 1; i >= 0; i--)
                {
                    Worst(seen[i], after, after, out int up, out int down);
                    if (up + down <= MaxBlocks) there = i; else break;
                }
                foreach (var image in seen)
                {
                    Worst(image, before, after, out int up, out int down);
                    bright = Math.Max(bright, up); dark = Math.Max(dark, down);
                }
                bool ok = there < By && bright <= MaxBlocks && dark <= MaxBlocks;
                if (!ok)
                {
                    failed = true;
                    if (dir != null)
                    {
                        DirAccess.MakeDirRecursiveAbsolute(dir);
                        string name = System.IO.Path.Combine(dir, $"to{to}_{ShadowOptions.ConfigName(quality)}_");
                        before.SavePng(name + "before.png"); after.SavePng(name + "after.png");
                        for (int i = 0; i < 4; i++) seen[i].SavePng(name + i + ".png");
                    }
                }
                Worst(after, before, before, out int lighter, out int darker);
                GD.Print($"shadow switch: to level {to}, {ShadowOptions.ConfigName(quality)}: map {Field.SunMapNow}, set in {apply:F1} ms, {lighter} blocks lighter and {darker} darker; there in frame {there + 1}, "
                    + $"blocks in no frame before or after: {bright} too light, {dark} too dark{(ok ? "" : " FAIL")}");
                before = after;
            }
        }
        catch (Exception e) { failed = true; GD.Print("shadow switch: FAIL " + e); }
        Engine.TimeScale = 1;
        GD.Print(failed ? "shadow switch: FAIL" : "shadow switch: ok");
        GetTree().Quit(failed ? 1 : 0);
    }

    async System.Threading.Tasks.Task Frames(int n)
    {
        for (int i = 0; i < n; i++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
    }

    /// <summary>The next frame as it is drawn.</summary>
    async System.Threading.Tasks.Task<Image> Picture()
    {
        await Frames(1);
        var image = GetViewport().GetTexture().GetImage();
        image.Convert(Image.Format.L8);
        return image;
    }

    /// <summary>How far the blocks of a picture lie outside of what they are in the two others, and how many are lighter or darker by more than <see cref="Off"/>.</summary>
    static float Worst(Image picture, Image a, Image b, out int lighter, out int darker)
    {
        byte[] p = picture.GetData(), pa = a.GetData(), pb = b.GetData();
        int w = picture.GetWidth(), h = picture.GetHeight();
        float worst = 0;
        lighter = darker = 0;
        for (int y = 0; y + Block <= h; y += Block)
            for (int x = 0; x + Block <= w; x += Block)
            {
                int s = 0, sa = 0, sb = 0;
                for (int j = 0; j < Block; j++)
                    for (int i = (y + j) * w + x, end = i + Block; i < end; i++) { s += p[i]; sa += pa[i]; sb += pb[i]; }
                const float n = Block * Block;
                float up = (s - Math.Max(sa, sb)) / n, down = (Math.Min(sa, sb) - s) / n;
                if (up > Off) lighter++;
                if (down > Off) darker++;
                worst = Math.Max(worst, Math.Max(up, down));
            }
        return worst;
    }
}
