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
/// visible array only, unit_14150c5e0.cpp:97-128), and shown again by the next one. Quits with 0 when all hold, 1 when not,
/// 2 when the field does not load in time.
/// </summary>
public partial class ShimmerFieldCheck : Node
{
    const int LoadFrames = 60 * 300;
    const int SettleFrames = 120;   // the field's effect entities start after the load
    int frames, settled, min = 1, trigger = -1, step, wait;
    float mode = -1;
    readonly List<string> fails = new();
    readonly List<MultiMesh> shimmerMms = new();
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
        ShimmerPass.BossGone(-77);
        float gone = Field.ShimmerScale(Vector3.Zero, 200, 3);
        boss.QueueFree();
        if (near != 3 || far != 1 || gone != 1) fails.Add($"ShimmerScale: boss near {near} (want 3), far {far}, gone {gone} (want 1)");
        var (bossDistance, bossSize) = f.ShimmerBossScale;
        if (bossDistance != 5000 || bossSize != 3) fails.Add($"boss shimmer constants {bossDistance} / {bossSize}, want 5000 / 3");
        NpcShimmer(f);
        summary = $"shimmer field: {shimmer} shimmer draws, {other} other draws, mode {global.X}, option off {off} on {on}, {ShimmerPass.Seen} on screen";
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
