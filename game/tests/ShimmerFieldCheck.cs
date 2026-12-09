using System.Collections.Generic;
using System.IO;
using Godot;
using Ms2.Formats.Model;
using Ms2.Net.Packets;
using Ms2Godot.World;

namespace Ms2Godot.Tests;

/// <summary>
/// Shimmer field check (res://tests/shimmer_field.tscn; args after `--`: --field XBLOCK --mode M [--min N] [--trigger ID]): the field's
/// heat shimmer (GitHub issue #16). After the load and its effects, every draw on Field.ShimmerLayer has the shimmer shader
/// (ms2_shimmer.gdshaderinc) and a visibility notifier (ShimmerPass.Watch) and no other draw has the shader, at least N such
/// draws exist (the Lavaworks haze boxes), the field's fastshimmer mode M is in the ms2_shimmer global, the field camera
/// leaves the layer out, and the shimmer option (SetShimmer @0x14125e3b0, Field.ApplyShimmer) turns the shimmer viewport
/// off and back on. With no local player mode 1 is pushed as mode 2 (the client tests no
/// distance with pActor 0, unit_14150c5e0.cpp:106). With --trigger, the trigger mesh object ID (one whose model has a shimmer
/// mesh) is hidden by a Trigger packet: its haze instance is hidden with its colour (the client's shimmer list walks the
/// visible array only, unit_14150c5e0.cpp:97-128), and shown again by the next one. Mode 1's near test is turned on for a
/// few frames with a shimmer particle effect spawned away from the origin: each live shimmer particle system's shimmer_centre
/// (its world bound centre, unit_14150c5e0.cpp:108-110) lies in its culling box. Quits with 0 when all hold, 1 when not,
/// 2 when the field does not load in time.
/// </summary>
public partial class ShimmerFieldCheck : Node
{
    const int LoadFrames = 60 * 300;
    const int SettleFrames = 120;   // the field's effect entities start after the load
    int frames, settled, min = 1, trigger = -1, step, wait;
    bool sweep;
    float mode = -1;
    readonly List<string> fails = new();
    readonly List<MultiMesh> shimmerMms = new();
    readonly List<MultiMeshInstance3D> shimmerParts = new();   // the shimmer particle systems (shimmer_centre in their shader)
    int hiddenAtLoad, hiddenAfterHide;
    string summary;

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        var args = OS.GetCmdlineUserArgs();
        for (int i = 0; i + 1 < args.Length; i++)
        {
            if (args[i] == "--mode") mode = float.Parse(args[i + 1]);
            if (args[i] == "--min") min = int.Parse(args[i + 1]);
            if (args[i] == "--trigger") trigger = int.Parse(args[i + 1]);
            if (args[i] == "--sweep") sweep = args[i + 1] == "1";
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
        && (code.Contains("#define SHIMMER\n") || code.Contains("ms2_shimmer_hidden(VERTEX, INV_VIEW_MATRIX)) discard;"));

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
        if (step >= 10) { CentreStep(f); return; }
        if (step > 0) { HideStep(f); return; }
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
            if (onLayer && g is MultiMeshInstance3D mmi && mmi.Multimesh != null) shimmerMms.Add(mmi.Multimesh);
            if (onLayer && g is MultiMeshInstance3D pmi)
                foreach (var m in Materials(pmi))
                    if (m is ShaderMaterial { Shader.Code: { } pc } && pc.Contains("ms2_shimmer_far(shimmer_centre)")) { shimmerParts.Add(pmi); break; }
            if (onLayer && (g.Layers != Field.ShimmerLayer || !shader) && fails.Count < 10) fails.Add($"{g.GetPath()}: on the shimmer layer (layers {g.Layers:x}) without only it or the shimmer shader");
            if (!onLayer && shader && fails.Count < 10) fails.Add($"{g.GetPath()}: the shimmer shader off the shimmer layer (layers {g.Layers:x})");
            if (onLayer && g.GetNodeOrNull<VisibleOnScreenNotifier3D>("ShimmerWatch") is not { Layers: ShimmerPass.WatchBit } && fails.Count < 10)
                fails.Add($"{g.GetPath()}: a shimmer draw without its visibility notifier (ShimmerPass.Watch)");
        }
        if (shimmer < min) fails.Add($"{shimmer} shimmer draws, want at least {min}");
        var global = f.ShimmerShown;
        if (mode >= 0 && global.X != mode) fails.Add($"ms2_shimmer mode {global.X}, want {mode}");
        var cam = GetViewport().GetCamera3D();
        // the field camera never draws the shimmer layer and always watches it; the option turns the shimmer viewport off
        // and on (with HDR on: the bloom's final pass reads it)
        uint mask = cam.CullMask;
        if ((mask & Field.ShimmerLayer) != 0 || (mask & ShimmerPass.WatchBit) == 0)
            fails.Add($"the field camera's mask {mask:x}: draws the shimmer layer or does not watch it");
        var g0 = new Ms2.Formats.Options.GameOption.Graphic { DisplayShimmer = false };
        f.ApplyShimmer(g0);
        bool off = f.Shimmer.Enabled, offActive = f.Shimmer.Active;
        g0.DisplayShimmer = true;
        f.ApplyShimmer(g0);
        bool on = f.Shimmer.Enabled;
        if (off || offActive || on != f.PostProcessOn || cam.CullMask != mask)
            fails.Add($"the option: off {off} (drawn {offActive}), on {on} with HDR {f.PostProcessOn}, mask {cam.CullMask:x} was {mask:x}");
        // mode 1 without a local player draws every haze (mode 2); with one, and modes 0 and 2, the mode as it is
        if (Field.ShimmerGlobal(1, 10, 20, false).X != 2 || Field.ShimmerGlobal(1, 10, 20, true).X != 1
            || Field.ShimmerGlobal(0, 10, 20, false).X != 0 || Field.ShimmerGlobal(2, 10, 20, true).X != 2
            || Field.ShimmerGlobal(1, 10, 20, false).Y != 10 || Field.ShimmerGlobal(1, 10, 20, false).Z != 20)
            fails.Add("ShimmerGlobal: mode 1 without a player is not mode 2, or another mode or the radius/height changed");
        // the near scale (worldservice_1.cpp:9800-9813): a live boss within the distance across (the height left out) scales
        // mode 1's box by the size; a boss farther across, or gone (dead or removed), leaves 1
        var boss = new Node3D();
        AddChild(boss);
        boss.GlobalPosition = new Vector3(100, 900, 0);
        ShimmerPass.BossAdded(-77, boss);
        float near = Field.ShimmerScale(Vector3.Zero, 200, 3);
        boss.GlobalPosition = new Vector3(300, 0, 0);
        float far = Field.ShimmerScale(Vector3.Zero, 200, 3);
        boss.GlobalPosition = new Vector3(100, 0, 0);
        // a shimmer mesh entering the screen turns the target on and, in mode 0, asks the bloom for the scene depth; leaving
        // it turns both off again (the depth of field step keeps its own ask): a resolved depth costs GPU every frame
        var bloomFx = cam.Compositor?.CompositorEffects.Count > 0 ? cam.Compositor.CompositorEffects[0] as Ms2Bloom : null;
        var probe = new Node3D();
        f.AddChild(probe);
        var watch = ShimmerPass.Watch(probe, new Aabb(Vector3.One * -1, Vector3.One * 2));
        watch.EmitSignal(VisibleOnScreenNotifier3D.SignalName.ScreenEntered);
        bool drawn = f.Shimmer.Active, depthOn = bloomFx?.AccessResolvedDepth == true;
        // the per-frame work (the near box with a boss tracked, the shimmer target following the camera) allocates nothing
        long bytes = CheckAlloc.Least(() =>
        {
            for (int i = 0; i < 1000; i++)
            {
                Field.ShimmerScale(Vector3.Zero, 200, 3);
                if (drawn) f.Shimmer._Process(0);
            }
        });
        if (bytes != 0) fails.Add($"the shimmer per-frame update allocates {bytes} bytes over 1000 frames (target drawn {drawn})");
        watch.EmitSignal(VisibleOnScreenNotifier3D.SignalName.ScreenExited);
        bool drawnAfter = f.Shimmer.Active, depthAfter = bloomFx?.AccessResolvedDepth == true;
        probe.QueueFree();
        bool dofFx = bloomFx?.Dof == true;
        if (on && (!drawn || bloomFx == null || depthOn != (f.Shimmer.Occlude || dofFx) || drawnAfter || depthAfter != dofFx))
            fails.Add($"a shimmer mesh on screen: target drawn {drawn}, scene depth {depthOn} (mode 0 {f.Shimmer.Occlude}, depth of field {dofFx}); off screen: drawn {drawnAfter}, depth {depthAfter}");
        ShimmerPass.BossGone(-77);
        float gone = Field.ShimmerScale(Vector3.Zero, 200, 3);
        boss.QueueFree();
        if (near != 3 || far != 1 || gone != 1) fails.Add($"ShimmerScale: boss near {near} (want 3), far {far}, gone {gone} (want 1)");
        var (bossDistance, bossSize) = f.ShimmerBossScale;
        if (bossDistance != 5000 || bossSize != 3) fails.Add($"boss shimmer constants {bossDistance} / {bossSize}, want 5000 / 3");
        NpcShimmer(f);
        summary = $"shimmer field: {shimmer} shimmer draws, {other} other draws, mode {global.X}, option off {off} on {on}, {ShimmerPass.Seen} on screen, per-frame update {bytes} bytes (target drawn {drawn}), scene depth on screen {depthOn} off {depthAfter}";
        // mode 1 tests a particle system by its world bound centre (unit_14150c5e0.cpp:108-110): turned on here for a few
        // frames with an effect whose fire is a shimmer particle system placed away from the origin, every live shimmer
        // system's shimmer_centre lies in its culling box (the box of its quads, grown)
        SpawnShimmerParticles(f);
        ShimmerPass.NearTest = true; step = 10; wait = 0;
    }

    const string ParticleEffect = "bg/common/eff_co_firewall_01.nif";
    Ms2Godot.Net.EffectInstance particleFx;

    void SpawnShimmerParticles(Field f)
    {
        const string arc = "Resource/Model/Effect";
        if (!f.Packs.Exists(arc, ParticleEffect)) { fails.Add($"effect {ParticleEffect} not in the data"); return; }
        var mb = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), f.Packs);
        var scene = EffectScene.Load(Ms2.Formats.Nif.NifFile.Load(mb.Spec, f.Packs.Read(arc, ParticleEffect)));
        particleFx = new Ms2Godot.Net.EffectInstance(scene, mb, 1e7f, 1) { FileSpace = Transform3D.Identity, Name = "ShimmerParticles" };
        f.AddChild(particleFx);
        particleFx.GlobalPosition = new Vector3(1234, 56, -789);
    }

    void CentreStep(Field f)
    {
        if (++wait < 30) return;
        int live = 0, inside = 0, spawned = 0;
        if (particleFx != null)
        {
            var stack = new Stack<Node>();
            stack.Push(particleFx);
            while (stack.Count > 0)
            {
                var n = stack.Pop();
                foreach (var c in n.GetChildren()) stack.Push(c);
                if (n is MultiMeshInstance3D m && (m.Layers & Field.ShimmerLayer) != 0) { shimmerParts.Add(m); spawned++; }
            }
            if (spawned == 0) fails.Add($"effect {ParticleEffect}: no shimmer particle system");
        }
        foreach (var p in shimmerParts)
        {
            if (!IsInstanceValid(p) || !p.IsVisibleInTree() || p.Multimesh.VisibleInstanceCount <= 0) continue;
            live++;
            var c = p.GetInstanceShaderParameter("shimmer_centre");
            var box = p.GlobalTransform * p.Multimesh.CustomAabb;
            if (c.VariantType == Variant.Type.Vector3 && box.Grow(1f).HasPoint(c.AsVector3())) inside++;
            else if (fails.Count < 10) fails.Add($"{p.GetPath()}: shimmer_centre {c} outside its culling box {box}");
        }
        ShimmerPass.NearTest = f.ShimmerShown.X == 1;
        if (spawned > 0 && live == 0) fails.Add($"effect {ParticleEffect}: its shimmer particles never lived");
        particleFx?.QueueFree();
        summary += $", {shimmerParts.Count} shimmer particle systems ({spawned} spawned), {inside} of {live} live with their bound centre";
        step = 0;
        if (sweep) Sweep(f);
        Trigger(f);
    }

    void Trigger(Field f)
    {
        if (trigger >= 0)
        {
            hiddenAtLoad = HiddenShimmer();
            if (f.Triggers?.MeshShown(trigger) != true) fails.Add($"trigger mesh {trigger} is not a shown drawn mesh at load");
            else { f.Triggers.Apply(new Maple2.PacketLib.Tools.ByteReader(Packet(trigger, false))); step = 1; wait = 0; return; }
        }
        Finish();
    }

    /// <summary>The one NPC model with a shimmer mesh (its bone-held PolyMesh): built as NpcLayer builds it, the mesh is a
    /// shimmer draw (only the shimmer layer, the shimmer shader, a notifier), and its model is not baked (it keeps the skeleton route,
    /// which moves the haze with its bone).</summary>
    void NpcShimmer(Field f)
    {
        const string entry = "21/21430201/21430201_m_bluelapenta.nif";
        if (!f.Packs.Exists(Ms2Godot.Net.NpcLayer.NpcArchive, entry)) { fails.Add($"npc model {entry} not in the data"); return; }
        var mb = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), f.Packs);
        var md = mb.LoadModel(Ms2Godot.Net.NpcLayer.NpcArchive, entry);
        var node = mb.Build(md, "NpcShimmer");
        AddChild(node);
        int found = 0;
        for (int i = 0; i < md.Meshes.Count; i++)
        {
            if (!md.Meshes[i].Shimmer) continue;
            var mi = node.FindChild(ModelBuilder.MeshNodeName(md.Meshes[i]), true, false) as MeshInstance3D;
            bool shader = false;
            if (mi != null) foreach (var m in Materials(mi)) shader |= IsShimmer(m);
            if (mi == null || mi.Layers != Field.ShimmerLayer || !shader || mi.GetNodeOrNull<VisibleOnScreenNotifier3D>("ShimmerWatch") == null)
                fails.Add($"npc shimmer mesh {md.Meshes[i].Name}: layers {mi?.Layers:x}, shimmer shader {shader}, notifier {mi?.GetNodeOrNull("ShimmerWatch") != null}");
            found++;
        }
        if (found == 0) fails.Add($"npc model {entry}: no shimmer mesh");
        var refused = AnimBake.Compute(md, System.Array.Empty<(int, KfAnimation, int)>()).Refused;
        if (refused == null) fails.Add("npc shimmer model: baked, its bone-held haze would stop moving");
        node.QueueFree();
    }

    /// <summary>--sweep 1: every effect and every map and NPC model in the data whose file holds "shimmer", built as the game
    /// builds it: each draw on the shimmer layer has only it, the shimmer shader and a notifier, no other draw has the shader,
    /// and a file with a shimmer mesh or shimmer particle system builds at least one shimmer draw (a mesh-particle master's
    /// clones come with live particles, so those are counted, not built).</summary>
    void Sweep(Field f)
    {
        var mb = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), f.Packs);
        var needle = System.Text.Encoding.ASCII.GetBytes("shimmer");
        int files = 0, draws = 0, empty = 0, masters = 0, before = fails.Count;
        foreach (var arc in new[] { "Resource/Model/Effect", "Resource/Model/Map", "Resource/Model/Npc" })
            foreach (var name in f.Packs.List(arc))
            {
                if (!name.EndsWith(".nif", System.StringComparison.OrdinalIgnoreCase)) continue;
                var bytes = f.Packs.Read(arc, name);
                if (!HasText(bytes, needle)) continue;
                files++;
                Node3D built;
                bool want;
                try
                {
                    var nif = Ms2.Formats.Nif.NifFile.Load(mb.Spec, bytes);
                    if (arc.EndsWith("Effect"))
                    {
                        var sc = EffectScene.Load(nif);
                        // a mesh-particle system's master meshes draw only as clones of live particles (DrawClones)
                        want = sc.Meshes.Exists(m => m.Mesh?.Shimmer == true && !m.Master) || sc.Systems.Exists(d => !d.MeshParticles && d.Material?.Mesh?.Shimmer == true);
                        if (!want && sc.Meshes.Exists(m => m.Mesh?.Shimmer == true && m.Master)) masters++;
                        built = new Ms2Godot.Net.EffectInstance(sc, mb, 1e7f, 1) { FileSpace = Transform3D.Identity };
                    }
                    else
                    {
                        var md = ModelData.Load(nif);
                        want = md.Meshes.Exists(m => m.Shimmer);
                        built = mb.Build(md, "Sweep");
                    }
                }
                catch (System.Exception e) { if (fails.Count < before + 20) fails.Add($"sweep {name}: {e.Message}"); continue; }
                AddChild(built);
                int on = 0;
                var stack = new Stack<Node>();
                stack.Push(built);
                while (stack.Count > 0)
                {
                    var n = stack.Pop();
                    foreach (var c in n.GetChildren()) stack.Push(c);
                    if (n is not GeometryInstance3D g) continue;
                    bool onLayer = (g.Layers & Field.ShimmerLayer) != 0, shader = false;
                    foreach (var m in Materials(g)) shader |= IsShimmer(m);
                    if (onLayer) on++;
                    bool bad = onLayer ? g.Layers != Field.ShimmerLayer || !shader || g.GetNodeOrNull("ShimmerWatch") == null : shader;
                    if (bad && fails.Count < before + 20) fails.Add($"sweep {name} {n.Name}: layers {g.Layers:x}, shimmer shader {shader}");
                }
                draws += on;
                if (want && on == 0) { empty++; if (fails.Count < before + 20) fails.Add($"sweep {name}: a shimmer mesh or system, no shimmer draw"); }
                RemoveChild(built);
                built.Free();
            }
        summary += $", sweep {files} files {draws} shimmer draws {empty} without one, {masters} with shimmer only on mesh-particle masters";
    }

    static bool HasText(byte[] b, byte[] n)
    {
        for (int i = 0; i + n.Length <= b.Length; i++)
        {
            int j = 0;
            while (j < n.Length && (b[i + j] | 0x20) == n[j]) j++;
            if (j == n.Length) return true;
        }
        return false;
    }

    // the shimmer instances a TriggerFade.Switch left hidden (the headless renderer keeps no instance transforms)
    int HiddenShimmer()
    {
        int n = 0;
        foreach (var mm in shimmerMms)
            for (int i = 0; i < mm.InstanceCount; i++)
                if (TriggerFade.Hidden(mm, i)) n++;
        return n;
    }

    /// <summary>TriggerObjects.Read: type 3, one mesh event (id, show, flag, fade 0, model name empty, skin scale).</summary>
    static byte[] Packet(int id, bool show)
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write(TriggerObjects.Update);
        w.Write(id);
        w.Write(show);
        w.Write((byte)0);
        w.Write(0);
        w.Write((short)0);
        w.Write(1f);
        return ms.ToArray();
    }

    // a zero-length fade ends on the fader's next tick; a few frames for it
    void HideStep(Field f)
    {
        if (++wait < 5) return;
        wait = 0;
        if (step == 1)
        {
            hiddenAfterHide = HiddenShimmer();
            if (f.Triggers.MeshShown(trigger) != false) fails.Add($"trigger mesh {trigger} still shown after the hide");
            if (hiddenAfterHide <= hiddenAtLoad) fails.Add($"hide: {hiddenAfterHide} hidden shimmer instances, {hiddenAtLoad} at load: the haze stayed");
            f.Triggers.Apply(new Maple2.PacketLib.Tools.ByteReader(Packet(trigger, true)));
            step = 2;
            return;
        }
        int back = HiddenShimmer();
        if (f.Triggers.MeshShown(trigger) != true) fails.Add($"trigger mesh {trigger} not shown after the show");
        if (back != hiddenAtLoad) fails.Add($"show: {back} hidden shimmer instances, {hiddenAtLoad} at load");
        summary += $", trigger {trigger} hidden shimmer instances load {hiddenAtLoad} hide {hiddenAfterHide} show {back}";
        Finish();
    }

    void Finish()
    {
        foreach (var e in fails) GD.PrintErr("FAIL " + e);
        GD.Print($"{summary}: {(fails.Count == 0 ? "ok" : "FAIL")}");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }
}
