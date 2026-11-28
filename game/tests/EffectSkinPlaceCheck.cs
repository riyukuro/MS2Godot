using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Ms2.Formats.Model;
using Ms2.Formats.Nif;
using Ms2.Formats.Pack;
using Ms2Godot.Net;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/effect_skin_place.tscn, game data) of where EffectInstance draws a skinned effect mesh. The
/// client draws a skin vertex at the mesh's world times the skin's Skeleton Transform times the bone's pose relative to the
/// skeleton root's parent (NiSkinningMeshModifier.cpp:891-908, .inl:58-64), not at the mesh node's world alone. The skillobj
/// trap nifs below follow the exporter's usual skin (Skeleton Transform = the mesh node's inverse), so the mesh draws in the
/// effect's frame as held:
/// - the lava field's ground grabber trap (eff_skillobj_lu_pistontrapa_idle_a, skill 70000003's motionEffect; node
///   -37.6,-37.6, Skeleton Transform +37.6,+37.6): its four grabbers' box is centred on the effect's point;
/// - the steam trap (eff_skillobj_pe_steamtrapa_idle_a) and the wood thorn trap (eff_skillobj_el_woodthorntrapa_idle_a):
///   the drawn box's centre is the held positions' box centre.
/// Needs MS2_DATA and MS2_NIFXML (or local.cfg). Quits with 0 when all hold, else 1.
/// </summary>
public partial class EffectSkinPlaceCheck : Node3D
{
    const string Archive = "Resource/Model/Effect";
    static readonly (string nif, bool centred)[] Effects =
    {
        ("dynamicobject/eff_skillobj_lu_pistontrapa_idle_a.nif", true),
        ("dynamicobject/eff_skillobj_pe_steamtrapa_idle_a.nif", false),
        ("dynamicobject/eff_skillobj_el_woodthorntrapa_idle_a.nif", false),
    };

    public override void _Ready()
    {
        var fails = new List<string>();
        var packs = PackSet.Shared(Settings.DataDir);
        var spec = ModelBuilder.SharedSpec(Settings.NifXml);
        var builder = new ModelBuilder(spec, packs) { TextureArchives = new[] { ModelBuilder.TextureArchive, Archive } };
        foreach (var (nif, centred) in Effects)
        {
            try { Check(nif, centred); }
            catch (Exception e) { fails.Add($"{nif}: {e.GetType().Name} {e.Message}"); }
        }
        foreach (var f in fails) GD.PrintErr("effect skin place: FAIL " + f);
        GD.Print(fails.Count == 0 ? "effect skin place: ok" : $"effect skin place: {fails.Count} FAILED");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);

        void Check(string nif, bool centred)
        {
            var sc = EffectScene.Load(NifFile.Load(spec, packs.Read(Archive, nif)));
            var em = sc.Meshes.FirstOrDefault(m => m.Mesh.Skinned);
            if (em == null) { fails.Add($"{nif}: no skinned mesh"); return; }
            // the held positions' box centre (file space, Z up)
            var p = em.Mesh.Positions;
            var lo = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
            var hi = -lo;
            for (int i = 0; i + 2 < p.Length; i += 3)
            {
                var v = new Vector3(p[i], p[i + 1], p[i + 2]);
                lo = lo.Min(v);
                hi = hi.Max(v);
            }
            var held = (lo + hi) / 2;
            var fx = new EffectInstance(sc, builder, (float)sc.Duration, 1);
            AddChild(fx);
            fx.FileSpace = Transform3D.Identity;
            fx._Process(0.001);
            var z = fx.GetChild<Node3D>(0);
            MeshInstance3D mi = null;
            var stack = new Stack<Node>();
            stack.Push(z);
            while (stack.Count > 0 && mi == null)
            {
                var n = stack.Pop();
                if (n is MeshInstance3D m && m.Name == (em.Mesh.Name ?? "mesh")) mi = m;
                for (int i = 0; i < n.GetChildCount(); i++) stack.Push(n.GetChild(i));
            }
            if (mi == null) { fails.Add($"{nif}: no drawn {em.Mesh.Name}"); fx.QueueFree(); return; }
            // the mesh's frame relative to the effect's file space, applied to the held box centre
            var drawn = (z.GlobalTransform.AffineInverse() * mi.GlobalTransform) * held;
            var want = centred ? new Vector3(0, 0, held.Z) : held;
            GD.Print($"effect skin place: {nif}: drawn box centre {drawn}, held {held}, want {want}");
            if (Mathf.Abs(drawn.X - want.X) > 1f || Mathf.Abs(drawn.Y - want.Y) > 1f || Mathf.Abs(drawn.Z - want.Z) > 1f)
                fails.Add($"{nif}: drawn box centre {drawn}, want {want} (off {(drawn - want).Length():F1})");
            fx.QueueFree();
        }
    }
}
