using Godot;
using Ms2.Formats.Pack;
using Ms2.Net.Packets;
using Ms2.Net.Replay;
using Ms2Godot.Net;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/npc_talk_motion.tscn) of a walking npc that is talked to, as CNpc::ApplySyncBlock's talk branch
/// (unit_14108e1e0_npcactorandvibrate.cpp:986-1006) and StateTalkNpc::vfunc_4 (statetalk.cpp:265-283) run it on NpcLayer:
/// - a walk block plays the walk sequence and its velocity moves the npc;
/// - the talk block (state 0x16, no sequence, velocity 0) with a talk open stops the walk sequence for the talk one (TALK_IDLE,
///   Talk_A in table/pcactiondata.xml) and the npc stands;
/// - another talk block during the talk does not play it again;
/// - the talk sequence goes on past its length (a looping kf, as StateTalkNpc plays it with no end of sequence step) rather
///   than falling back to idle;
/// - the talk's end (an idle block, then a walk block) plays idle, then walks on;
/// - a talk block without a talk open plays idle; one with a talk open on that state enters it again with the talk sequence.
/// Quits with 0 when all hold, else 1.
/// </summary>
public partial class NpcTalkMotionCheck : Node3D
{
    public override void _Ready()
    {
        var packs = PackSet.Shared(Settings.DataDir);
        var builder = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs);
        var table = new Ms2.Formats.World.NpcTable(packs);
        var npcs = new NpcLayer(packs, builder, table, this);
        var fails = new System.Collections.Generic.List<string>();
        void Check(bool ok, string what) { if (!ok) fails.Add(what); }
        const int obj = 1;
        int npcId = 0, walk = -1, talkSeq = -1, idle = -1;
        // the Royal Watchman first, then any npc whose body has the three sequences
        foreach (int id in new[] { 11000450, 11004118, 11000119, 11000033, 11000001 })
        {
            if (table.Find(id) == null) continue;
            npcs.Add(new NpcAddedEvent(0, new FieldAddNpc { ObjectId = obj, NpcId = id }));
            walk = npcs.SequenceId(obj, "Walk_A"); talkSeq = npcs.SequenceId(obj, "Talk_A"); idle = npcs.SequenceId(obj, "Idle_A");
            if (walk >= 0 && talkSeq >= 0 && idle >= 0) { npcId = id; break; }
            npcs.Remove(obj, false);
        }
        if (npcId == 0) { GD.Print("npc talk motion: FAIL (no npc with Walk_A, Talk_A and Idle_A)"); GetTree().Quit(1); return; }
        bool talking = false;
        npcs.Talking = () => talking;
        npcs.OwnPosition = () => new System.Numerics.Vector3(0, 300, 0);
        void Block(byte state, ushort serial, short seq, short vx) =>
            npcs.Move(new NpcMovedEvent(0, new NpcSync { ObjectId = obj, Position = new Vector3S(100, 0, 0), Velocity = new Vector3S(vx, 0, 0), State = state, Serial = serial, Sequence = seq, AnimSpeed = 1 }));
        string Now() => npcs.CurrentAnimation(obj);
        Vector3 At() => npcs.Info(obj)?.root.Position ?? new Vector3(float.NaN, 0, 0);
        string S(int seq) => $"s{seq}";

        Block(2, 1, (short)walk, 50);
        Check(Now() == S(walk), $"the walk block played {Now()}, not Walk_A ({S(walk)})");
        var a = At(); npcs.Process(0.5f);
        Check((At() - a).Length() > 1f, $"the walk velocity did not move the npc: {a} -> {At()}");

