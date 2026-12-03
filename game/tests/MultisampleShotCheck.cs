using System;
using System.Collections.Generic;
using Godot;

namespace Ms2Godot.Tests;

/// <summary>
/// Drawn check (res://tests/multisample_shot.tscn, needs a display: the bloom runs on the RenderingDevice) that the field
/// frame with multisampling on is the frame without it, but for the edges. The client draws the same frame at each
/// antialiasing value (the device's multisample type only, ms2renderservice.cpp:601-603). It opens field.tscn, waits for
/// the load, then shoots the root viewport with multisampling off, 2x, 4x and off again (the last one shows the scene held
/// still), and with each one measures the viewport's GPU and CPU render time over <see cref="Timed"/> frames, vsync off,
/// then the frame's mean colour over <see cref="Shots"/> frames, <see cref="ShotGap"/> apart (the field's own animation
/// moves one frame's mean by up to 2 of 255; the average holds within 1).
/// Then it walks the player back and forth (<see cref="Leg"/> frames each way) with multisampling off, 2x and 4x and
/// measures the same times and the frame time over <see cref="Timed"/> frames of the walk.
/// Args after `--`: the field's own (--field XBLOCK --no-npcs) and --dir SHOTDIR for msaa_off.png, msaa_2x.png,
/// msaa_4x.png and msaa_off_again.png (each step's last shot). Quits with 0 when each step's mean colour is within
/// <see cref="MaxMeanDiff"/> of the first one's, else 1; 2 when the field does not load in time.
/// </summary>
public partial class MultisampleShotCheck : Node
{
    const int LoadFrames = 60 * 300, Settle = 30, Timed = 300, Leg = 75, Shots = 20, ShotGap = 15;
    /// <summary>Per channel, of 255, between two steps' averaged means. Multisampling only blends edge pixels: the mean moves
    /// well under 1. Over 3 runs on each of two data sets the averaged steps differed by at most 0.93 (off against off again;
    /// 2x and 4x 0.33), while one frame's mean is up to 2.0 off the average (a single shot per step once failed the limit at 2.31). A
    /// multisampled frame that skips the bloom and gamma passes reads about 50 off.</summary>
    const double MaxMeanDiff = 2.0;
    static readonly (Viewport.Msaa msaa, string name)[] Steps =
    {
        (Viewport.Msaa.Disabled, "off"), (Viewport.Msaa.Msaa2X, "2x"), (Viewport.Msaa.Msaa4X, "4x"), (Viewport.Msaa.Disabled, "off_again"),
    };
    static readonly (Viewport.Msaa msaa, string name)[] Walks = { (Viewport.Msaa.Disabled, "off"), (Viewport.Msaa.Msaa2X, "2x"), (Viewport.Msaa.Msaa4X, "4x") };
    int frames, loadedAt = -1, step, wait, timed, shots, walk = -1;
    double gpu, cpu, frameMs, walked;
    Vector3 lastPos;
    Player player;
    string dir = "";
    readonly List<string> fails = new();
    double[] first, sum = new double[3];

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        if (DisplayServer.GetName() == "headless")
        {
            GD.Print("multisample shot: FAIL needs a display (the bloom passes do not run headless)");
            GetTree().Quit(2);
            return;
        }
        var args = OS.GetCmdlineUserArgs();
        for (int i = 0; i + 1 < args.Length; i++) if (args[i] == "--dir") dir = args[i + 1];
        DirAccess.MakeDirRecursiveAbsolute(dir);
        DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
        CallDeferred(MethodName.Move);
    }

    void Move()
    {
        var root = GetTree().Root;
        GetParent().RemoveChild(this);
        root.AddChild(this);
        GetTree().ChangeSceneToFile("res://field.tscn");
    }

    /// <summary>The mean of each colour channel, of 255.</summary>
    static double[] Mean(Image image)
    {
        image.Convert(Image.Format.Rgb8);
        var data = image.GetData();
        long r = 0, g = 0, b = 0;
        for (int i = 0; i + 2 < data.Length; i += 3) { r += data[i]; g += data[i + 1]; b += data[i + 2]; }
        double n = data.Length / 3;
        return new[] { r / n, g / n, b / n };
    }

    public override void _Process(double delta)
    {
        frames++;
        var root = GetTree().Root;
        if (loadedAt < 0)
        {
            if (Field.LoadComplete && GetTree().CurrentScene is Field)
            {
                loadedAt = frames;
                RenderingServer.ViewportSetMeasureRenderTime(root.GetViewportRid(), true);
                root.Msaa3D = Steps[0].msaa;
                wait = Settle;
            }
            else if (frames > LoadFrames) { GD.Print("multisample shot: FAIL the field did not load"); GetTree().Quit(2); }
            return;
        }
        if (walk >= 0) { Walk(root, delta); return; }
        if (--wait > 0) return;
        if (timed < Timed)
        {
            gpu += RenderingServer.ViewportGetMeasuredRenderTimeGpu(root.GetViewportRid());
            cpu += RenderingServer.ViewportGetMeasuredRenderTimeCpu(root.GetViewportRid());
            timed++;
            wait = 1;
            return;
        }
        var (msaa, name) = Steps[step];
        using (var image = root.GetTexture().GetImage())
        {
            var m = Mean(image);
            for (int c = 0; c < 3; c++) sum[c] += m[c];
            if (++shots < Shots) { wait = ShotGap; return; }
            image.SavePng(System.IO.Path.Combine(dir, $"msaa_{name}.png"));
        }
        var mean = new[] { sum[0] / Shots, sum[1] / Shots, sum[2] / Shots };
        sum = new double[3];
        shots = 0;
        first ??= mean;
        double diff = Math.Max(Math.Abs(mean[0] - first[0]), Math.Max(Math.Abs(mean[1] - first[1]), Math.Abs(mean[2] - first[2])));
        GD.Print($"multisample shot {name} ({msaa}): mean {mean[0]:F2} {mean[1]:F2} {mean[2]:F2} over {Shots} frames, off by {diff:F2}; " +
                 $"render gpu {gpu / Timed:F3} ms, cpu {cpu / Timed:F3} ms over {Timed} frames");
        if (diff > MaxMeanDiff) fails.Add($"{name}: mean colour off by {diff:F2} of 255");
        if (++step == Steps.Length)
        {
            player = GetTree().CurrentScene.GetNodeOrNull<Player>("Player");
            if (player == null) { Finish(); return; }
            player.ScriptDriven = true;
            walk = 0;
            root.Msaa3D = Walks[0].msaa;
            gpu = cpu = frameMs = walked = 0;
            timed = 0;
            wait = Settle;
            return;
        }
        root.Msaa3D = Steps[step].msaa;
        gpu = cpu = 0;
        timed = 0;
        wait = Settle;
    }

    /// <summary>The walk: forward and back along the camera's axis, <see cref="Leg"/> frames each way, so the player stays near the
    /// start; the settle frames walk too, so the timed frames are all mid-walk.</summary>
    void Walk(Window root, double delta)
    {
        player.Input2 = new Vector2(0, (frames / Leg) % 2 == 0 ? 1 : -1);
        if (--wait > 0) { lastPos = player.GlobalPosition; return; }
        if (timed < Timed)
        {
            gpu += RenderingServer.ViewportGetMeasuredRenderTimeGpu(root.GetViewportRid());
            cpu += RenderingServer.ViewportGetMeasuredRenderTimeCpu(root.GetViewportRid());
            frameMs += delta * 1000;
            walked += (player.GlobalPosition - lastPos).Length();
            lastPos = player.GlobalPosition;
            timed++;
            wait = 1;
            return;
        }
        var (msaa, name) = Walks[walk];
        GD.Print($"multisample walk {name} ({msaa}): render gpu {gpu / Timed:F3} ms, cpu {cpu / Timed:F3} ms, frame {frameMs / Timed:F3} ms over {Timed} frames, walked {walked:F1} units");
        if (walked < 1) fails.Add($"walk {name}: the player did not move");
        if (++walk == Walks.Length)
        {
            player.Input2 = Vector2.Zero;
            Finish();
            return;
        }
        root.Msaa3D = Walks[walk].msaa;
        gpu = cpu = frameMs = walked = 0;
        timed = 0;
        wait = Settle;
    }

    void Finish()
    {
        if (player == null) GD.Print("multisample shot: no player, the walk is not measured");
        GD.Print(fails.Count == 0 ? "multisample shot: ok" : "multisample shot: FAIL " + string.Join("; ", fails));
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }
}
