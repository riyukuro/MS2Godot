using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Ms2Godot.Tests;

/// <summary>
/// Measurement (res://tests/sun_box_cost.tscn) of what the sun's shadow costs the graphics card in its forms (engine patches 0110 and
/// 0111). It opens field.tscn (args after `--`: --field XBLOCK --spawn x,y,z [--rounds N] [--seconds S]), lets the camera rest and
/// takes the forms in turn, <c>rounds</c> times, each for <c>seconds</c>: the map fitted to the view with the disk of 8 samples,
/// the same map with the box filter, the original's square, the area the field takes to cover the view (the same square, or a
/// larger one with its map), no shadow, and what a small card takes (the original's size with a wide border). --distance and --turn set the camera. The root viewport's measured GPU
/// time of each frame but the first quarter of a turn counts; per form it prints the median of the turns' medians, their
/// spread, and the draws and triangles of the shadow map. Then the camera goes to the lock mode and back <see cref="Switches"/> times (the map's size changes with it) and
/// the longest frame of the four after each change is held against the four before. The card's clock has to stay the same over the forms: a
/// card with little to do lowers it, so give it a constant load beside the check. Quits with 0, 2 when the field does not load; "skipped", 0 without the engine patches.
/// </summary>
public partial class SunBoxCostCheck : Node
{
    const int LoadFrames = 60 * 300, Switches = 20, SwitchFrames = 30;
    const string BoxFilterKey = "rendering/lights_and_shadows/directional_shadow/box_filter";
    static readonly StringName Method = "light_directional_set_shadow_fixed_box";
    static readonly string[] Forms = { "fit_disk_8", "fit_box_filter", "square_original", "covered", "no_shadow", "small_card" };

    int frames, round, form = -1, rounds = 6, at;
    double seconds = 1.5, left = 6;
    readonly List<double> turn = new();
    readonly List<double>[] medians = Forms.Select(_ => new List<double>()).ToArray();
    readonly List<double> before = new(), after = new(), cpuBefore = new(), cpuAfter = new();
    int switched = -1, since;
    DirectionalLight3D sun;
    Vector3 center, original, small;
    float smallBorder;
    bool smallAsked;
    int atlas;
    float distance, turned;
    readonly (ulong Calls, ulong Triangles)[] drawn = new (ulong, ulong)[Forms.Length];
    float blur;
    Rid view;

