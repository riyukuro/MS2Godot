using System.Collections.Generic;
using System.Linq;
using Godot;
using Ms2.Formats.Pack;
using Ms2.Net.Packets;
using Ms2.Net.Replay;
using Ms2Godot.Net;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/npc_fade_share.tscn) of the materials removed npcs fade out with (NpcLayer.SetFade): bodies of
/// one model that leave draw one blended copy per material, not one per body, and look as they did with copies of their own.
/// Every MS2_FADE_EVERY-th npc model (default 8) is put on two layers, one that shares and one that does not, with the same
/// bodies: two never hit, one hit before, one hit as it goes, one hit and then dyed. Then on both:
/// - at each step of the fade every mesh draws the same: shader, render priority, passes, every uniform, node_alpha, shown or not;
/// - the plain bodies' and the once hit body's copies are the same objects on the sharing layer, the dyed body's is its own;
/// - a dye, a colour boost and a glow value written to one body under the fade show on that body and on no other;
/// - a body that fades in draws copies of its own, and its own materials after;
/// - the table is empty when the last body is gone.
/// Then 60 bodies of one npc leave in one frame: the materials made, the bytes and the time of the fade's first step, both ways.
/// Quits with 0 when all hold, else 1.
/// </summary>
public partial class NpcFadeShareCheck : Node3D
{
    const float Dt = 1f / 60f;
    const int Plain = 1, Plain2 = 2, Hit = 3, HitNow = 4, Dyed = 5, Bodies = 5;
    readonly List<string> fails = new();
    long compared, materials;
    int faces;

    void Check(bool ok, string what) { if (!ok) fails.Add(what); }

    public override void _Ready()
    {
        int every = int.TryParse(OS.GetEnvironment("MS2_FADE_EVERY"), out int e) && e > 0 ? e : 8;
        var packs = PackSet.Shared(Settings.DataDir);
        var builder = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs);
        var table = new Ms2.Formats.World.NpcTable(packs);
        var one = new NpcLayer(packs, builder, table, this);
        var own = new NpcLayer(packs, builder, table, this) { OwnFadeCopies = true };
        var seen = new HashSet<string>();
        int models = 0, read = 0, swaps = 0, glows = 0, shared = 0, single = 0, crowd = 0;
        foreach (var row in table.Rows.OrderBy(r => r.Id))
        {
            if (row.Kfm == null || row.SpawnAlphaAnimation == 0 || !seen.Add(row.Kfm.ToLowerInvariant())) continue;
            if (models++ % every != 0 && row.Id != 21000001) continue;
            if (!Model(one, own, row, ref swaps, ref glows, ref shared, ref single)) continue;
            read++;
            if (crowd == 0 || row.Id == 21000001) crowd = row.Id;
        }
        Check(read > 20, $"only {read} npc models read");
        Check(swaps > 0 && faces * 2 < swaps, $"{swaps} meshes swapped, {faces} with a material of their own: too little is shared");
        Check(behind * 20 < read * Bodies * 4, $"{behind} bodies with a face a picture behind: too many are not compared whole");
        GD.Print($"npc fade: {read} models, {swaps} opaque meshes ({faces} with a material of their own) and {glows} glow twins, {shared} copies for {single} on layers that share none; {materials} materials, {compared} values compared, {behind} bodies with a face a picture behind");
        if (crowd != 0) { Crowd(own, crowd, "each its own"); Crowd(one, crowd, "shared"); }

        foreach (var f in fails.Take(40)) GD.PrintErr($"npc fade: {f}");
        GD.Print(fails.Count == 0 ? "npc fade: OK" : $"npc fade: {fails.Count} failed");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    /// <summary>The surface draws an override something other than a colour boost wrote.</summary>
    static bool Own(MeshInstance3D m) => m.GetSurfaceOverrideMaterial(0) is ShaderMaterial o && BoostMaterials.SourceOf(o) != m.Mesh.SurfaceGetMaterial(0);

