using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Ms2.Formats.Options;

namespace Ms2Godot.Tests;

/// <summary>
/// Measurement (res://tests/sun_level_cost.tscn) of the shadow qualities, through the field's own code. It opens field.tscn (args after
/// `--`: --field XBLOCK --spawn x,y,z --dir SHOTDIR [--mobs id[xN],...] [--rounds N] [--seconds S] [--views a,b] [--forms a,b]). In each of
/// <see cref="Views"/> every form is taken in turn, <c>rounds</c> times, every other round backwards, each for <c>seconds</c> after the
/// camera's square has settled. Per form it prints the median of the turns' medians of the picture's GPU time, their spread, the draws
/// and triangles of the shadow map, the map and the square, and in the first round it saves VIEW-FORM.png. The card's clock has to
/// stay the same over the forms. Quits with 0, 2 when the field does not load.
/// </summary>
public partial class SunLevelCostCheck : Node
{
    const int LoadFrames = 60 * 300;
    const double Settle = 6, Change = 0.4;
    static readonly (string Name, float Distance, float Turn, bool Wide)[] Views =
        { ("default", 0, 0, false), ("turned", 0, 180, false), ("far", 9999, 0, false), ("wide", 9999, 0, true) };
    static readonly (string Name, SunMapLevel? Level, bool Small)[] Forms =
    {
        ("none", null, false), ("high", ShadowOptions.MapOf(ShadowOptions.High), false), ("high_small_card", ShadowOptions.MapOf(ShadowOptions.High), true),
        ("medium", ShadowOptions.MapOf(ShadowOptions.Medium), false), ("medium_small_card", ShadowOptions.MapOf(ShadowOptions.Medium), true),
        ("low", ShadowOptions.MapOf(ShadowOptions.Low), false),
        ("map_8192", new(8192, 8192, 0), false),
    };

    int frames, view, form = -1, round, rounds = 4;
    double seconds = 1.2, left = Settle;
    string dir = "", mobs = "";
    string[] views, forms;
    (string Name, float Distance, float Turn, bool Wide)[] at;
    (string Name, SunMapLevel? Level, bool Small)[] take;
    readonly List<double> turn = new();
    List<double>[] medians;
    string[] said;
    bool ready, small;
    float turned, start;
    int range, lens;
    Rid port;

    static T Get<T>(Field f, string name) => (T)typeof(Field).GetField(name, System.Reflection.BindingFlags.NonPublic
        | System.Reflection.BindingFlags.Instance).GetValue(f);
    static double Median(List<double> v) { var s = v.OrderBy(x => x).ToArray(); return s.Length == 0 ? 0 : s[s.Length / 2]; }

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        var args = OS.GetCmdlineUserArgs();
        for (int i = 0; i + 1 < args.Length; i++)
            if (args[i] == "--rounds") rounds = args[i + 1].ToInt();
            else if (args[i] == "--seconds") seconds = args[i + 1].ToFloat();
            else if (args[i] == "--dir") dir = args[i + 1];
            else if (args[i] == "--mobs") mobs = args[i + 1];
            else if (args[i] == "--views") views = args[i + 1].Split(',');
            else if (args[i] == "--forms") forms = args[i + 1].Split(',');
        at = Views.Where(v => views == null || views.Contains(v.Name)).ToArray();
        take = Forms.Where(f => forms == null || forms.Contains(f.Name)).ToArray();
        medians = take.Select(_ => new List<double>()).ToArray();
        said = new string[take.Length];
        small = Field.SunSmallSquare;
        GameOptions.Current.GraphicOption.ShadowLevel = 3;
        CallDeferred(MethodName.Move);
    }

    void Move()
    {
        var root = GetTree().Root;
        GetParent().RemoveChild(this);
        root.AddChild(this);
        GetTree().ChangeSceneToFile("res://field.tscn");
    }

    int Now => (round & 1) == 0 ? form : take.Length - 1 - form;

    void Use(Field f)
    {
        var (_, level, smallCard) = take[Now];
        Field.SunSmallSquare = smallCard; Field.SunTrial = level;
        f.ApplyShadowLevel(level == null ? 0 : 3);
        f.ApplyShadowQuality();
        left = Change + seconds;
        turn.Clear();
    }

    void Look(Field f)
    {
        var v = at[view];
        // the widest zoom range and lens of the options: the view then needs more than the double square
        Settings.CameraZoomMax = v.Wide ? 250 : range; Settings.CameraFovOffset = v.Wide ? 100 : lens;
        f.ApplyExperimentalCamera();
        f.SetCameraView(v.Distance > 0 ? v.Distance : start, null, v.Turn - turned);
        turned = v.Turn;
        form = -1; round = 0; left = Settle;
        foreach (var m in medians) m.Clear();
    }

    public override void _Process(double delta)
    {
        frames++;
        if (GetTree().CurrentScene is not Field f || !Field.LoadComplete)
        {
            if (frames > LoadFrames) { GD.Print("sun level cost: FAIL the field did not load"); GetTree().Quit(2); }
            return;
        }
        if (!ready)
        {
            ready = true; start = f.CameraDistance; range = Settings.CameraZoomMax; lens = Settings.CameraFovOffset;
            port = GetTree().Root.GetViewportRid();
            RenderingServer.ViewportSetMeasureRenderTime(port, true);
            if (mobs != "") GD.Print($"sun level cost: {StandingMobs.Add(f, mobs)} monsters");
            Look(f);
        }
        if (form >= 0 && left < seconds) turn.Add(RenderingServer.ViewportGetMeasuredRenderTimeGpu(port));
        if ((left -= Math.Min(delta, 0.1)) > 0) return;
        if (form >= 0)
        {
            medians[Now].Add(Median(turn));
            ulong Info(RenderingServer.ViewportRenderInfo what) => (ulong)RenderingServer.ViewportGetRenderInfo(port, RenderingServer.ViewportRenderInfoType.Shadow, what);
            said[Now] = $"shadow map {Info(RenderingServer.ViewportRenderInfo.DrawCallsInFrame)} draws {Info(RenderingServer.ViewportRenderInfo.PrimitivesInFrame)} triangles, side {Field.SunMapNow}, square {f.SunBoxAtlas}, border {Get<Ms2.Formats.World.SunSquare>(f, "sunSquare").Border:F0}";
            if (round == 0 && dir != "") { GetTree().Root.GetTexture().GetImage().SavePng($"{dir}/{at[view].Name}-{take[Now].Name}.png"); }
        }
        if (++form == take.Length) { form = 0; round++; }
        if (round < rounds) { Use(f); return; }
        double none = Median(medians[0]);
        for (int k = 0; k < take.Length; k++)
            GD.Print($"sun level cost: {at[view].Name}: {take[k].Name}: {Median(medians[k]):F3} ms GPU ({medians[k].Min():F3} to {medians[k].Max():F3}), {Median(medians[k]) - none:+0.000} over {take[0].Name}, {said[k]}");
        if (++view < at.Length) { Look(f); return; }
        Field.SunTrial = null; Field.SunSmallSquare = small;
        GetTree().Quit(0);
    }
}