    static T Get<T>(Field f, string name) => (T)typeof(Field).GetField(name, System.Reflection.BindingFlags.NonPublic
        | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static).GetValue(f);

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        if (!RenderingServer.Singleton.HasMethod(Method)) { GD.Print("sun box cost: skipped, this engine cannot hold the sun's map to a box"); GetTree().Quit(0); return; }
        var args = OS.GetCmdlineUserArgs();
        for (int i = 0; i + 1 < args.Length; i++)
            if (args[i] == "--rounds") rounds = args[i + 1].ToInt();
            else if (args[i] == "--seconds") seconds = args[i + 1].ToFloat();
            else if (args[i] == "--distance") distance = args[i + 1].ToFloat();
            else if (args[i] == "--turn") turned = args[i + 1].ToFloat();
        GameOptions.Current.GraphicOption.ShadowLevel = 3;
        CallDeferred(MethodName.Move);
    }

    /// <summary>Turns the camera a little, so that the field looks again.</summary>
    static void Look(Field f, float turn) => f.SetCameraView(f.CameraDistance, null, turn);

    void Move()
    {
        var root = GetTree().Root;
        GetParent().RemoveChild(this);
        root.AddChild(this);
        GetTree().ChangeSceneToFile("res://field.tscn");
    }

    static double Median(List<double> v) { var s = v.OrderBy(x => x).ToArray(); return s.Length == 0 ? 0 : s[s.Length / 2]; }

    void Use(int k)
    {
        bool fit = k < 2, box = k > 0;
        ProjectSettings.SetSetting(BoxFilterKey, box);   // the engine reads it as the quality is set
        RenderingServer.DirectionalSoftShadowFilterSetQuality(RenderingServer.ShadowQuality.SoftMedium);
        RenderingServer.DirectionalShadowAtlasSetSize(fit ? 4096 : k == 3 ? atlas : Ms2.Formats.World.SunShadowBox.Atlas, true);
        sun.ShadowEnabled = k != 4;
        var cam = GetViewport().GetCamera3D();
        var size = GetViewport().GetVisibleRect().Size;
        float texel = Field.SunShadowTexel(cam.Fov, size.X / size.Y, cam.Near, Math.Min(cam.Far, sun.DirectionalShadowMaxDistance), 4096);
        float half = k == 3 ? Ms2.Formats.World.SunShadowBox.HalfOf(atlas) : Ms2.Formats.World.SunShadowBox.ClientHalf;
        sun.ShadowBlur = k == 0 ? 3.41f / (2 * texel) : k == 1 ? Ms2.Formats.World.SunShadowBox.FilterHalf / (2 * texel) : blur;
        RenderingServer.Singleton.Call(Method, sun.GetBase(), !fit, k == 3 ? center : k == 5 ? small : original, half, k == 5 ? smallBorder : Ms2.Formats.World.SunShadowBox.Fade);
    }

    public override void _Process(double delta)
    {
        frames++;
        if (GetTree().CurrentScene is not Field f || !Field.LoadComplete)
        {
            if (frames > LoadFrames) { GD.Print("sun box cost: FAIL the field did not load"); GetTree().Quit(2); }
            return;
        }
        if (switched >= 0) { Switch(f); return; }
        if (distance > 0) { f.SetCameraView(distance, null, turned); distance = 0; }
        double gpu = view.IsValid ? RenderingServer.ViewportGetMeasuredRenderTimeGpu(view) : 0;
        if (form >= 0 && left < seconds * 0.75) turn.Add(gpu);
        if ((left -= Math.Min(delta, 0.1)) > 0) return;
        if (form < 0)
        {
            sun = Get<DirectionalLight3D>(f, "sunLight");
            if (!f.SunBoxOn) { GD.Print("sun box cost: FAIL the field has no square here"); GetTree().Quit(1); return; }
            if (!smallAsked)
            {   // what a small card takes here, then what the others do
                smallAsked = true;
                if (!Field.SunSmallSquare) { Field.SunSmallSquare = true; left = 3; Look(f, 0.1f); return; }
            }
            if (Field.SunSmallSquare)
            {
                small = Get<Vector3>(f, "sunBoxCenter"); smallBorder = Get<Ms2.Formats.World.SunSquare>(f, "sunSquare").Border;
                Field.SunSmallSquare = false; left = 1; Look(f, -0.1f);
                return;
            }
            center = Get<Vector3>(f, "sunBoxCenter");
            atlas = f.SunBoxAtlas;
            Vector3 t = f.CameraTarget.Value, d = -GetViewport().GetCamera3D().GlobalBasis.Z;
            var c = Ms2.Formats.World.SunShadowBox.Center(new(t.X, t.Y, t.Z), new(d.X, d.Y, d.Z));
            original = new(c.X, c.Y, c.Z);
            GD.Print($"sun box cost: eye {GetViewport().GetCamera3D().GlobalPosition.DistanceTo(t):F0} from the target, map {atlas}, small card border {smallBorder:F0}");
            blur = sun.ShadowBlur;
            view = GetTree().Root.GetViewportRid();
            RenderingServer.ViewportSetMeasureRenderTime(view, true);
        }
        else
        {
            medians[at].Add(Median(turn));
            ulong Info(RenderingServer.ViewportRenderInfo what) => (ulong)RenderingServer.ViewportGetRenderInfo(view, RenderingServer.ViewportRenderInfoType.Shadow, what);
            drawn[at] = (Info(RenderingServer.ViewportRenderInfo.DrawCallsInFrame), Info(RenderingServer.ViewportRenderInfo.PrimitivesInFrame));
        }
        turn.Clear();
        if (++form == Forms.Length) { form = 0; round++; }
        if (round == rounds)
        {
            Use(2);
            for (int k = 0; k < Forms.Length; k++)
                GD.Print($"sun box cost: {Forms[k]}: {Median(medians[k]):F3} ms GPU ({medians[k].Min():F3} to {medians[k].Max():F3} over {rounds} turns), shadow map {drawn[k].Calls} draws {drawn[k].Triangles} triangles, {Median(medians[k]) - Median(medians[4]):+0.000} over no shadow");
            switched = 0;
            return;
        }
        // every other round goes backwards, so no form always follows the same one
        Use(at = (round & 1) == 0 ? form : Forms.Length - 1 - form);
        left = seconds;
    }

    long last;
    readonly Queue<double> recent = new();
    double worst, worstCpu;

    void Switch(Field f)
    {
        long now = System.Diagnostics.Stopwatch.GetTimestamp();
        double ms = last == 0 ? 0 : (now - last) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        last = now;
        double cpu = RenderingServer.ViewportGetMeasuredRenderTimeCpu(view) + RenderingServer.GetFrameSetupTimeCpu();
        since++;
        if (since is > SwitchFrames - 4 and <= SwitchFrames || since is > 0 and <= 4) { worst = Math.Max(worst, ms); worstCpu = Math.Max(worstCpu, cpu); }
        if (since == 4) { if (switched > 0) { after.Add(worst); cpuAfter.Add(worstCpu); } worst = worstCpu = 0; }
        if (since < SwitchFrames) return;
        before.Add(worst); cpuBefore.Add(worstCpu);
        worst = worstCpu = 0; since = 0;
        if (switched++ == Switches)
        {
            GD.Print($"sun box cost: the map's size changed {Switches} times: longest of 4 frames {Median(before):F2} ms before (most {before.Max():F2}), {Median(after):F2} after (most {after.Max():F2}); render CPU {Median(cpuBefore):F2} before (most {cpuBefore.Max():F2}), {Median(cpuAfter):F2} after (most {cpuAfter.Max():F2})");
            GetTree().Quit(0);
            return;
        }
        if ((switched & 1) == 1) f.TriggerCamera.SetSetting(f.TriggerCamera.Current);   // the lock mode starts from the follow camera's place
        f.TriggerCamera.SetMode((switched & 1) == 1 ? World.TriggerCamera.Lock : World.TriggerCamera.Target, false);
    }
}
