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
/// Headless check (res://tests/bridge_actor.tscn) of a trigger actor's kfm chain transition: the bridge of the Henesys
/// defence quest field (52000120), trigger actor 4500, whose states set Interaction_bridge_A01_on / _off (the trigger's
/// SetActor, TriggerObjectActor::vfunc_2, triggeractioncli.cpp:718-723, Unk_AnimSvc::PlayAnimation with bForce false).
/// Its kfm has a chain transition off -> on through Interaction_bridge_A01_start (the raise, 1.83 s) and on -> off through
/// _end; NiActorManager::Update (NiActorManager.cpp:626-664) plays the chain before the target. The check drives the actor
/// with the Trigger packet's actor updates and samples its bones: half way into the change the bridge must be between the
/// off and on poses, the target must hold once the chain is over, and a new target during a chain cancels it
/// (NiActorManager.inl:79-86). Playing the target at once (the bridge snapped) fails it. A state restored on field
/// entry, before the actor's first update, lands on its sequence with no chain (NiActorManager::Update with no current
/// sequence activates the target directly): replaying the chain there fails it.
/// Needs MS2_DATA and MS2_NIFXML (or local.cfg). Quits with 0 when it holds, else 1. CENSUS=1 lists every chain transition
/// of the map and npc kfms instead.
///   godot-mono --headless --path . res://tests/bridge_actor.tscn
/// </summary>
public partial class BridgeActorCheck : Node
{
    readonly List<string> fails = new();

    public override void _Ready()
    {
        try
        {
            var census = System.Environment.GetEnvironmentVariable("CENSUS");
            if (census == "1") Census(); else if (census == "2") FieldCensus(); else Run();
        }
        catch (Exception e) { fails.Add(e.ToString()); }
        GD.Print($"bridge actor check: {(fails.Count == 0 ? "OK" : "FAIL\n  " + string.Join("\n  ", fails))}");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    static byte[] Update(int id, bool on, string seq)
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write(TriggerObjects.Update);
        w.Write(id); w.Write(on);
        w.Write((ushort)seq.Length);
        foreach (char ch in seq) w.Write((ushort)ch);
        return ms.ToArray();
    }

    /// <summary>CENSUS=2: every field's actors (as FieldNpcs.PlaceActors sorts them) whose kfm has a chain transition.</summary>
    void FieldCensus()
    {
        var packs = PackSet.Shared(Settings.DataDir);
        var assets = AssetIndex.For(packs);
        var chained = new Dictionary<string, int>();   // kfm -> chain transitions (0: none)
        var byKind = new Dictionary<string, int>();
        var kfmsOf = new Dictionary<string, HashSet<string>>();
        int fields = 0, failed = 0;
        foreach (var fdx in FieldData.Document(packs).Root.Elements("fieldData"))
        {
            var fd = FieldData.FromEntry(packs, fdx);
            if (fd?.XBlock == null) continue;
            FieldMap map;
            try { map = FieldMap.Load(packs, new FlatLibrary(packs), fd.XBlock); } catch { failed++; continue; }
            fields++;
            foreach (var e in map.Entities)
            {
                if (e.ModelName != "MS2Actor" && !e.HasMixin("Actor")) continue;
                bool trigger = TriggerObjects.KindOf(e.HasMixin) == TriggerObjectKind.Actor;
                bool interact = !trigger && e.HasMixin("MS2InteractActor");
                bool breakable = !trigger && !interact && e.HasMixin("MS2Breakable");
                if (!trigger && !interact && !breakable) continue;
                var (arch, entry) = assets.Resolve(e.Get("KfmAsset"));
                if (entry == null) continue;
                string key = arch + "/" + entry;
                if (!chained.TryGetValue(key, out int n))
                {
                    n = 0;
                    try
                    {
                        var k = Ms2.Formats.Model.KfmFile.Load(packs, arch, entry);
                        foreach (var a in k.Sequences) foreach (var b in k.Sequences)
                            if (k.GetTransition(a.Id, b.Id).Type == Ms2.Formats.Model.KfmFile.TransitionType.Chain) n++;
                    }
                    catch { }
                    chained[key] = n;
                }
                if (n == 0) continue;
                string kind = trigger ? "trigger" : interact ? "interact" : "breakable";
                byKind[kind] = byKind.GetValueOrDefault(kind) + 1;
                if (!kfmsOf.TryGetValue(kind, out var set)) kfmsOf[kind] = set = new();
                if (set.Add(entry)) GD.Print($"FIELDCHAIN {kind} {fd.Id} {entry} chains {n}");
            }
        }
        GD.Print($"FIELDCENSUS fields {fields} (failed {failed}); actor entities with a chained kfm: " +
                 string.Join(", ", byKind.Select(kv => $"{kv.Key} {kv.Value} ({kfmsOf[kv.Key].Count} kfms)")));
    }

