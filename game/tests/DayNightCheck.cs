using System;
using System.Collections.Generic;
using Godot;

namespace Ms2Godot.Tests;

/// <summary>
/// Field check (res://tests/day_night.tscn) of the day and night cycle (<see cref="Settings.DayNight"/>): it opens field.tscn
/// (args after `--`: --field XBLOCK [--spawn x,y,z] [--view DIST [--pitch DEG] [--turn DEG]] --dir SHOTDIR --label NAME
/// [--times T,T,..] [--off] [--rt on] [--shadow-level N] [--probe FRAMES]), waits for the load and a settle, then forces each
/// time of day in turn (default noon, dusk, night, dawn: 0.5,0.74,0,0.26) and saves NAME_tTTT.png from the same camera.
/// With --off the option stays off: the check wants the cycle not running and saves NAME_off.png. --rt on turns the ray traced
/// sun shadow and occlusion on. --probe samples the root viewport's render rows (RenderProbe: GPU and render CPU ms) over that
/// many frames at each time. Each time prints the sun's direction and the ambient the shaders read, and the check wants every
/// time after the first to differ from noon (the cycle moved the light) and noon to keep the field's own sun direction.
/// Quits with 0, 1 when a check fails, or 2 when the field does not load.
/// </summary>
public partial class DayNightCheck : Node
{
    const int LoadFrames = 60 * 300, Settle = 90, PerTime = 45;
    int frames, wait = -1, index, probeFrames, sampled;
    string dir = "", label = "daynight";
    float view = -1;
    float? pitch, turn;
    bool off, failed;
    double[] times = { 0.5, 0.74, 0, 0.26 };
    Field field;
    RenderProbe probe;
    Vector3 noonDir;
    readonly List<string> rows = new();

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        var args = OS.GetCmdlineUserArgs();
        var c = System.Globalization.CultureInfo.InvariantCulture;
        int shadowLevel = 3;
        bool rt = false;
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--off") off = true;
            if (i + 1 >= args.Length) continue;
            if (args[i] == "--dir") dir = args[i + 1];
            if (args[i] == "--label") label = args[i + 1];
            if (args[i] == "--view") view = float.Parse(args[i + 1], c);
            if (args[i] == "--pitch") pitch = float.Parse(args[i + 1], c);
            if (args[i] == "--turn") turn = float.Parse(args[i + 1], c);
            if (args[i] == "--rt") rt = args[i + 1] == "on";
            if (args[i] == "--shadow-level") shadowLevel = int.Parse(args[i + 1], c);
            if (args[i] == "--probe") probeFrames = int.Parse(args[i + 1], c);
            if (args[i] == "--times") times = Array.ConvertAll(args[i + 1].Split(','), t => double.Parse(t, c));
        }
        Settings.DayNight = !off;   // the field reads it as it loads
        Settings.RtShadows = rt;
        Settings.RtAo = rt;
        GameOptions.Current.GraphicOption.ShadowLevel = shadowLevel;
        DirAccess.MakeDirRecursiveAbsolute(dir);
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
        frames++;
        if (wait < 0)
        {
            if (Field.LoadComplete && GetTree().CurrentScene is Field f)
            {
                field = f;
                if (view > 0 || turn != null) f.SetCameraView(view > 0 ? view : 1100, pitch, turn);
                if (probeFrames > 0) probe = new RenderProbe(GetViewport(), true);
                if (off)
                {
                    if (f.DayNightActive) Fail("the cycle runs with the option off");
                }
                else if (!f.DayNightActive) { Fail("the cycle does not run on this field"); GetTree().Quit(1); return; }
                else f.ForceDayNightTime(times[0]);
                wait = Settle;
            }
            else if (frames > LoadFrames) { GD.Print("day/night check: FAIL the field did not load"); GetTree().Quit(2); }
            return;
        }
        if (probe != null && wait <= probeFrames) { if (sampled++ == 0) probe.Reset(); probe.Sample(); }
        if (--wait > 0) return;
        string name = off ? "off" : $"t{(int)Math.Round(times[index] * 1000):000}";
        Shot(name);
        if (off || ++index >= times.Length) { Finish(); return; }
        field.ForceDayNightTime(times[index]);
        wait = PerTime + Math.Max(0, probeFrames);
        sampled = 0;
    }

    void Shot(string name)
    {
        GetViewport().GetTexture().GetImage().SavePng(System.IO.Path.Combine(dir, label + "_" + name + ".png"));
        var d = field.DayNightSunDir;
        var env = GetViewport().GetCamera3D()?.GetWorld3D()?.Environment ?? GetViewport().World3D?.Environment;
        Color amb = env?.AmbientLightColor ?? default, bg = env?.BackgroundColor ?? default;
        string row = $"day/night check: {label} {name} time {field.DayNightTime:0.000} sun dir {d.X:0.000},{d.Y:0.000},{d.Z:0.000}"
            + $" env ambient {amb.R:0.000},{amb.G:0.000},{amb.B:0.000} clear {bg.R:0.000},{bg.G:0.000},{bg.B:0.000}";
        if (probe != null && probe.Frames > 0) row += " | " + probe.Line();
        GD.Print(row);
        rows.Add(row);
        if (off) return;
        if (Math.Abs(times[index] - 0.5) < 1e-6) noonDir = d;
        else if (index > 0 && noonDir != Vector3.Zero && d.IsEqualApprox(noonDir)) Fail($"the sun did not move at {name}");
        if (d.Y >= 0) Fail($"the light does not shine down at {name}");
    }

    void Fail(string why) { failed = true; GD.Print("day/night check: FAIL " + why); }

    void Finish()
    {
        GD.Print($"day/night check: {(failed ? "FAIL" : "OK")} {label} ({rows.Count} shots)");
        GetTree().Quit(failed ? 1 : 0);
    }
}
