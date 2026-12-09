using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2.Net.Packets;
using Ms2Godot.World;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/trigger_attached.tscn) of the attached nifs on 02000241 (GitHub issue #95): its pressure
/// plates, MS2TriggerMesh objects 301-308, each carry Eff_Quest_Target_Area (the red ring at the plate's foot) in
/// AttachedObjects, 125 above the plate. SceneGraphService::AttachSceneGraph hangs it under the entity's scene root, so it
/// draws at the plate and goes with it when the trigger hides the plate (TriggerObjectMesh::vfunc_2, triggeractioncli.cpp:
/// 651,679). Each plate gets one playing effect at its placement plus (0, 0, 125); a type 3 hide of one plate hides that
/// plate's ring alone, a show draws it again.
/// Needs MS2_DATA and MS2_NIFXML (or local.cfg). Quits with 0 when it holds, else 1.
/// </summary>
public partial class TriggerAttachedCheck : Node
{
    const int FieldId = 2000241;
    const int Hidden = 303;

    FieldBuilder fb;
    FieldTriggers triggers;
    readonly Dictionary<int, FieldEntity> plates = new();
    readonly Dictionary<FieldEntity, List<Node3D>> attached = new();
    readonly List<string> fails = new();
    bool done;

    public override void _Ready()
    {
        try { Build(); }
        catch (Exception e) { fails.Add(e.ToString()); }
    }

    void Build()
    {
        var packs = PackSet.Shared(Settings.DataDir);
        var builder = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs);
        var fd = FieldData.FindById(packs, FieldId) ?? throw new InvalidOperationException($"no field {FieldId}");
        var map = FieldMap.Load(packs, new FlatLibrary(packs), fd.XBlock);
        fb = new FieldBuilder(packs, AssetIndex.For(packs), builder);
        foreach (var _ in fb.BuildSteps(map)) { }
        AddChild(fb.World);
        triggers = new FieldTriggers(map.Entities, fb.TriggerMeshDraws, fb.TriggerColliders, fb.TriggerFadeDraws);
        AddChild(triggers.Fader);
        AddChild(FieldEffects.BuildAttached(packs, builder, fb.AttachedEffects, attached));
        triggers.BindAttached(attached);
        foreach (var e in map.Entities)
            if (TriggerObjects.KindOf(e.HasMixin) == TriggerObjectKind.Mesh && (int)e.Number("TriggerObjectID") is >= 301 and <= 308 and var id)
                plates[id] = e;
        if (plates.Count != 8) fails.Add($"{plates.Count} of 8 plates on {fd.XBlock}");
    }

    static byte[] Packet(int id, bool show)
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write(TriggerObjects.Update);
        w.Write(id); w.Write(show); w.Write((byte)0); w.Write(0); w.Write((short)0); w.Write(1f);
        return ms.ToArray();
    }

    void Tick(double seconds) => ((Node)triggers.Fader).Call(Node.MethodName._Process, seconds);

    public override void _PhysicsProcess(double delta)
    {
        if (triggers == null || fails.Count > 0) { Done(); return; }
        try { Check(); }
        catch (Exception e) { fails.Add(e.ToString()); }
        Done();
    }

    List<Node3D> Of(int id) => attached.TryGetValue(plates[id], out var l) ? l : new List<Node3D>();

    void Check()
    {
        int rings = 0, placed = 0, shown = 0;
        foreach (var (id, e) in plates)
        {
            var list = Of(id);
            if (list.Count != 1) { fails.Add($"plate {id}: {list.Count} attached effects"); continue; }
            rings++;
            var fx = list[0];
            var want = FieldBuilder.ToGodotPoint(e.Position + new Ms2.Formats.Model.Vec3(0, 0, 125));
            if (fx.Position.DistanceTo(want) < 0.01f) placed++;
            else fails.Add($"plate {id}: ring at {fx.Position}, want {want}");
            if (fx.Visible) shown++;
        }
        var entries = fb.AttachedEffects.Where(a => plates.ContainsValue(a.entity)).Select(a => a.entry).Distinct().ToList();
        if (entries.Count != 1 || entries[0] != "ugc_test/eff_quest_target_area.nif") fails.Add($"plate rings: {string.Join(",", entries)}");
        if (shown != plates.Count) fails.Add($"load: {plates.Count - shown} of {plates.Count} rings not shown");

        triggers.Apply(new Maple2.PacketLib.Tools.ByteReader(Packet(Hidden, false)));
        Tick(0.1);
        bool goneWith = triggers.MeshShown(Hidden) == false && Of(Hidden).All(f => !f.Visible);
        int othersShown = plates.Keys.Count(id => id != Hidden && Of(id).All(f => f.Visible));
        if (!goneWith) fails.Add($"hide: plate {Hidden}'s ring still drawn (plate shown {triggers.MeshShown(Hidden)})");
        if (othersShown != plates.Count - 1) fails.Add($"hide: {plates.Count - 1 - othersShown} other rings hidden");

        triggers.Apply(new Maple2.PacketLib.Tools.ByteReader(Packet(Hidden, true)));
        Tick(0.1);
        bool back = Of(Hidden).Count == 1 && Of(Hidden).All(f => f.Visible);
        if (!back) fails.Add($"show: plate {Hidden}'s ring not drawn again");

        GD.Print($"trigger attached check: {plates.Count} plates, {rings} rings ({string.Join(",", entries)}), {placed} placed, {shown} shown; " +
                 $"hide {Hidden}: ring gone {goneWith}, {othersShown} others kept; show: back {back}; field {fb.AttachedEffects.Count} attached, {fb.AttachedNotPlaced} not placed");
    }

    void Done()
    {
        if (done) return;
        done = true;
        GD.Print($"trigger attached check: {(fails.Count == 0 ? "OK" : "FAIL\n  " + string.Join("\n  ", fails))}");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }
}
