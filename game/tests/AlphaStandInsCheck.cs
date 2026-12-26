using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

namespace Ms2Godot.Tests;

/// <summary>
/// See-through things get no pipeline for a 16-bit target while no view draws them into one (engine patch 0064), and when one
/// does the first picture is right (res://tests/alpha_stand_ins.tscn, in a window). The view turns the 8-bit transparent pass
/// off (viewport_set_saturate_each_blend), as the glow and haze passes do. Three moments: a mesh drawn for a while moves to
/// the view's layer; a new mesh starts on it; and the main view itself turns the pass off in play, as HDR output switched on
/// does, with 48 see-through materials on the screen. Each time the first frame shows what the thirtieth does, and it is not the
/// picture without the meshes. A mesh that moves, and a new one, have their pipelines asked for as surfaces are, not found
/// missing at the draw (compilations by source are printed for all three, with the longest frame). Quits with 0.
/// </summary>
public partial class AlphaStandInsCheck : Node
{
    const uint Layer = 1u << 11;
    readonly List<string> fails = new();
    static int seed;

    static (ulong Surface, ulong Draw, ulong Mesh) Made() => (RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.PipelineCompilationsSurface),
        RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.PipelineCompilationsDraw), RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.PipelineCompilationsMesh));

    /// <summary>A see-through mesh with a shader of its own (never one a cache of an earlier run holds).</summary>
    MeshInstance3D Pane(Vector3 at, uint layers, Color c)
    {
        string own = $"{(System.Environment.TickCount64 % 100000 + ++seed) * 1e-9:0.000000000}";
        var sh = new Shader { Code = $"shader_type spatial; render_mode unshaded, blend_mix, cull_disabled; void fragment() {{ ALBEDO = vec3({c.R:0.00}, {c.G:0.00}, {c.B:0.00} + {own}); ALPHA = 0.6; }}" };
        var m = new MeshInstance3D { Mesh = new QuadMesh { Size = new Vector2(1.6f, 1.6f) }, Position = at, Layers = layers, MaterialOverride = new ShaderMaterial { Shader = sh } };
        AddChild(m);
        return m;
    }

    static Image Picture(Viewport v) => v.GetTexture().GetImage();

    static int Apart(Image a, Image b)
    {
        int n = 0;
        for (int y = 0; y < a.GetHeight(); y += 2)
            for (int x = 0; x < a.GetWidth(); x += 2)
            {
                var p = a.GetPixel(x, y); var q = b.GetPixel(x, y);
                if (Math.Max(Math.Abs(p.R - q.R), Math.Max(Math.Abs(p.G - q.G), Math.Abs(p.B - q.B))) > 0.02f) n++;
            }
        return n;
    }

    async Task Frame() => await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
    async Task Frames(int n) { for (int i = 0; i < n; i++) await Frame(); }

    /// <summary>What <paramref name="act"/> brings in <paramref name="view"/>: the first picture is the settled one.</summary>
    async Task Moment(string what, Viewport view, Action act, bool draws)
    {
        await Frames(10);
        using var without = Picture(view);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        var from = Made();
        act();
        ulong t0 = Time.GetTicksUsec();
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);   // the draw after the next step is the first with it
        await Frame();
        double first = (Time.GetTicksUsec() - t0) / 1000.0;
        using var one = Picture(view);
        var at = Made();
        double longest = 0;
        for (int i = 0; i < 30; i++) { ulong t = Time.GetTicksUsec(); await Frame(); longest = Math.Max(longest, (Time.GetTicksUsec() - t) / 1000.0); }
        using var then = Picture(view);
        var end = Made();
        int apart = Apart(one, then), shown = Apart(without, then);
        GD.Print($"alpha stand-ins: {what}: first frame {first:0.0} ms, longest after it {longest:0.0} ms; pipelines made in the first frame: {at.Surface - from.Surface} for surfaces, {at.Mesh - from.Mesh} for meshes, "
            + $"{at.Draw - from.Draw} at the draw; by the end {end.Surface - from.Surface}, {end.Mesh - from.Mesh}, {end.Draw - from.Draw}; first picture {apart} pixels off the settled one, which is {shown} off the one before");
        if (apart > 0) fails.Add($"{what}: the first picture is {apart} pixels off");
        if (draws && shown == 0) fails.Add($"{what}: nothing new is seen");
        if (draws && end.Draw != from.Draw) fails.Add($"{what}: {end.Draw - from.Draw} pipelines were missing at the draw");
    }

    static void SaturateOff(Viewport v) => RenderingServer.Singleton.Call("viewport_set_saturate_each_blend", v.GetViewportRid(), false);

    public override async void _Ready()
    {
        try
        {
            var root = GetViewport();
            AddChild(new Camera3D { Position = new Vector3(0, 0, 10), Fov = 60, Current = true, CullMask = ~Layer, Compositor = Ms2Bloom.GammaOut() });
            AddChild(new MeshInstance3D { Mesh = new QuadMesh { Size = new Vector2(40, 40) }, Position = new Vector3(0, 0, -5),
                MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.2f, 0.3f, 0.4f), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded } });
            var view = new SubViewport { Size = new Vector2I(128, 128), World3D = root.FindWorld3D(), RenderTargetUpdateMode = SubViewport.UpdateMode.Always };
            AddChild(view);
            view.AddChild(new Camera3D { Position = new Vector3(0, 0, 10), Fov = 60, Current = true, CullMask = Layer, Compositor = Ms2Bloom.GammaOut() });
            SaturateOff(view);
            var late = Pane(new Vector3(-2, 0, 0), 1, new Color(0.9f, 0.2f, 0.1f));
            for (int i = 0; i < 48; i++) Pane(new Vector3(i % 8 - 3.5f, i / 8 - 2.5f, 1 + i * 0.01f), 1, Color.FromHsv(i / 48f, 0.8f, 0.9f));
            await Frames(30);
            await Moment("a drawn mesh moves to the view's layer", view, () => late.Layers = Layer, true);
            await Moment("a new mesh on the view's layer", view, () => Pane(new Vector3(2, 0, 0), Layer, new Color(0.1f, 0.9f, 0.3f)), true);
            await Moment("the main view turns the 8-bit pass off", root, () => SaturateOff(root), false);
        }
        catch (Exception e) { fails.Add(e.ToString()); }
        foreach (var f in fails) GD.PrintErr("alpha stand-ins: FAIL " + f);
        GD.Print(fails.Count == 0 ? "alpha stand-ins: PASS" : $"alpha stand-ins: FAIL ({fails.Count})");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }
}
