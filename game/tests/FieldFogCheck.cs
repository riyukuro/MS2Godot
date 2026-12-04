using System;
using System.Globalization;
using Godot;

namespace Ms2Godot.Tests;

/// <summary>
/// Field fog check (res://tests/field_fog.tscn; args after `--`: --field XBLOCK --want NEAR,FAR,OFF): the depth fog the field
/// load sets (Field.FogShown's ms2_fog near, far and off) is the client's for the field's mapxblock: the range its shaders
/// get for LoadXBlock's range (SetFogRange's depth and max fog value under the field camera, back through
/// SCM_DEF_FOG_NEARFAR; NEAR and FAR within 1 part in 10000), and off (1) when the block has no fog element (IsFogEnabled false, so ApplyFieldFog's SetFogRange(false)). The telescope's skip
/// fog (Field.LoadedFog) is checked to carry the same switch. Quits with 0 when both agree, 1 when not, 2 when the field does
/// not load in time, and with 2 when --want is missing or not three numbers (tools/scenes/scenes.tsv gives the whole-list run
/// its two fields: Tria with a fog block, and a field with none, whose range is the constructor's 1000 and 10000,
/// fielddatacli.cpp:73-74, with the fog off).
/// </summary>
public partial class FieldFogCheck : Node
{
    const int LoadFrames = 60 * 300;
    int frames;
    string want = "";

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        var args = OS.GetCmdlineUserArgs();
        for (int i = 0; i + 1 < args.Length; i++) if (args[i] == "--want") want = args[i + 1];
        // the expected range comes from outside (tools/scenes/scenes.tsv gives each field its own): without one the check has
        // nothing to compare the shown fog with, so it says so at the start, not by an exception on every frame
        if (!Wanted(want, out _))
        {
            GD.Print($"field fog: FAIL --want NEAR,FAR,OFF after \"--\" is missing or not three numbers (got '{want}')");
            SetProcess(false);
            GetTree().Quit(2);
            return;
        }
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
        if (!(Field.LoadComplete && GetTree().CurrentScene is Field f))
        {
            if (frames > LoadFrames) { GD.Print("field fog: FAIL the field did not load"); GetTree().Quit(2); }
            return;
        }
        var shown = f.FogShown.Split(' ')[0];
        Wanted(want, out var w);
        var g = Array.ConvertAll(shown.Split(','), s => float.Parse(s, CultureInfo.InvariantCulture));
        var lf = f.LoadedFog;
        bool ok = g.Length == 3 && w.Length == 3 && Near(g[0], w[0]) && Near(g[1], w[1]) && g[2] == w[2] && lf.Fog == (w[2] == 0f);
        GD.Print($"field fog: shown {shown} want {want}, loaded fog {lf.Fog} {lf.FogNear} {lf.FogFar}: {(ok ? "ok" : "FAIL")}");
        GetTree().Quit(ok ? 0 : 1);
    }

    static bool Wanted(string text, out float[] values)
    {
        var parts = text.Split(',');
        values = new float[parts.Length];
        for (int i = 0; i < parts.Length; i++)
            if (!float.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out values[i])) return false;
        return values.Length == 3;
    }

    static bool Near(float a, float b) => MathF.Abs(a - b) <= 1e-4f * MathF.Max(1f, MathF.Abs(b));
}
