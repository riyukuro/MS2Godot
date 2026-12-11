using System.Collections.Generic;
using System.Reflection;
using Godot;
using Ms2.Formats.Model;
using Ms2.Formats.World;
using Ms2Godot.Net;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/face_override.tscn, no game data): the face layer (Look.FaceTexture, layer kind 1) and a
/// texture override (TextureOverrideEffect, kind 2, a freeze) on the same face mesh, in every order of their starts and ends.
/// The client keeps a property's layers sorted by kind and shows the top one (LayerEntry::AddLayer @0x1414436a0,
/// RemoveLayer @0x141443930, layer.cpp:51-104): while the override is on it shows; a frame shown meanwhile goes under it and
/// shows at its end; once both are gone the mesh has its equipment material again (the same material, nothing left of the
/// override or a frame on it). Also: two overrides stacked over a frame (either one ending first), a second override after
/// the first ended, a frame ending and a new one starting under the same override, the layer in the INSTANCE_PARAMS form
/// (before the override or under it), Release/Restore under an override, and the face mesh rebuilt under an override.
/// Quits with 0 when all hold, else 1.
/// </summary>
public partial class FaceOverrideCheck : Node
{
    const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
    readonly List<string> fails = new();
    void Check(bool ok, string what) { if (!ok) fails.Add(what); }

    static ModelMesh Quad(string name) => new()
    {
        Name = name, FileName = name, Positions = new[] { -1f, -1, 0, 1, -1, 0, 1, 1, 0, -1, 1, 0 }, Normals = new[] { 0f, 0, 1, 0, 0, 1, 0, 0, 1, 0, 0, 1 },
        Indices = new[] { 0, 1, 2, 0, 2, 3 }, Ambient = new float[] { 0, 0, 0 }, Diffuse = new float[] { 0, 0, 0 }, Emissive = new float[] { 1, 1, 1 },
    };

    static Texture2D Tex(Color c)
    {
        var img = Image.CreateEmpty(4, 4, false, Image.Format.Rgba8);
        img.Fill(c);
        return ImageTexture.CreateFromImage(img);
    }

    ModelBuilder mb;
    Node3D pc;
    MeshInstance3D face;
    ShaderMaterial equip;
    Texture2D skin, freeze;
    Look.FaceTexture ft;

    void Build()
    {
        var md = new ModelData { RootLocal = Xform.Identity };
        md.Meshes.Add(Quad("face"));
        pc = mb.Build(md, "face_pc");
        AddChild(pc);
        face = pc.GetNode<MeshInstance3D>("Model/" + ModelBuilder.SkeletonName + "/face");
        face.SetMeta(ChaosLayers.Meta, true);   // a character mesh the override walks (ModelBuilder marks the data's ones)
        // the equipment's own copy of the skin material (EquipApplier: a dye copy in the surface override)
        equip = (ShaderMaterial)((ShaderMaterial)face.Mesh.SurfaceGetMaterial(0)).Duplicate();
        equip.SetShaderParameter(ShaderParam.HasTex, true);
        using (var v = Variant.From(skin)) equip.SetShaderParameter(ShaderParam.BaseTex, v);
        face.SetSurfaceOverrideMaterial(0, equip);
        ft = new Look.FaceTexture(pc, mb);
    }

    void Done() { RemoveChild(pc); pc.Free(); }

    TextureOverrideEffect On()
    {
        var part = new EffectPart { TypeId = EffectSkipTable.TypeTextureOverride, Loop = true };
        var fx = TextureOverrideEffect.Make(part, pc, mb);
        typeof(TextureOverrideEffect).GetField("texture", Private)!.SetValue(fx, freeze);
        pc.AddChild(fx);
        return fx;
    }

    void Off(TextureOverrideEffect fx) { pc.RemoveChild(fx); fx.Free(); }

    string Shown()
    {
        if (face.GetActiveMaterial(0) is not ShaderMaterial m) return "none";
        if (m == equip) return "equip";
        if (!m.GetShaderParameter(ShaderParam.HasTex).AsBool()) return "frame";
        var t = m.GetShaderParameter(ShaderParam.BaseTex).As<Texture2D>();
        return t == freeze ? "freeze" : t == skin ? "skin copy" : "other";
    }

    void Expect(string order, string step, string want)
    {
        string got = Shown();
        Check(got == want, $"{order}, {step}: shows {got}, want {want}");
    }