        talking = true;                                   // the talk dialog opens, then the server's talk block
        Block(NpcTalkFacing.TalkState, 2, -1, 0);
        Check(npcs.StateOf(obj) == NpcTalkFacing.TalkState, $"the talk block left the npc in state {npcs.StateOf(obj)}");
        Check(Now() == S(talkSeq), $"the talk block on a walking npc left {Now()} playing, not Talk_A ({S(talkSeq)})");
        a = At(); npcs.Process(0.5f);
        Check((At() - a).Length() < 0.01f, $"the talking npc moved: {a} -> {At()}");
        int played = npcs.SequencesPlayed;
        Block(NpcTalkFacing.TalkState, 3, -1, 0);         // phase 0x48 with a talk: the look only
        Check(npcs.SequencesPlayed == played && Now() == S(talkSeq), $"a second talk block played again ({npcs.SequencesPlayed - played}) or changed it to {Now()}");
        var player = npcs.Info(obj)?.root.FindChildren("*", nameof(AnimationPlayer), true, false) is { Count: > 0 } ps ? (AnimationPlayer)ps[0] : null;
        Check(player != null, "the npc has no animation player");
        if (player != null)
        {
            double len = player.CurrentAnimationLength;
            for (int k = 0; k < 60; k++) player.Advance(Math.Max(len, 0.5) * 3 / 60);   // three times its length
            Check(Now() == S(talkSeq) && player.IsPlaying(), $"the talk sequence ({len:0.00} s) did not go on through the talk: {Now()} after {len * 3:0.00} s");
        }

        talking = false;                                  // the talk ends: the walk task goes idle, then walks again
        Block(1, 4, (short)idle, 0);
        Check(npcs.StateOf(obj) == 1 && Now() == S(idle), $"the idle block after the talk left state {npcs.StateOf(obj)} playing {Now()}");
        Block(2, 5, (short)walk, 50);
        a = At(); npcs.Process(0.5f);
        Check(Now() == S(walk) && (At() - a).Length() > 1f, $"the walk did not resume: {Now()}, {a} -> {At()}");

        Block(NpcTalkFacing.TalkState, 6, -1, 0);         // no talk open (phase 0x49): idle
        Check(Now() == S(idle), $"a talk block without a talk played {Now()}, not Idle_A ({S(idle)})");
        talking = true;
        Block(NpcTalkFacing.TalkState, 7, -1, 0);         // phase 0x49 with a talk: entered again
        Check(Now() == S(talkSeq), $"a talk block on the idle talk phase with a talk open played {Now()}, not Talk_A");

        // a body whose talk sequence is clamped (kf cycle type 2): it plays once and holds its last frame for the rest of the
        // talk, with no idle sequence after it (StateTalkNpc has no end of sequence step, state.cpp:670-673)
        const int held = 2;
        int heldNpc = 0, heldTalk = -1;
        // (a body of the GMS2 set, then the one body of the KMS set: a scan of the whole table found these and no other)
        foreach (int id in new[] { 11000907, 11000908, 11000920, 11001005, 11001160, 11001162, 11004697 })
        {
            if (table.Find(id) == null) continue;
            npcs.Add(new NpcAddedEvent(0, new FieldAddNpc { ObjectId = held, NpcId = id }));
            heldTalk = npcs.SequenceId(held, "Talk_A");
            if (heldTalk >= 0 && npcs.SequenceId(held, "Idle_A") >= 0) { heldNpc = id; break; }
            npcs.Remove(held, false);
        }
        Check(heldNpc != 0, "no npc body with a clamped Talk_A and an Idle_A");
        if (heldNpc != 0)
        {
            npcs.Move(new NpcMovedEvent(0, new NpcSync { ObjectId = held, Position = new Vector3S(0, 100, 0), State = NpcTalkFacing.TalkState, Serial = 1, Sequence = -1, AnimSpeed = 1 }));
            var hp = npcs.Info(held)?.root.FindChildren("*", nameof(AnimationPlayer), true, false) is { Count: > 0 } hs ? (AnimationPlayer)hs[0] : null;
            Check(hp != null && hp.AssignedAnimation == S(heldTalk), $"the talk block on the clamped body played {hp?.AssignedAnimation}, not Talk_A ({S(heldTalk)})");
            if (hp != null)
            {
                Check(hp.GetAnimation(S(heldTalk))?.LoopMode == Animation.LoopModeEnum.None, "the clamped Talk_A loops");
                double len = hp.CurrentAnimationLength;
                for (int k = 0; k < 60; k++) hp.Advance(Math.Max(len, 0.5) * 3 / 60);
                Check(hp.AssignedAnimation == S(heldTalk), $"the clamped talk sequence ({len:0.00} s) went on to {hp.AssignedAnimation} rather than holding its last frame");
            }
        }

        GD.Print(fails.Count == 0 ? $"npc talk motion: OK (npc {npcId}, clamped {heldNpc})" : $"npc talk motion: FAIL (npc {npcId}, clamped {heldNpc})\n  " + string.Join("\n  ", fails));
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }
}
