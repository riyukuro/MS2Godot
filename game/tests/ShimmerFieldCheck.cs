using System.Collections.Generic;
using Godot;

namespace Ms2Godot.Tests;

/// <summary>
/// Shimmer field check (res://tests/shimmer_field.tscn; args after `--`: --field XBLOCK --mode M [--min N]): the field's
/// heat shimmer (GitHub issue #16). After the load and its effects, every draw on Field.ShimmerLayer has the shimmer shader
/// (ms2_shimmer.gdshaderinc) and no other draw has it, at least N such draws exist (the Lavaworks haze boxes), the field's
/// fastshimmer mode M is in the ms2_shimmer global, and the shimmer option (SetShimmer @0x14125e3b0, Field.ApplyShimmer)
/// takes the layer off the field camera and puts it back. Quits with 0 when all hold, 1 when not, 2 when the field does not
/// load in time.
/// </summary>
public partial class ShimmerFieldCheck : Node
{
    const int LoadFrames = 60 * 300;
    const int SettleFrames = 120;   // the field's effect entities start after the load
    int frames, settled, min = 1;
    float mode = -1;

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        var args = OS.GetCmdlineUserArgs();
        for (int i = 0; i + 1 < args.Length; i++)
        {
            if (args[i] == "--mode") mode = float.Parse(args[i + 1]);
            if (args[i] == "--min") min = int.Parse(args[i + 1]);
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

    // field_lit's SHIMMER form (every field_lit variant holds the SHIMMER block's text) or EffectInstance.WithShimmer's tail
    static bool IsShimmer(Material m) => m is ShaderMaterial sm && sm.Shader?.Code is { } code
        && (code.Contains("#define SHIMMER\n") || code.Contains("vec4 sh = ms2_shimmer_out(col"));

    static IEnumerable<Material> Materials(GeometryInstance3D g)
    {
        if (g.MaterialOverride != null) yield return g.MaterialOverride;
        Mesh mesh = g switch
        {
            MeshInstance3D mi => mi.Mesh,
            MultiMeshInstance3D mm => mm.Multimesh?.Mesh,
            GpuParticles3D p => p.DrawPass1,
            _ => null,
        };
        if (mesh == null) yield break;
        for (int s = 0; s < mesh.GetSurfaceCount(); s++)
        {
            if (g is MeshInstance3D mi2 && mi2.GetSurfaceOverrideMaterial(s) is { } o) yield return o;
            if (mesh.SurfaceGetMaterial(s) is { } m) yield return m;
        }
    }

    public override void _Process(double delta)
    {
        frames++;
        if (!(Field.LoadComplete && GetTree().CurrentScene is Field f))
        {
            if (frames > LoadFrames) { GD.Print("shimmer field: FAIL the field did not load"); GetTree().Quit(2); }
            return;
        }
        if (++settled < SettleFrames) return;
        var fails = new List<string>();
        int shimmer = 0, other = 0;
        var stack = new Stack<Node>();
        stack.Push(f);
        while (stack.Count > 0)
        {
            var n = stack.Pop();
            foreach (var c in n.GetChildren()) stack.Push(c);
            if (n is not GeometryInstance3D g) continue;
            bool onLayer = (g.Layers & Field.ShimmerLayer) != 0;
            bool shader = false;
            foreach (var m in Materials(g)) shader |= IsShimmer(m);
            if (onLayer) shimmer++; else other++;
            if (onLayer && (g.Layers != Field.ShimmerLayer || !shader) && fails.Count < 10) fails.Add($"{g.GetPath()}: on the shimmer layer (layers {g.Layers:x}) without only it or the shimmer shader");
            if (!onLayer && shader && fails.Count < 10) fails.Add($"{g.GetPath()}: the shimmer shader off the shimmer layer (layers {g.Layers:x})");
        }
        if (shimmer < min) fails.Add($"{shimmer} shimmer draws, want at least {min}");
        var global = f.ShimmerShown;
        if (mode >= 0 && global.X != mode) fails.Add($"ms2_shimmer mode {global.X}, want {mode}");
        var cam = GetViewport().GetCamera3D();
        var g0 = new Ms2.Formats.Options.GameOption.Graphic { DisplayShimmer = false };
        f.ApplyShimmer(g0);
        uint off = cam.CullMask;
        g0.DisplayShimmer = true;
        f.ApplyShimmer(g0);
        uint on = cam.CullMask;
        if ((off & Field.ShimmerLayer) != 0 || (on & Field.ShimmerLayer) == 0 || (off | Field.ShimmerLayer) != on)
            fails.Add($"the option: camera mask off {off:x}, on {on:x}");
        foreach (var e in fails) GD.PrintErr("FAIL " + e);
        GD.Print($"shimmer field: {shimmer} shimmer draws, {other} other draws, mode {global.X}, mask off {off:x} on {on:x}: {(fails.Count == 0 ? "ok" : "FAIL")}");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }
}