    static FieldAddNpc Add(int obj, int npcId)
    {
        var add = new FieldAddNpc { ObjectId = obj, NpcId = npcId };
        add.Stats[0].Health = 100; add.Stats[2].Health = 100;
        return add;
    }

    static List<MeshInstance3D> Meshes(NpcLayer npcs, int obj)
    {
        var list = new List<MeshInstance3D>();
        if (npcs.ModelOf(obj) is { Placeholder: false, Body: { } body }) NodeFade.Collect(body, list);
        return list;
    }

    static void Flash(NpcLayer npcs, int obj) => npcs.Hit(obj, NpcHitKind.Cast, -10, true, Ms2.Ui.Skills.HitOwner.Pc, null);

    bool Model(NpcLayer one, NpcLayer own, Ms2.Formats.World.NpcRow row, ref int swaps, ref int glows, ref int shared, ref int single)
    {
        var layers = new[] { one, own };
        foreach (var l in layers) l.Rand = new System.Random((int)row.Id);   // both pick the same actions, and so the same faces
        var at = new List<MeshInstance3D>[2, Bodies + 1];
        void Both(System.Action<NpcLayer> what) { foreach (var l in layers) what(l); }
        void Step(int frames) { for (int k = 0; k < frames; k++) Both(l => l.Process(Dt)); }

        Both(l => { for (int o = 1; o <= Bodies; o++) l.Add(new NpcAddedEvent(0, Add(o, row.Id))); });
        for (int l = 0; l < 2; l++) for (int o = 1; o <= Bodies; o++) { at[l, o] = Meshes(layers[l], o); emotions[l, o] = layers[l].Face(o); }
        if (at[0, Plain].Count == 0)
        {
            Both(l => { for (int o = 1; o <= Bodies; o++) l.Remove(o, false); });
            Step(60);
            return false;
        }
        Step(3);
        // fading in: a copy of its own each
        for (int k = 0; k < at[0, Plain].Count; k++)
            if (NodeFade.SwapOverride(at[0, Plain][k]) is { } a)
                Check(!NodeFade.IsShared(a) && a != NodeFade.SwapOverride(at[0, Plain2][k]), $"npc {row.Id} {at[0, Plain][k].Name}: two bodies that fade in share a copy");
        Step(40);
        foreach (var m in at[0, Plain]) Check(NodeFade.SwapOverride(m) == null, $"npc {row.Id} {m.Name}: still a fade's copy after the fade in");
        Both(l => { Flash(l, Hit); Flash(l, Dyed); });
        Step(30);
        for (int l = 0; l < 2; l++)
            foreach (var m in at[l, Dyed]) Dye(m, new Rgba(200, 30, 90, 255));
        Both(l => Flash(l, HitNow));
        Step(1);
        Both(l => { for (int o = 1; o <= Bodies; o++) l.Remove(o, false); });
        Compare(row.Id, at, "at the removal");
        Step(2);
        Compare(row.Id, at, "2 frames in");

        for (int k = 0; k < at[0, Plain].Count; k++)
        {
            ShaderMaterial Of(int layer, int body) => NodeFade.SwapOverride(at[layer, body][k]);
            if (Of(0, Plain) is { } a)
            {
                swaps++;
                string where = $"npc {row.Id} {at[0, Plain][k].Name}";
                // a mesh with an override of its own that is not a boost's copy (a face, whose frame is the body's) keeps its own
                bool own1 = Own(at[0, Plain][k]) || Own(at[0, Plain2][k]);
                if (own1) { faces++; Check(!NodeFade.IsShared(a) || !NodeFade.IsShared(Of(0, Plain2)), $"{where}: a mesh with a material of its own draws the shared copy"); }
                else Check(NodeFade.IsShared(a) && a == Of(0, Plain2), $"{where}: two bodies leaving do not draw one copy");
                if (!own1 && !Own(at[0, Hit][k])) Check(a == Of(0, Hit), $"{where}: a body hit before does not draw the shared copy");
                if (at[0, Dyed][k].GetSurfaceOverrideMaterial(0) is ShaderMaterial d && d.GetShaderParameter(ShaderParam.Color0).AsVector3().IsEqualApprox(new Vector3(90 / 255f, 30 / 255f, 200 / 255f)))
                    Check(!NodeFade.IsShared(Of(0, Dyed)) && Of(0, Dyed) != a, $"{where}: a dyed body draws the shared copy");
            }
            if (NodeFade.TwinOf(at[0, Plain][k]) is { } g && NodeFade.GlowFadeCopy(g) != null) glows++;
        }
        for (int l = 0; l < 2; l++)
        {
            var made = new HashSet<ShaderMaterial>();
            for (int o = 1; o <= Bodies; o++)
                foreach (var m in at[l, o])
                {
                    if (NodeFade.SwapOverride(m) is { } a) made.Add(a);
                    if (NodeFade.TwinOf(m) is { } t && NodeFade.GlowFadeCopy(t) is { } b) made.Add(b);
                }
            if (l == 0) shared += made.Count; else single += made.Count;
        }

        // one body written to under the fade
        for (int l = 0; l < 2; l++)
        {
            foreach (var m in at[l, Plain])
            {
                Dye(m, new Rgba(10, 220, 40, 255));
                if (NodeFade.TwinOf(m) is { } g) NodeFade.GlowParam(g, ShaderParam.ColorBoost, 2.5f);
            }
            var boost = new List<ShaderMaterial>();
            foreach (var m in at[l, Hit]) NpcLayer.GatherBoostMaterials(m, boost);
            foreach (var m in boost) m.SetShaderParameter(ShaderParam.ColorBoost, 3f);
        }
        Compare(row.Id, at, "after the writes");
        Step(12);
        Compare(row.Id, at, "14 frames in");
        Step(45);
        Check(one.Leaving == 0 && one.FadeCopies == 0, $"npc {row.Id}: {one.Leaving} bodies left, {one.FadeCopies} copies kept");
        Check(own.Leaving == 0 && own.FadeCopies == 0, $"npc {row.Id}: the layer that shares none has {own.FadeCopies} copies");
        return true;
    }

