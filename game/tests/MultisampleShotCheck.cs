using System;
using System.Collections.Generic;
using Godot;

namespace Ms2Godot.Tests;

/// <summary>
/// Drawn check (res://tests/multisample_shot.tscn, needs a display: the bloom runs on the RenderingDevice) that the field
/// frame with multisampling on is the frame without it, but for the edges. The client draws the same frame at each
/// antialiasing value (the device's multisample type only, ms2renderservice.cpp:601-603). It opens field.tscn, waits for
/// the load, then shoots the root viewport with multisampling off, 2x, 4x and off again (the last one shows the scene held
/// still), and with each one measures the viewport's GPU and CPU render time over <see cref="Timed"/> frames, vsync off.
/// Args after `--`: the field's own (--field XBLOCK --no-npcs) and --dir SHOTDIR for msaa_off.png, msaa_2x.png,
/// msaa_4x.png and msaa_off_again.png. Quits with 0 when each frame's mean colour is within <see cref="MaxMeanDiff"/> of
/// the first one's, else 1; 2 when the field does not load in time.
/// </summary>
public partial class MultisampleShotCheck : Node
{
    const int LoadFrames = 60 * 300, Settle = 30, Timed = 300;
    /// <summary>Per channel, of 255. Multisampling only blends edge pixels: the mean moves well under 1.</summary>
    const double MaxMeanDiff = 2.0;
    static readonly (Viewport.Msaa msaa, string name)[] Steps =
    {
        (Viewport.Msaa.Disabled, "off"), (Viewport.Msaa.Msaa2X, "2x"), (Viewport.Msaa.Msaa4X, "4x"), (Viewport.Msaa.Disabled, "off_again"),
    };
    int frames, loadedAt = -1, step, wait, timed;
    double gpu, cpu;
    string dir = "";
    readonly List<string> fails = new();
    double[] first;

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
        using var image = root.GetTexture().GetImage();
        image.SavePng(System.IO.Path.Combine(dir, $"msaa_{name}.png"));
        var mean = Mean(image);
        first ??= mean;
        double diff = Math.Max(Math.Abs(mean[0] - first[0]), Math.Max(Math.Abs(mean[1] - first[1]), Math.Abs(mean[2] - first[2])));
        GD.Print($"multisample shot {name} ({msaa}): mean {mean[0]:F2} {mean[1]:F2} {mean[2]:F2}, off by {diff:F2}; " +
                 $"render gpu {gpu / Timed:F3} ms, cpu {cpu / Timed:F3} ms over {Timed} frames");
        if (diff > MaxMeanDiff) fails.Add($"{name}: mean colour off by {diff:F2} of 255");
        if (++step == Steps.Length)
        {
            GD.Print(fails.Count == 0 ? "multisample shot: ok" : "multisample shot: FAIL " + string.Join("; ", fails));
            GetTree().Quit(fails.Count == 0 ? 0 : 1);
            return;
        }
        root.Msaa3D = Steps[step].msaa;
        gpu = cpu = 0;
        timed = 0;
        wait = Settle;
    }
}
