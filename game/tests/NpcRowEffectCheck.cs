using System.Linq;
using Godot;
using Ms2.Formats.Pack;
using Ms2.Net.Packets;
using Ms2.Net.Replay;
using Ms2Godot.Net;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/npc_row_effect.tscn) of the npc row's createEffect and keepEffect in NpcLayer
/// (CNpc::vfunc_10, unit_14108e1e0_npcactorandvibrate.cpp:545-560; m_nE54 stopped at :518-519 and :2020-2023):
/// - a living npc with a keepEffect keeps it on its body with object kind 5 (6 for a boss); one with a createEffect plays it
///   once on its body (no id kept); a row with neither plays nothing;
/// - a hidden (dead) npc as it comes in plays neither;
/// - the npc's death with its dead effect stops the keep effect; a death without one (show off) leaves it;
/// - the npc's removal and its replacement by a new add stop it; a model change keeps it on the new body.
/// Quits with 0 when all hold, else 1.
/// </summary>
public partial class NpcRowEffectCheck : Node3D
{
    public override void _Ready()
    {
        // an exception is a failure too (it would otherwise skip the quit and hang the run)
        try { Run(); }
        catch (System.Exception e) { GD.Print($"npc row effect: FAIL\n  {e.GetType().Name}: {e.Message}"); GetTree().Quit(1); }
    }

    void Run()
    {
        var packs = PackSet.Shared(Settings.DataDir);
        var builder = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs);
        var table = new Ms2.Formats.World.NpcTable(packs);
        var npcs = new NpcLayer(packs, builder, table, this);
        var fails = new System.Collections.Generic.List<string>();
        void Check(bool ok, string what) { if (!ok) fails.Add(what); }
        var rows = table.Rows.OrderBy(r => r.Id).ToList();
        var keepRow = rows.FirstOrDefault(r => r.Id == 21421514 && !string.IsNullOrEmpty(r.KeepEffect))
            ?? rows.FirstOrDefault(r => !string.IsNullOrEmpty(r.KeepEffect) && !string.IsNullOrEmpty(r.Kfm));
        var npcRow = rows.FirstOrDefault(r => !string.IsNullOrEmpty(r.KeepEffect) && !r.IsBoss && !string.IsNullOrEmpty(r.Kfm));
        var createRow = rows.FirstOrDefault(r => !string.IsNullOrEmpty(r.CreateEffect));
        var plainRow = rows.FirstOrDefault(r => string.IsNullOrEmpty(r.KeepEffect) && string.IsNullOrEmpty(r.CreateEffect) && !string.IsNullOrEmpty(r.Kfm));
        // the KMS data's createEffect rows are all on features that are off on Live (Develop, SurvivalContents03), so the
        // client builds none of them there: the create step is skipped without one
        Check(keepRow != null && plainRow != null, "no rows with the effects");
        if (createRow == null) GD.Print("npc row effect: no create effect row in this data, its step skipped");
        if (fails.Count > 0) { Finish(fails, 0, 0, 0); return; }

        var kept = new System.Collections.Generic.Dictionary<int, (string Fx, Node3D On, int Kind)>();
        var stopped = new System.Collections.Generic.List<int>();
        var inserted = new System.Collections.Generic.List<(string Fx, Node3D On, int Kind)>();
        int next = 100;
        npcs.SpawnKept = (fx, on, kind) => { kept[++next] = (fx, on, kind); return next; };
        npcs.StopKept = stopped.Add;
        npcs.InsertOn = (fx, on, kind) => inserted.Add((fx, on, kind));
        int KindOf(Ms2.Formats.World.NpcRow r) => r.IsBoss ? Ms2.Audio.SoundMusicEffectState.CasterBoss : Ms2.Audio.SoundMusicEffectState.CasterNpc;
        bool OnBody(Node3D on, int id) => on != null && npcs.RootOf(id) is { } root && (on == root || root.IsAncestorOf(on));