    static void Dye(MeshInstance3D m, Rgba c)
    {
        if (m.HasMeta(NodeFade.Meta) && NodeFade.Unfaded(m, 0) is ShaderMaterial sm && ModelBuilder.IsCharacterShader(sm.Shader)) EquipApplier.SetColors(m, sm.GetShaderParameter(ShaderParam.Skin).AsBool(), c, c, c);
    }

    /// <summary>The bodies' faces, by layer and body. A face shows its next picture once a worker has loaded it, so at times one of
    /// the two layers is a picture behind: then the pictures of that body are not compared, and it is counted.</summary>
    readonly Ms2.Ui.FaceEmotion[,] emotions = new Ms2.Ui.FaceEmotion[2, Bodies + 1];
    int behind;

    void Compare(int npc, List<MeshInstance3D>[,] at, string when)
    {
        for (int o = 1; o <= Bodies; o++)
        {
            if (at[0, o].Count != at[1, o].Count) { fails.Add($"npc {npc} body {o}: {at[0, o].Count} meshes for {at[1, o].Count}"); continue; }
            bool same = emotions[0, o]?.Frame == emotions[1, o]?.Frame && emotions[0, o]?.Current == emotions[1, o]?.Current;
            if (!same) behind++;
            for (int k = 0; k < at[0, o].Count; k++)
            {
                MeshInstance3D a = at[0, o][k], b = at[1, o][k];
                string where = $"npc {npc} body {o} {a.Name} {when}";
                Mesh(a, b, where, same || !Own(a) && !Own(b));
                MeshInstance3D ta = NodeFade.TwinOf(a), tb = NodeFade.TwinOf(b);
                Check(ta == null == (tb == null), $"{where}: a glow twin on one only");
                if (ta != null && tb != null) Mesh(ta, tb, where + " (glow)", true);
            }
        }
    }

