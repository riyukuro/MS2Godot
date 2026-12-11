using System.Collections.Generic;
using Godot;
using Ms2.Formats.Model;
using Ms2Godot.Net;

namespace Ms2Godot.Tests;

/// <summary>
/// Render check (res://tests/effect_own_light.tscn, no game data; needs a GPU, not headless) of the effects' own light under the
/// day and night cycle (EffectInstance's LightDecl, ms2_fx_*): a lit effect quad (light form 1, ambient material, no emissive)
/// in a SubViewport of its own over black, once as a skill effect plays it and once as a field-placed effect (cycleLit). First
/// frame: the option off (ms2_fx_own 0) with the field's own ambient in ms2_ambient; both quads must show it. Second frame:
/// the cycle at night (ms2_fx_own 1, a dark blue night ambient in ms2_ambient, the field's own in ms2_fx_ambient); the skill
/// effect must keep the first frame's colour, the field-placed one must darken to the night's blue. Quits with 0 when all
/// hold, else 1.
/// </summary>
public partial class EffectOwnLightCheck : Node
{
    const int Size = 32;
    static readonly Vector3 Own = new(0.8f, 0.8f, 0.8f), Night = new(0.1f, 0.12f, 0.3f);
    readonly List<string> fails = new();

    public override async void _Ready()
    {
        var mb = new ModelBuilder(null, null);
        Globals(false, Own);
        var skill = View(mb, "skill", false);
        var placed = View(mb, "placed", true);
        for (int i = 0; i < 4; i++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        Color skillOff = Px(skill), placedOff = Px(placed);
        Globals(true, Night);
        for (int i = 0; i < 4; i++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        Color skillNight = Px(skill), placedNight = Px(placed);
        GD.Print($"effect own light check: off skill {skillOff} placed {placedOff}; night skill {skillNight} placed {placedNight}");
        if (skillOff.R < 0.5f || !Near(skillOff, placedOff)) fails.Add("with the option off both quads must show the field's own ambient");
        if (!Near(skillNight, skillOff)) fails.Add("a skill effect at night must keep the field's own light");
        if (!(placedNight.R < skillOff.R * 0.6f && placedNight.B > placedNight.R)) fails.Add("a field-placed effect at night must take the night's light");
        foreach (var f in fails) GD.Print("effect own light check: FAIL " + f);
        GD.Print($"effect own light check: {(fails.Count == 0 ? "OK" : "FAIL")}");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    /// <summary>The globals the effect light reads: no sun, no lights; <paramref name="ambient"/> as the shown ambient and the
    /// field's own in ms2_fx_ambient, the own-light switch at <paramref name="own"/>.</summary>
    static void Globals(bool own, Vector3 ambient)
    {
        RenderingServer.GlobalShaderParameterSet("ms2_sun_dir", new Vector3(0, -1, 0));
        foreach (var n in new[] { "ms2_sun_color", "ms2_sun_ambient", "ms2_fx_sun_color", "ms2_fx_sun_ambient" })
            RenderingServer.GlobalShaderParameterSet(n, Vector3.Zero);
        RenderingServer.GlobalShaderParameterSet("ms2_light_count", 0f);
        RenderingServer.GlobalShaderParameterSet("ms2_fog", new Vector4(0, 1, 0, 0));
        RenderingServer.GlobalShaderParameterSet("ms2_fog_color", Vector3.Zero);
        RenderingServer.GlobalShaderParameterSet("ms2_hfog", Vector3.Zero);
        RenderingServer.GlobalShaderParameterSet("ms2_ambient", ambient);
        RenderingServer.GlobalShaderParameterSet("ms2_fx_ambient", Own);
        RenderingServer.GlobalShaderParameterSet("ms2_fx_own", own ? 1f : 0f);
    }

    /// <summary>A lit opaque quad facing the camera played by the effect runtime, in a viewport of its own.</summary>
    SubViewport View(ModelBuilder mb, string name, bool cycleLit)
    {
        var m = new ModelMesh
        {
            Name = "q", FileName = "q", Positions = new float[] { -1, -1, 0, 1, -1, 0, 1, 1, 0, -1, 1, 0 },
            Normals = new float[] { 0, 0, 1, 0, 0, 1, 0, 0, 1, 0, 0, 1 }, Indices = new[] { 0, 1, 2, 0, 2, 3 },
            Ambient = new float[] { 1, 1, 1 }, Diffuse = new float[] { 0, 0, 0 }, Emissive = new float[] { 0, 0, 0 },
        };
        var sc = new EffectScene { Duration = 10 };
        sc.Nodes.Add(new EffectNode { Name = "n" });
        sc.Meshes.Add(new EffectMesh { Mesh = m, Node = 0 });
        var vp = new SubViewport { Size = new Vector2I(Size, Size), OwnWorld3D = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Always, Msaa3D = Viewport.Msaa.Disabled };
        vp.AddChild(new WorldEnvironment { Environment = new Godot.Environment { BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = Colors.Black } });
        AddChild(vp);
        var cam = new Camera3D { Name = "Cam", Current = true, Fov = 40, Compositor = Ms2Bloom.GammaOut() };
        vp.AddChild(cam);
        var fx = new EffectInstance(sc, mb, 10, 1, cycleLit: cycleLit) { Name = name };
        vp.AddChild(fx);
        fx.FileSpace = Transform3D.Identity;
        cam.GlobalTransform = fx.GetChild<Node3D>(0).GlobalTransform * new Transform3D(Basis.Identity, new Vector3(0, 0, 10));
        return vp;
    }

    static Color Px(SubViewport vp) => vp.GetTexture().GetImage().GetPixel(Size / 2, Size / 2);
    static bool Near(Color a, Color b) => Mathf.Abs(a.R - b.R) < 0.02f && Mathf.Abs(a.G - b.G) < 0.02f && Mathf.Abs(a.B - b.B) < 0.02f;
}