    void Census()
    {
        var packs = PackSet.Shared(Settings.DataDir);
        var spec = ModelBuilder.SharedSpec(Settings.NifXml);
        int kfms = 0, withChain = 0, chains = 0;
        var shapes = new Dictionary<string, int>();
        foreach (var arch in new[] { "Resource/Model/Map", FieldNpcs.NpcArchive })
        foreach (var entry in packs.List(arch).Where(n => n.EndsWith(".kfm", StringComparison.OrdinalIgnoreCase)).ToList())
        {
            Ms2.Formats.Model.KfmFile k;
            try { k = Ms2.Formats.Model.KfmFile.Load(packs, arch, entry); } catch { continue; }
            kfms++;
            bool any = false;
            foreach (var s in k.Sequences)
            foreach (var d in k.Sequences)
            {
                var t = k.GetTransition(s.Id, d.Id);
                if (t.Type != Ms2.Formats.Model.KfmFile.TransitionType.Chain) continue;
                any = true; chains++;
                var parts = new List<string>();
                foreach (var (id, dur) in t.Chain)
                {
                    var cs = k.ById(id);
                    string cyc = "?";
                    double len = -1, endKey = -1;
                    if (cs != null)
                    {
                        string folder = entry[..entry.LastIndexOf('/')];
                        string kfe = $"{folder}/{System.IO.Path.GetFileName(cs.KfPath.Replace('\\', '/')).ToLowerInvariant()}";
                        if (packs.Exists(arch, kfe))
                            try
                            {
                                var kf = Ms2.Formats.Model.KfAnimation.Load(Ms2.Formats.Nif.NifFile.Load(spec, packs.Read(arch, kfe)), cs.Name);
                                cyc = kf.Cycle.ToString(); len = kf.Duration;
                                endKey = kf.TextKeys.Where(x => x.text.Equals("end", StringComparison.OrdinalIgnoreCase)).Select(x => x.time).DefaultIfEmpty(-1).First();
                            } catch { cyc = "err"; }
                    }
                    parts.Add($"{id}:{cs?.Name}:dur{dur:F2}:cyc{cyc}:len{len:F2}:end{endKey:F2}");
                    string shape = $"dur{(dur < 0 ? "MAX" : "fixed")} cyc{cyc} endIsLen{(Math.Abs(endKey - len) < 1e-3)}";
                    shapes[shape] = shapes.GetValueOrDefault(shape) + 1;
                }
                GD.Print($"CHAIN {arch}/{entry} {s.Name}->{d.Name} blend {t.Duration:F2} [{string.Join(" ", parts)}]");
            }
            if (any) withChain++;
        }
        GD.Print($"CENSUS kfms {kfms}, with a chain {withChain}, chain transitions {chains}");
        foreach (var kv in shapes) GD.Print($"SHAPE {kv.Key}: {kv.Value}");
    }

    const string Off = "Interaction_bridge_A01_off", On = "Interaction_bridge_A01_on";
    const string Start = "Interaction_bridge_A01_start", End = "Interaction_bridge_A01_end";
    const float Apart = 20f;   // a bone this far from both still poses is between them

    void Run()
    {
        var packs = PackSet.Shared(Settings.DataDir);
        var builder = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs);
        var fd = FieldData.FindById(packs, 52000120) ?? throw new InvalidOperationException("no field 52000120");
        var map = FieldMap.Load(packs, new FlatLibrary(packs), fd.XBlock);
        var people = new Node3D();
        AddChild(people);
        var fnpcs = new FieldNpcs(packs, AssetIndex.For(packs), builder);
        fnpcs.PlaceActors(people, map);
        var triggers = new FieldTriggers(map.Entities, new Dictionary<FieldEntity, List<(MultiMesh, int)>>());
        triggers.Bind(fnpcs.TriggerActors);
        if (triggers.Actor(4500) is not FieldNpcs.TriggerActor a) { fails.Add("trigger actor 4500 not drawn"); return; }
        var player = a.Root.GetNode<AnimationPlayer>("Body/Model/AnimationPlayer");
        Skeleton3D sk = null;
        void FindSk(Node n) { if (n is Skeleton3D s) sk ??= s; foreach (var c in n.GetChildren()) FindSk(c); }
        FindSk(a.Root);
        if (sk == null) { fails.Add("the bridge has no skeleton"); return; }
        Transform3D[] Poses() { var r = new Transform3D[sk.GetBoneCount()]; for (int b = 0; b < r.Length; b++) r[b] = sk.GetBoneGlobalPose(b); return r; }
        float Dist(Transform3D[] x, Transform3D[] y) { float best = 0; for (int b = 0; b < x.Length; b++) best = Math.Max(best, x[b].Origin.DistanceTo(y[b].Origin)); return best; }
        void Set(string seq) => triggers.Apply(new Maple2.PacketLib.Tools.ByteReader(Update(4500, true, seq)));