    void Mesh(MeshInstance3D a, MeshInstance3D b, string where, bool pictures)
    {
        Check(a.Visible == b.Visible && a.CastShadow == b.CastShadow, $"{where}: shown {a.Visible} for {b.Visible}, cast {a.CastShadow} for {b.CastShadow}");
        Variant x = a.GetInstanceShaderParameter(ShaderParam.NodeAlpha), y = b.GetInstanceShaderParameter(ShaderParam.NodeAlpha);
        Check(x.VariantType == y.VariantType && (x.VariantType == Variant.Type.Nil || Mathf.IsEqualApprox(x.AsSingle(), y.AsSingle())), $"{where}: node_alpha {x} for {y}");
        for (int s = 0; s < (a.Mesh?.GetSurfaceCount() ?? 0); s++)
        {
            Material p = a.GetActiveMaterial(s), q = b.GetActiveMaterial(s);
            for (int pass = 0; p != null || q != null; pass++, p = p?.NextPass, q = q?.NextPass)
            {
                materials++;
                if (p is not ShaderMaterial m || q is not ShaderMaterial n) { Check(p == q, $"{where}: pass {pass} is another material"); break; }
                Check(m.Shader == n.Shader && m.RenderPriority == n.RenderPriority, $"{where}: pass {pass} has another shader or priority");
                foreach (var name in MaterialCopy.UniformNames(m.Shader))
                {
                    compared++;
                    using Variant v = ShaderDefault.Get(m, name), w = ShaderDefault.Get(n, name);
                    if (!Same(v, w) && (pictures || v.VariantType != Variant.Type.Object)) fails.Add($"{where}: pass {pass} {name} {v} for {w}");
                }
            }
        }
    }

    static bool Same(Variant v, Variant w) => v.VariantType == w.VariantType && (v.VariantType == Variant.Type.Object ? v.AsGodotObject() == w.AsGodotObject() : v.Equals(w) || GD.VarToStr(v) == GD.VarToStr(w));

    /// <summary>60 bodies leave in one frame: what the fade's first step makes.</summary>
    void Crowd(NpcLayer npcs, int npcId, string how)
    {
        const int n = 60;
        for (int round = 0; round < 3; round++)
        {
            for (int o = 1; o <= n; o++) npcs.Add(new NpcAddedEvent(0, Add(o, npcId)));
            for (int k = 0; k < 40; k++) npcs.Process(Dt);
            for (int o = 1; o <= n; o++) Flash(npcs, o);
            for (int k = 0; k < 30; k++) npcs.Process(Dt);
            var at = new List<MeshInstance3D>();
            for (int o = 1; o <= n; o++) at.AddRange(Meshes(npcs, o));
            for (int o = 1; o <= n; o++) npcs.Remove(o, false);
            long bytes = System.GC.GetAllocatedBytesForCurrentThread(), t = System.Diagnostics.Stopwatch.GetTimestamp();
            npcs.Process(Dt);
            double ms = System.Diagnostics.Stopwatch.GetElapsedTime(t).TotalMilliseconds;
            bytes = System.GC.GetAllocatedBytesForCurrentThread() - bytes;
            int copies = at.Select(NodeFade.SwapOverride).Where(m => m != null).Distinct().Count();
            GD.Print($"npc fade: {n} bodies of npc {npcId} leave, {how}, round {round + 1}: {copies} copies for {at.Count} meshes, first step {ms:0.00} ms, {bytes / 1024} KB");
            for (int k = 0; k < 110; k++) npcs.Process(Dt);
            Check(npcs.Leaving == 0, $"{npcs.Leaving} of {n} bodies did not go");
        }
    }
}
