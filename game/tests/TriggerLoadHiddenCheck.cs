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
/// Headless check (res://tests/trigger_load_hidden.tscn) of the trigger meshes a field loads hidden, on 02000241 (GitHub
/// issue #93): its room roofs are MS2TriggerMesh objects 101-199, 1101-1199, 2101-2199 and 3101-3199 with IsVisible False
/// that the field's trigger script shows on entry and hides when the player steps into the room's box
/// (trigger/02000241_bf: set_mesh visible 1, then user_detected and set_mesh visible 0). The client makes the entity
/// whatever its IsVisible and the event's FadeEntity / FUN_140b60e40 show and hide it (TriggerObjectMesh::vfunc_2,
/// triggeractioncli.cpp:651,679), so each roof has draws, starts hidden, is drawn after the field entry's type 2 event
/// and hidden again by a type 3 one, while a roof the event does not name stays hidden.
/// Needs MS2_DATA and MS2_NIFXML (or local.cfg). Quits with 0 when it holds, else 1.
/// </summary>
public partial class TriggerLoadHiddenCheck : Node
{
    const int FieldId = 2000241;

    FieldBuilder fb;
    FieldTriggers triggers;
    readonly List<int> roofs = new(), first = new();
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
        foreach (var e in map.Entities)
        {
            if (TriggerObjects.KindOf(e.HasMixin) != TriggerObjectKind.Mesh || e.Bool("IsVisible", true)) continue;
            int id = (int)e.Number("TriggerObjectID");
            if (id % 1000 is < 101 or > 199) continue;
            roofs.Add(id);
            if (id is >= 101 and <= 199) first.Add(id);
        }
        if (roofs.Count == 0 || first.Count == 0) fails.Add($"no hidden roof meshes on {fd.XBlock}");
    }

    /// <summary>A Trigger packet of the type with one mesh event (id, show, flag 0, fade, no model, scale 1) per id.</summary>
    static byte[] Packet(byte type, IReadOnlyList<int> ids, bool show, int fade)
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write(type);
        if (type == TriggerObjects.Load) w.Write(ids.Count);
        foreach (int id in ids) { w.Write(id); w.Write(show); w.Write((byte)0); w.Write(fade); w.Write((short)0); w.Write(1f); }
        return ms.ToArray();
    }

    int Apply(byte[] p) => triggers.Apply(new Maple2.PacketLib.Tools.ByteReader(p));

    void Tick(double seconds) => ((Node)triggers.Fader).Call(Node.MethodName._Process, seconds);

    public override void _PhysicsProcess(double delta)
    {
        if (triggers == null || fails.Count > 0) { Done(); return; }
        try { Check(); }
        catch (Exception e) { fails.Add(e.ToString()); }
        Done();
    }

    void Check()
    {
        // the headless renderer keeps no MultiMesh instance transforms, so the drawn state is read as the trigger's shown
        // flag, which TriggerFade.Switch sets with the instances' basis
        int drawn = roofs.Count(id => triggers.MeshShown(id) != null);
        if (drawn != roofs.Count) fails.Add($"load: {roofs.Count - drawn} of {roofs.Count} hidden roof meshes have no draws");
        int hiddenAtLoad = roofs.Count(id => triggers.MeshShown(id) == false);
        if (hiddenAtLoad != roofs.Count) fails.Add($"load: {roofs.Count - hiddenAtLoad} of {roofs.Count} roofs not hidden at load");

        // the field entry's states: set_mesh 101-199 visible 1, no effects
        int applied = Apply(Packet(TriggerObjects.Load, first, true, 0));
        if (applied != first.Count) fails.Add($"entry: {applied} of {first.Count} events applied");
        Tick(0.1);
        int shown = first.Count(id => triggers.MeshShown(id) == true);
        int othersHidden = roofs.Count(id => !first.Contains(id) && triggers.MeshShown(id) == false);
        if (shown != first.Count) fails.Add($"entry: {first.Count - shown} of {first.Count} named roofs not drawn");
        if (othersHidden != roofs.Count - first.Count) fails.Add($"entry: {roofs.Count - first.Count - othersHidden} unnamed roofs drawn");

        // the room's box: set_mesh 101-199 visible 0 (no fade attribute: 0)
        foreach (int id in first) Apply(Packet(TriggerObjects.Update, new[] { id }, false, 0));
        Tick(0.1);
        int hidden = first.Count(id => triggers.MeshShown(id) == false);
        if (hidden != first.Count) fails.Add($"box: {first.Count - hidden} of {first.Count} roofs still drawn");

        GD.Print($"trigger load hidden check: {roofs.Count} roofs loaded hidden, {drawn} with draws, {hiddenAtLoad} hidden at load; " +
                 $"entry {applied} events: {shown} drawn, {othersHidden} others hidden; box: {hidden} hidden");
    }

    void Done()
    {
        if (done) return;
        done = true;
        GD.Print($"trigger load hidden check: {(fails.Count == 0 ? "OK" : "FAIL\n  " + string.Join("\n  ", fails))}");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }
}