        // the field entry: the actor plays its InitialSequence, then the states that came before the build apply in the same
        // frame (FieldTriggers.Restoring, read by name so the check also builds against a tree without it). The actor has
        // not updated yet, so it lands on the restored state with no chain
        string initial = a.Sequence, restored = initial == On ? Off : On;
        var restoring = typeof(FieldTriggers).GetField("Restoring");
        restoring?.SetValue(triggers, true);
        Set(restored);
        restoring?.SetValue(triggers, false);
        string restoredFirst = player.CurrentAnimation;
        player.Advance(0.1);
        var restoredPose = Poses();
        string restoredAt = player.CurrentAnimation;

        // the still poses (a forced play takes no transition)
        a.PlayAnimation(Off, true); player.Advance(0.25); var offPose = Poses();
        a.PlayAnimation(On, true); player.Advance(0.25); var onPose = Poses();
        float span = Dist(offPose, onPose);
        GD.Print($"bridge actor check: off and on poses {span:F1} apart");
        if (span < 3 * Apart) { fails.Add($"off and on poses only {span:F1} apart"); return; }
        float restoredFrom = Dist(restoredPose, restored == On ? onPose : offPose);
        GD.Print($"bridge actor check: entry {initial} restored to {restored}: first {restoredFirst}, at 0.1 s on {restoredAt}, {restoredFrom:F1} from {restored}");
        if (restoredFirst != restored || restoredAt != restored || restoredFrom > 1f)
            fails.Add($"entry {initial} restored to {restored}: plays {restoredFirst}, at 0.1 s {restoredAt} {restoredFrom:F1} from {restored} (the chain replayed)");
        a.PlayAnimation(Off, true); player.Advance(0.25);

        // off -> on: the raise, then on
        void Change(string to, string through, string back)
        {
            Set(to);
            string first = player.CurrentAnimation;
            player.Advance(0.7);
            var mid = Poses();
            float fromBack = Dist(mid, back == Off ? offPose : onPose), fromTo = Dist(mid, to == On ? onPose : offPose);
            player.Advance(2.5);
            float settled = Dist(Poses(), to == On ? onPose : offPose);
            GD.Print($"bridge actor check: {back} -> {to}: sequence {a.Sequence}, first {first}, at 0.7 s {fromBack:F1} from {back} and {fromTo:F1} from {to}, " +
                     $"after 3.2 s on {player.CurrentAnimation}, {settled:F1} from {to}");
            if (a.Sequence != to) fails.Add($"{back} -> {to}: the sequence is {a.Sequence}");
            if (first != through) fails.Add($"{back} -> {to}: it starts {first}, not the chain's {through}");
            if (fromBack < Apart || fromTo < Apart) fails.Add($"{back} -> {to}: at 0.7 s the bridge is not between the poses ({fromBack:F1} from {back}, {fromTo:F1} from {to})");
            if (player.CurrentAnimation != to || settled > 1f) fails.Add($"{back} -> {to}: after the chain it plays {player.CurrentAnimation}, {settled:F1} from {to}");
        }
        Change(On, Start, Off);
        Change(Off, End, On);

        // a new target during the raise cancels the chain: start -> off is a blend, so off plays and stays
        Set(On);
        player.Advance(0.5);
        Set(Off);
        player.Advance(3);
        float back = Dist(Poses(), offPose);
        GD.Print($"bridge actor check: off during the raise: on {player.CurrentAnimation}, {back:F1} from off");
        if (player.CurrentAnimation != Off || back > 1f) fails.Add($"off during the raise: plays {player.CurrentAnimation}, {back:F1} from off");
        // the same target again changes nothing (no restart of the chain)
        Set(Off);
        if (player.CurrentAnimation != Off) fails.Add($"off again: plays {player.CurrentAnimation}");
    }
}