        // a living npc keeps its keep effect on its body
        npcs.Add(new NpcAddedEvent(0, new FieldAddNpc { ObjectId = 1, NpcId = keepRow.Id }));
        Check(kept.Count == 1 && kept.ContainsKey(101) && kept[101].Fx == keepRow.KeepEffect && kept[101].Kind == KindOf(keepRow) && OnBody(kept[101].On, 1)
            && npcs.KeepEffectOf(1) == 101, $"the keep effect of npc {keepRow.Id}: {string.Join(",", kept)}");
        Check(inserted.Count == (string.IsNullOrEmpty(keepRow.CreateEffect) ? 0 : 1), "the keep row's create effect");
        int ins0 = inserted.Count;
        // the plain row plays nothing; the hidden npc plays nothing
        npcs.Add(new NpcAddedEvent(0, new FieldAddNpc { ObjectId = 2, NpcId = plainRow.Id }));
        Check(kept.Count == 1 && inserted.Count == ins0 && npcs.KeepEffectOf(2) == 0, "a row with neither effect played one");
        npcs.Add(new NpcAddedEvent(0, new FieldAddNpc { ObjectId = 3, NpcId = keepRow.Id, Hidden = true }));
        Check(kept.Count == 1 && npcs.KeepEffectOf(3) == 0, "a hidden npc kept its keep effect");
        // a create effect plays once on the body, nothing kept for it
        if (createRow != null)
        {
            npcs.Add(new NpcAddedEvent(0, new FieldAddNpc { ObjectId = 4, NpcId = createRow.Id }));
            Check(inserted.Count == ins0 + 1 && inserted[^1].Fx == createRow.CreateEffect && inserted[^1].Kind == KindOf(createRow) && OnBody(inserted[^1].On, 4),
                $"the create effect of npc {createRow.Id}: {inserted.Count - ins0}");
            if (!string.IsNullOrEmpty(createRow.KeepEffect)) Check(npcs.KeepEffectOf(4) != 0, "the create row's keep effect");
        }
        int keptBefore = kept.Count;
        // a death without its dead effect leaves the keep effect; one with it stops it
        npcs.Add(new NpcAddedEvent(0, new FieldAddNpc { ObjectId = 9, NpcId = keepRow.Id }));
        int k9 = npcs.KeepEffectOf(9);
        npcs.Die(9, false);
        Check(stopped.Count == 0 && k9 != 0 && npcs.KeepEffectOf(9) == k9, "a death without its dead effect stopped the keep effect");
        keptBefore = kept.Count;
        npcs.Die(1, true);
        Check(stopped.SequenceEqual(new[] { 101 }) && npcs.KeepEffectOf(1) == 0, $"the death did not stop the keep effect ({string.Join(",", stopped)})");
        // the npc's removal stops it
        npcs.Add(new NpcAddedEvent(0, new FieldAddNpc { ObjectId = 5, NpcId = keepRow.Id }));
        int k5 = npcs.KeepEffectOf(5);
        Check(k5 != 0 && kept.Count == keptBefore + 1, "the second keep npc kept nothing");
        npcs.Remove(5, false);
        int stoppedAtRemoval = stopped.Count;
        // CNpc::~CNpc stops it, and the world's timed list holds the removed body for its stay
        Check(stopped.Count == 0 || stopped[^1] != k5, "the removal stopped the keep effect with the body still there");
        for (int f = 0; f < 40 && npcs.Leaving > 0; f++) npcs.Process(1f / 60f);
        Check(npcs.Leaving == 0 && stopped.Count > stoppedAtRemoval && stopped[^1] == k5, "the removed npc kept its keep effect past its stay");
        // the replacement by a new add stops the old one and keeps a new one
        npcs.Add(new NpcAddedEvent(0, new FieldAddNpc { ObjectId = 6, NpcId = keepRow.Id }));
        int k6 = npcs.KeepEffectOf(6);
        npcs.Add(new NpcAddedEvent(0, new FieldAddNpc { ObjectId = 6, NpcId = keepRow.Id }));
        Check(stopped.Count > 0 && stopped[^1] == k6 && npcs.KeepEffectOf(6) != k6 && npcs.KeepEffectOf(6) != 0, "the replaced npc kept its keep effect");
        // a model change keeps it, on the new body
        var other = rows.FirstOrDefault(r => !string.IsNullOrEmpty(r.Kfm) && r.Kfm != keepRow.Kfm && r.Id != keepRow.Id);
        int k6b = npcs.KeepEffectOf(6);
        if (other != null && npcs.ChangeModel(6, other.Kfm))
        {
            int k6c = npcs.KeepEffectOf(6);
            Check(k6c != 0 && stopped.Count > 0 && stopped[^1] == k6b && kept.TryGetValue(k6c, out var c6) && OnBody(c6.On, 6), "the model change lost the keep effect");
        }
        // a boss row keeps it with object kind 6
        var bossRow = rows.FirstOrDefault(r => !string.IsNullOrEmpty(r.KeepEffect) && r.IsBoss && !string.IsNullOrEmpty(r.Kfm));
        if (bossRow != null)
        {
            npcs.Add(new NpcAddedEvent(0, new FieldAddNpc { ObjectId = 7, NpcId = bossRow.Id }));
            Check(kept.TryGetValue(npcs.KeepEffectOf(7), out var b7) && b7.Kind == Ms2.Audio.SoundMusicEffectState.CasterBoss, "the boss's keep effect kind");
        }
        if (npcRow != null)
        {
            npcs.Add(new NpcAddedEvent(0, new FieldAddNpc { ObjectId = 8, NpcId = npcRow.Id }));
            Check(kept.TryGetValue(npcs.KeepEffectOf(8), out var n8) && n8.Kind == Ms2.Audio.SoundMusicEffectState.CasterNpc, "the npc's keep effect kind");
        }
        GD.Print($"npc row effect: keep row {keepRow.Id} ({keepRow.KeepEffect}), create row {createRow?.Id} ({createRow?.CreateEffect}), " +
            $"boss row {bossRow?.Id}, npc row {npcRow?.Id}");
        Finish(fails, kept.Count, stopped.Count, inserted.Count);
    }

    void Finish(System.Collections.Generic.List<string> fails, int kept, int stopped, int inserted)
    {
        GD.Print($"npc row effect: {kept} kept, {stopped} stopped, {inserted} inserted");
        GD.Print($"npc row effect: {(fails.Count == 0 ? "ok" : "FAIL\n  " + string.Join("\n  ", fails))}");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }
}
