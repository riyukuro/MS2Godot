using System;
using System.Collections.Generic;
using Godot;
using Ms2.Net.Packets;

namespace Ms2Godot.Tests;

/// <summary>
/// Field check (res://tests/day_night.tscn) of the day and night cycle (<see cref="Settings.DayNight"/>): it opens field.tscn
/// (args after `--`: --field XBLOCK [--spawn x,y,z] [--view DIST [--pitch DEG] [--turn DEG]] --dir SHOTDIR --label NAME
/// [--times T,T,..] [--night 0..100] [--off] [--rt on] [--shadow-level N] [--probe FRAMES]), waits for the load and a settle, then forces each
/// time of day in turn (default noon, dusk, night, dawn: 0.5,0.74,0,0.26) and saves NAME_tTTT.png from the same camera.
/// With --off the option stays off: the check wants the cycle not running and saves NAME_off.png. --rt on turns the ray traced
/// sun shadow and occlusion on. --probe samples the root viewport's render rows (RenderProbe: GPU and render CPU ms) over that
/// many frames at each time. Each time prints the sun's direction and the ambient the shaders read, and the check wants every
/// time after the first to differ from noon (the cycle moved the light) and noon to keep the field's own sun direction.
/// Then (not with --off) the server step: at night it sets a foreign ambient and sun colour as field properties 8 and 9 do
/// (the server's colour must be shown), then the field's own colours again, byte-rounded as the server sends them (the
/// cycle's night colours must come back, also after the next step), and the getters a server fade starts from must read the
/// shown colours; last a fade from a foreign colour back to the field's own (kinds 8 and 9 with the flag) must head for the
/// night tint and end on it. The effects' own light (ms2_fx_*) must be on with the same colours, the field's own, at every
/// time while the cycle runs, and off with --off. Quits with 0, 1 when a check fails, or 2 when the field does not load.
/// </summary>
public partial class DayNightCheck : Node
{
    const int LoadFrames = 60 * 300, Settle = 90, PerTime = 45;
    int frames, wait = -1, index, probeFrames, sampled;
    string dir = "", label = "daynight";
    float view = -1;
    float? pitch, turn;
    bool off, failed;
    Vector3? fxAmbient;
    double[] times = { 0.5, 0.74, 0, 0.26 };
    Field field;
    RenderProbe probe;
    Vector3 noonDir;
    int serverStage;
    Color nightEnv, nightAmb, nightSun;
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
            if (args[i] == "--night") Settings.NightBrightness = int.Parse(args[i + 1], c);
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
        if (serverStage > 0)
        {
            try { ServerStep(); }
            catch (Exception e) { Fail("server step: " + e); Finish(); }
            return;
        }
        string name = off ? "off" : $"t{(int)Math.Round(times[index] * 1000):000}";
        Shot(name);
        if (off) { Finish(); return; }
        if (++index >= times.Length) { serverStage = 1; field.ForceDayNightTime(0); wait = 5; return; }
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
        float glow = Field.NightGlowShown;
        var tone = Field.EnvToneShown;
        row += $" night glow {glow:0.00} env tone {tone.X:0.000},{tone.Y:0.000},{tone.Z:0.000}";
        var ts = field.TimeShownCounts;
        row += $" timed night {ts.nightShown}/{ts.night} day {ts.dayShown}/{ts.day}";
        float stars = field.BackdropStars;
        row += $" stars {stars:0.00}";
        var night = field.BackdropNight;
        if (night.has) row += $" night picture {night.share:0.00}";
        var moon = field.BackdropMoon;
        row += $" moon {moon.W:0.00} at {moon.X:0.000},{moon.Y:0.000}";
        if (moon.W > 0f && GetViewport().GetCamera3D() is { } cam)
        {
            // the moon's place against the camera's facing: it hangs in front, so its shadows fall towards the viewer
            var fw = -cam.GlobalBasis.Z; var to = -d;
            row += $" moon az {Mathf.RadToDeg(Mathf.Atan2(fw.X * to.Z - fw.Z * to.X, fw.X * to.X + fw.Z * to.Z)):0.0} elev {Mathf.RadToDeg(Mathf.Asin(to.Y)):0.0}";
        }
        row += FxRow();
        if (probe != null && probe.Frames > 0) row += " | " + probe.Line();
        GD.Print(row);
        rows.Add(row);
        if (off)
        {
            if (glow != 0f) Fail("the lamp parts glow with the option off");
            if (tone != Vector3.One) Fail("the env highlight is toned with the option off");
            if (ts.night + ts.day != 0) Fail("day-only or night-only effects are taken with the option off");
            if (stars > 0f) Fail("the backdrop shows stars with the option off");
            if (night.has || night.share != 0f) Fail("the night picture is there with the option off");
            if (moon.W != 0f) Fail("the backdrop shows the moon with the option off");
            return;
        }
        if (Math.Abs(glow - Ms2.Formats.World.DayNight.Glow(Ms2.Formats.World.DayNight.At(times[index], Settings.NightBrightness))) > 1e-4f) Fail($"the lamp glow at {name} is not the cycle's");
        var want = Ms2.Formats.World.DayNight.EnvTone(Ms2.Formats.World.DayNight.At(times[index], Settings.NightBrightness));
        if (!tone.IsEqualApprox(new Vector3(want.X, want.Y, want.Z))) Fail($"the env highlight tone at {name} is not the cycle's");
        float share = Ms2.Formats.World.DayNight.At(times[index], Settings.NightBrightness).Night;
        if (night.has && (Math.Abs(night.share - share) > 1e-4f || stars > 0f || moon.W > 0f)) Fail($"the night picture at {name} is not the cycle's, or has the cycle's stars or moon on it");
        if (!night.has && !float.IsNaN(stars) && Math.Abs(stars - Ms2.Formats.World.DayNight.Stars(Ms2.Formats.World.DayNight.At(times[index], Settings.NightBrightness))) > 1e-4f) Fail($"the backdrop stars at {name} are not the cycle's");
        if (field.BackdropHere && !night.has && Math.Abs(moon.W - Ms2.Formats.World.DayNight.MoonDisc(Ms2.Formats.World.DayNight.At(times[index], Settings.NightBrightness))) > 1e-4f
            && moon != Vector4.Zero) Fail($"the moon disc at {name} is not the cycle's");
        if (moon.W > 0f && !Ms2.Formats.World.DayNight.At(times[index], Settings.NightBrightness).Moon) Fail($"the moon disc shows by day at {name}");
        bool isNight = Ms2.Formats.World.DayNight.At(times[index], Settings.NightBrightness).Night >= Ms2.Formats.World.TimeShow.Threshold;
        if (ts.nightShown != (isNight ? ts.night : 0) || ts.dayShown != (isNight ? 0 : ts.day)) Fail($"the day-only or night-only effects at {name} do not follow the hour");
        if (Math.Abs(times[index] - 0.5) < 1e-6)
        {
            noonDir = d;
            if ((d - field.DayNightOwnSunDir).Length() > 1e-3f) Fail("noon moved the sun off the field's own direction");
        }
        else if (index > 0 && noonDir != Vector3.Zero && d.IsEqualApprox(noonDir)) Fail($"the sun did not move at {name}");
        if (d.Y >= 0) Fail($"the light does not shine down at {name}");
    }

    /// <summary>The effects' own-light state against the option's.</summary>
    string FxRow()
    {
        bool own = Field.FxOwnShown;
        if (own == off) Fail($"the effects' own light is {(off ? "on with the option off" : "off while the cycle runs")}");
        string row = $" fx own {(own ? 1 : 0)}";
        if (!off)
        {
            var a = Field.FxAmbientShown;
            row += $" fx ambient {a.X:0.000},{a.Y:0.000},{a.Z:0.000}";
            if (fxAmbient == null) fxAmbient = a;
            else if (!a.IsEqualApprox(fxAmbient.Value)) Fail("the effects' ambient follows the hour");
        }
        return row;
    }

    Ms2.Ui.Hud.IFieldLights Lights => this.field;   // "this.": in an accessor a bare field is the property's own backing field

    Color EnvAmbient() =>
        (GetViewport().GetCamera3D()?.GetWorld3D()?.Environment ?? GetViewport().World3D?.Environment)?.AmbientLightColor ?? default;

    static Color Of(System.Numerics.Vector3 v) => new(v.X, v.Y, v.Z);
    static System.Numerics.Vector3 Bytes(Color c) =>
        new(MathF.Round(c.R * 255) / 255, MathF.Round(c.G * 255) / 255, MathF.Round(c.B * 255) / 255);
    static bool Near(Color a, Color b) => Math.Abs(a.R - b.R) < 0.01f && Math.Abs(a.G - b.G) < 0.01f && Math.Abs(a.B - b.B) < 0.01f;
    static string Rgb(Color c) => $"{c.R:0.000},{c.G:0.000},{c.B:0.000}";

    /// <summary>The server step at night: a foreign colour wins, the field's own colour re-sent hands the light back.</summary>
    void ServerStep()
    {
        if (serverStage == 1)
        {
            nightEnv = EnvAmbient(); nightAmb = Of(Lights.Ambient); nightSun = Of(Lights.Sun);
            GD.Print($"day/night check: server night own ambient {Rgb(field.DayNightOwnAmbient)} shown {Rgb(nightAmb)} env {Rgb(nightEnv)}"
                + $" own sun {Rgb(field.DayNightOwnSun)} shown {Rgb(nightSun)}");
            if (Near(nightAmb, field.DayNightOwnAmbient)) Fail("the ambient getter reads the untinted colour at night");
            if (Near(nightSun, field.DayNightOwnSun)) Fail("the sun getter reads the untinted colour at night");
            if (!Near(nightEnv, nightAmb)) Fail("the ambient getter is not the colour shown");
            var foreign = new Color(0.9f, 0.2f, 0.2f);
            Lights.Ambient = new(foreign.R, foreign.G, foreign.B);
            Lights.Sun = new(foreign.R, foreign.G, foreign.B);
            GD.Print($"day/night check: server foreign env {Rgb(EnvAmbient())} ambient {Rgb(Of(Lights.Ambient))} sun {Rgb(Of(Lights.Sun))}");
            if (!Near(EnvAmbient(), foreign) || !Near(Of(Lights.Ambient), foreign)) Fail("a server ambient does not win over the cycle");
            if (!Near(Of(Lights.Sun), foreign)) Fail("a server sun does not win over the cycle");
            Lights.Ambient = Bytes(field.DayNightOwnAmbient);   // the field's own colour, as the server's bytes carry it
            Lights.Sun = Bytes(field.DayNightOwnSun);
            field.ForceDayNightTime(0);   // the next step
            serverStage = 2; wait = 5;
            return;
        }
        var env = EnvAmbient(); var amb = Of(Lights.Ambient); var sun = Of(Lights.Sun);
        GD.Print($"day/night check: server own re-sent env {Rgb(env)} ambient {Rgb(amb)} sun {Rgb(sun)}");
        if (!Near(env, nightEnv) || !Near(amb, nightAmb)) Fail("the cycle did not take the ambient back after the field's own was re-sent");
        if (!Near(sun, nightSun)) Fail("the cycle did not take the sun back after the field's own was re-sent");
        FadeStep();
        Finish();
    }

    /// <summary>A server fade (field property kinds 8 and 9 with the flag) from a foreign colour back to the field's own at night:
    /// the frames head for the cycle's night tint, and the end is that tint with the cycle driving the light again (no snap).</summary>
    void FadeStep()
    {
        var props = new Ms2.Ui.Hud.FieldProperties { Lights = Lights };
        var foreign = new Color(0.9f, 0.2f, 0.2f);
        byte B(float v) => (byte)MathF.Round(v * 255);
        props.Apply(new FieldPropertyMessage.Add(new FieldProperty.AmbientLight(B(foreign.R), B(foreign.G), B(foreign.B), false, 0)));
        props.Apply(new FieldPropertyMessage.Add(new FieldProperty.DirectionalLight(B(foreign.R), B(foreign.G), B(foreign.B), 0, 0, 0, false, 0)));
        var from = Of(Lights.Ambient); var sunFrom = Of(Lights.Sun);
        Color own = field.DayNightOwnAmbient, ownSun = field.DayNightOwnSun;
        props.Apply(new FieldPropertyMessage.List(new FieldProperty[]
        {
            new FieldProperty.AmbientLight(B(own.R), B(own.G), B(own.B), true, 1),
            new FieldProperty.DirectionalLight(B(ownSun.R), B(ownSun.G), B(ownSun.B), 0, 0, 0, true, 1),
        }));
        props.StepLights(0.75f);
        Color mid = Of(Lights.Ambient), sunMid = Of(Lights.Sun);
        props.StepLights(0.25f);
        Color end = Of(Lights.Ambient), sunEnd = Of(Lights.Sun), env = EnvAmbient();
        GD.Print($"day/night check: server fade from {Rgb(from)} at 0.75 {Rgb(mid)} end {Rgb(end)} env {Rgb(env)} tint {Rgb(nightAmb)}"
            + $" sun at 0.75 {Rgb(sunMid)} end {Rgb(sunEnd)} tint {Rgb(nightSun)}");
        if (!Near(mid, from.Lerp(nightAmb, 0.75f))) Fail("a fade back to the field's own ambient does not head for the night tint");
        if (!Near(sunMid, sunFrom.Lerp(nightSun, 0.75f))) Fail("a fade back to the field's own sun does not head for the night tint");
        if (!Near(end, nightAmb) || !Near(env, nightAmb)) Fail("a fade back to the field's own ambient does not end on the night tint");
        if (!Near(sunEnd, nightSun)) Fail("a fade back to the field's own sun does not end on the night tint");
    }

    void Fail(string why) { failed = true; GD.Print("day/night check: FAIL " + why); }

    void Finish()
    {
        GD.Print($"day/night check: {(failed ? "FAIL" : "OK")} {label} ({rows.Count} shots)");
        GetTree().Quit(failed ? 1 : 0);
    }
}
