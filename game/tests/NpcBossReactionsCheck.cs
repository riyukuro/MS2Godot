using System.Collections.Generic;
using System.Diagnostics;
using Godot;
using Ms2.Formats.Pack;
using Ms2.Net.Packets;
using Ms2.Net.Replay;
using Ms2.Ui.Hud;
using Ms2.Ui.Skills;
using Ms2Godot.Net;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/npc_boss_reactions.tscn, game data) of the npc combat reactions on a boss fight: Black Bean
/// (23000101) and Blue Rook (23000400) with their models, through NpcLayer as the live field feeds it.
/// - The battle emotion (PCBase::SetEmotion): a sync block's emotion bit sets it with the head bar (ApplySyncBlock :960), a
///   battle skill's cast sets it (stateskill.cpp:431-432), a block without the bit clears it. A boss has no head bar.
/// - The own player's hit on a boss calls the boss camera (BossTargeted, CNpc::vfunc_33/35: owner kind 1, MyPC); another
///   player's hit and an npc's do not.
/// - The killing record's dead effect (FUN_141098fb0) goes on the boss's body when its row has one.
/// - Bench: 600 frames of both bosses with a sync block each per frame allocate nothing more than the frames alone, a block
///   that changes the emotion and a hit allocate nothing; the time per block, per emotion change and per hit is printed.
/// Quits with 0 when all hold, else 1.
/// </summary>
public partial class NpcBossReactionsCheck : Node3D
{
    static readonly int[] Bosses = { 23000101, 23000400 };
    readonly List<string> fails = new();
    void Check(bool ok, string what) { if (!ok) fails.Add(what); }

    public override void _Ready()
    {
        var packs = PackSet.Shared(Settings.DataDir);
        var builder = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs);
        var table = new Ms2.Formats.World.NpcTable(packs);
        var bars = new LiveHpBars(packs);
        AddChild(bars);
        var target = new UpperHpBarController();
        var npcs = new NpcLayer(packs, builder, table, this) { Bars = bars, TargetBar = () => target };
        var targeted = new List<int>();
        npcs.BossTargeted += targeted.Add;
        var inserted = new List<(string fx, Node3D actor)>();
        npcs.InsertOn = (fx, actor, _) => inserted.Add((fx, actor));
        FieldAddNpc Of(int obj, int id) { var n = new FieldAddNpc { ObjectId = obj, NpcId = id }; n.Stats[0].Health = 1000; n.Stats[2].Health = 1000; return n; }
        var block = new NpcSync { Sequence = -1 };
        var moved = new NpcMovedEvent(0, block);
        void Block(int obj, bool battle) { block.ObjectId = obj; block.Flags = (byte)(battle ? 2 : 0); npcs.Move(moved); }
        var motion = new Ms2.Formats.World.SkillMotion { SequenceName = "Attack_01_A" };

        for (int k = 0; k < Bosses.Length; k++)
        {
            int obj = k + 1, id = Bosses[k];
            var row = table.Find(id);
            if (row == null) { GD.Print($"{id}: not in this data set"); continue; }   // GMS2 has no Blue Rook row
            Check(row.IsBoss, $"{id}: not a boss row");
            npcs.Add(new NpcAddedEvent(0, Of(obj, id)));
            npcs.HoldInfo(obj, out _, out _, out var body);
            Check(body != null, $"{id}: no model body");
            Block(obj, true);
            Check(npcs.EmotionOf(obj) == true && npcs.HeadBarActive(obj) != false,   // a boss has no head bar (its bar is the upper one)
                 $"{id}: the block's emotion bit: {npcs.EmotionOf(obj)}, bar {npcs.HeadBarActive(obj)}");
            Block(obj, false);
            Check(npcs.EmotionOf(obj) == false, $"{id}: a block without the bit left the emotion");
            Check(npcs.BeginCast(obj, 9000 + obj, 0, true, motion, null, battle: true) && npcs.EmotionOf(obj) == true, $"{id}: a battle cast did not set the emotion");
            targeted.Clear();
            npcs.Hit(obj, NpcHitKind.Cast, -10, true, HitOwner.Pc, SkillAttackDamage.None);
            npcs.Hit(obj, NpcHitKind.Splash, -10, true, HitOwner.Pc, SkillAttackDamage.None);
            npcs.Hit(obj, NpcHitKind.Cast, -10, false, HitOwner.Npc, SkillAttackDamage.None);
            npcs.Hit(obj, NpcHitKind.Cast, -10, false, HitOwner.Pc, SkillAttackDamage.None);
            npcs.Hit(obj, NpcHitKind.Splash, -10, false, HitOwner.Pc, SkillAttackDamage.None);
            Check(targeted.Count == 2 && targeted.TrueForAll(t => t == obj), $"{id}: boss camera calls {targeted.Count} from the own player's cast and splash, an npc's cast and another player's cast and splash, not 2");
        }