    public override void _Ready()
    {
        mb = new ModelBuilder(null, null);
        skin = Tex(new Color(0.8f, 0.6f, 0.5f));
        freeze = Tex(new Color(0.5f, 0.8f, 1f));
        string o;
        // the order of the open gap: override on, frame, override ends, frame ends
        Build(); o = "override, frame, override end, frame end";
        var a = On(); Expect(o, "override on", "freeze");
        ft.Show("face", "", ""); Expect(o, "frame under the override", "freeze");
        Off(a); Expect(o, "override end", "frame");
        ft.Stop(); Expect(o, "frame end", "equip");
        Done();
        Build(); o = "override, frame, frame end, override end";
        a = On(); ft.Show("face", "", ""); Expect(o, "frame under the override", "freeze");
        ft.Stop(); Expect(o, "frame end", "freeze");
        Off(a); Expect(o, "override end", "equip");
        Done();
        Build(); o = "frame, override, override end, frame end";
        ft.Show("face", "", ""); Expect(o, "frame", "frame");
        a = On(); Expect(o, "override on", "freeze");
        ft.Show("face", "", ""); Expect(o, "next frame under the override", "freeze");
        Off(a); Expect(o, "override end", "frame");
        ft.Stop(); Expect(o, "frame end", "equip");
        Done();
        Build(); o = "frame, override, frame end, override end";
        ft.Show("face", "", ""); a = On();
        ft.Show("face", "", ""); Expect(o, "next frame under the override", "freeze");
        ft.Stop(); Expect(o, "frame end", "freeze");
        Off(a); Expect(o, "override end", "equip");
        Done();
        Build(); o = "two overrides, frame, first end, second end, frame end";
        a = On(); var b = On(); ft.Show("face", "", "");
        Off(a); Expect(o, "first override end", "freeze");
        Off(b); Expect(o, "second override end", "frame");
        ft.Stop(); Expect(o, "frame end", "equip");
        Done();
        // the layer takes the INSTANCE_PARAMS form (a chaos layer or a fade) before the override goes on
        Build(); o = "frame, instance form, override, frame end, override end";
        ft.Show("face", "", ""); ModelBuilder.UseInstanceParams(face); a = On();
        ft.Stop(); Expect(o, "frame end", "freeze");
        Off(a); Expect(o, "override end", "skin copy");
        ft.Show("face", "", ""); ft.Stop(); Expect(o, "next frame and its end", "skin copy");
        Done();
        // instance form while the override is on, frame under it
        Build(); o = "override, instance form, frame, override end, frame end";
        a = On(); ModelBuilder.UseInstanceParams(face); ft.Show("face", "", ""); Expect(o, "frame under the override", "freeze");
        Off(a); Expect(o, "override end", "frame");
        ft.Stop(); Expect(o, "frame end", "skin copy");
        Done();
        // a frame ends and a new one starts under the same override
        Build(); o = "override, frame, frame end, frame, override end, frame end";
        a = On(); ft.Show("face", "", ""); ft.Stop(); ft.Show("face", "", ""); Expect(o, "second frame under", "freeze");
        Off(a); Expect(o, "override end", "frame");
        ft.Stop(); Expect(o, "frame end", "equip");
        Done();
        // a second override after the first ended, the frame still on
        Build(); o = "override, frame, override end, override 2, frame, frame end, override 2 end";
        a = On(); ft.Show("face", "", ""); Off(a); Expect(o, "override end", "frame");
        b = On(); Expect(o, "override 2 on", "freeze");
        ft.Show("face", "", ""); ft.Stop(); Expect(o, "frame end under override 2", "freeze");
        Off(b); Expect(o, "override 2 end", "equip");
        Done();
        // two overrides stacked over a frame, the second ends first
        Build(); o = "frame, override, override 2, override 2 end, frame end, override end";
        ft.Show("face", "", ""); a = On(); b = On(); Off(b); Expect(o, "override 2 end", "freeze");
        ft.Stop(); Expect(o, "frame end", "freeze");
        Off(a); Expect(o, "override end", "equip");
        Done();
        // Release/Restore (a body moved to the baked route) while the frame is under the override
        Build(); o = "override, frame, release, restore, override end, frame end";
        a = On(); ft.Show("face", "", ""); ft.Release(); ft.Restore(); Expect(o, "restored under", "freeze");
        Off(a); Expect(o, "override end", "frame");
        ft.Stop(); Expect(o, "frame end", "equip");
        Done();
        // the face mesh rebuilt (a face item change) while the frame waits under the override: the old layer's frame does
        // not come back on the new mesh at the override's end
        Build(); o = "override, frame, face rebuilt, override end";
        a = On(); ft.Show("face", "", "");
        face.Visible = false; face.Name = "face_old";
        var rebuilt = new MeshInstance3D { Name = "face", Mesh = face.Mesh };
        face.GetParent().AddChild(rebuilt);
        var equip2 = (ShaderMaterial)equip.Duplicate();
        rebuilt.SetSurfaceOverrideMaterial(0, equip2);
        Look.FaceTexture.MeshSetsChanged();
        Off(a); face = rebuilt; equip = equip2; Expect(o, "override end on the new mesh", "equip");
        Done();
        GD.Print($"face override: {(fails.Count == 0 ? "ok" : $"FAIL ({fails.Count})\n  " + string.Join("\n  ", fails))}");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }
}