        // bench: the frames alone, then the frames with a block per boss per frame (the emotion unchanged, the live case
        // between a fight's start and end), then blocks that flip the emotion, then hits
        float dt = 1f / 60f;
        void Frames() { for (int f = 0; f < 600; f++) npcs.Process(dt); }
        void FramesBlocks() { for (int f = 0; f < 600; f++) { Block(1, true); Block(2, true); npcs.Process(dt); } }
        void Flips() { for (int f = 0; f < 600; f++) { Block(1, (f & 1) == 0); Block(2, (f & 1) == 0); } }
        void Steady() { for (int f = 0; f < 600; f++) { Block(1, true); Block(2, true); } }
        void Hits() { for (int f = 0; f < 600; f++) { npcs.Hit(1, NpcHitKind.Cast, -1, false, HitOwner.Pc, SkillAttackDamage.None); npcs.Hit(2, NpcHitKind.Splash, -1, false, HitOwner.Pc, SkillAttackDamage.None); } }
        Frames(); FramesBlocks(); Flips(); Steady(); Hits();
        long frameBytes = CheckAlloc.Least(Frames), blockBytes = CheckAlloc.Least(FramesBlocks);
        long flipBytes = CheckAlloc.Least(Flips), hitBytes = CheckAlloc.Least(Hits);
        Check(blockBytes <= frameBytes, $"600 frames with a block per boss allocated {blockBytes} B, {frameBytes} B without the blocks");
        Check(flipBytes == 0, $"1200 blocks that flip the emotion allocated {flipBytes} B");
        Check(hitBytes == 0, $"1200 boss hits allocated {hitBytes} B");
        double Us(System.Action a, int calls)
        {
            double best = double.MaxValue;
            for (int r = 0; r < 5; r++) { var sw = Stopwatch.StartNew(); a(); best = System.Math.Min(best, sw.Elapsed.TotalMilliseconds * 1000 / calls); }
            return best;
        }
        double frameUs = Us(Frames, 600), steadyUs = Us(Steady, 1200), flipUs = Us(Flips, 1200), hitUs = Us(Hits, 1200);
        GD.Print($"boss reactions bench: frame {frameUs:F2} us (2 bosses), block {steadyUs:F3} us, emotion-flip block {flipUs:F3} us, hit {hitUs:F3} us; "
            + $"bytes frames {frameBytes}, frames+blocks {blockBytes}, flips {flipBytes}, hits {hitBytes}");

        // the killing record's dead effect on each boss's body
        for (int k = 0; k < Bosses.Length; k++)
        {
            int obj = k + 1;
            var row = table.Find(Bosses[k]);
            if (row == null || string.IsNullOrEmpty(row.DeadEffect)) { GD.Print($"{Bosses[k]}: no dead effect in its row"); continue; }
            npcs.HoldInfo(obj, out _, out _, out var body);
            inserted.Clear();
            npcs.Remove(obj, true);
            Check(inserted.Exists(x => x.fx == row.DeadEffect && x.actor != null && x.actor == (body ?? npcs.RootOf(obj))),
                $"{Bosses[k]}: the dead effect {row.DeadEffect} did not go on the body");
        }
        foreach (var f in fails) GD.PrintErr("FAIL " + f);
        GD.Print(fails.Count == 0 ? "npc boss reactions: ok" : $"npc boss reactions: {fails.Count} FAILED");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }
}
