using Godot;
using Ms2.Formats.Pack;
using Ms2.Net.Packets;
using Ms2.Net.Replay;
using Ms2Godot.Net;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/npc_fly.tscn) that an npc moved along a patrol path keeps playing the sequence its sync blocks name,
/// as CNpc::ApplySyncBlock (@0x1410918e0, unit_14108e1e0_npcactorandvibrate.cpp:883) plays it: the block's sequence id
/// (m_nDE8, :899) goes to CAnimationManager::PlayAnimation (animationmanager.cpp:238) without the force flag (:955), so a block that
/// names the sequence already playing leaves it where it is, and whether that sequence loops is the kf's own cycle type
/// (CAnimationManager::IsAnimationLooping, animationmanager.cpp:353: cycle 0 loops), not its name.
/// GitHub issue #90: the Crazy Runners Wild Vulture (11000423) flies its two air patrols with Fly_A (the waypoints' approach and
/// arrive animation; the server sends that id in every block of the leg). Fly_A's kf loops (cycle 0, 1.07 s), but a name rule took
/// it for a one-shot, the queued Idle_A followed it after one pass, and the later blocks with the same id never played it again.
/// The list is every npc and sequence the patrol paths move with (spawn point patrol data and the trigger move_npc /
/// npc_to_patrol_in_box paths, the server's PatrolSequence pick and the arrive animations) whose kf cycle and that name rule
/// disagree. Each npc gets a block with its sequence and a velocity, then the same block every 0.5 s (the server's cadence)
/// for 1.5 times its clip: a looping one must stay on its sequence on every frame; RuneBlader_Bore_A (cycle 2, clamp) must end
/// in Idle_A. Npcs the data set does not have are skipped (listed); the Wild Vulture must be there.
/// Quits with 0 when all hold, else 1.
/// </summary>
public partial class NpcFlyCheck : Node3D
{
    /// <summary>The npc and sequence pairs whose kf loops (cycle 0) where the name rule did not loop them.</summary>
    static readonly (int Npc, string Seq)[] Loops =
    {
        (11000189, "Listen_A"), (11000193, "Stun_A"), (11000194, "Stun_A"), (11000196, "Stun_A"), (11000197, "Stun_A"), (11000288, "Fly_A"),
        (11000423, "Fly_A"), (11000628, "Fly_A"), (11001114, "Bore_C"), (11001289, "Sit_Down_A"), (11001307, "Bore_A"), (11001495, "Talk_A"),
        (11001497, "Talk_A"), (11001534, "Attack_01_A"), (11001559, "Bore_C"), (11001610, "Object_React_A"), (11001622, "Talk_A"),
        (11001681, "Talk_A"), (11001689, "Talk_A"), (11001762, "Talk_A"), (11001764, "Talk_A"), (11001765, "Talk_A"), (11001781, "Push_A"),
        (11001788, "Push_A"), (11001793, "Talk_A"), (11001808, "Attack_05_H"), (11001808, "Attack_05_I"), (11001836, "Talk_A"),
        (11003136, "Talk_A"), (11003195, "Talk_A"), (11003251, "Stun_A"), (11003261, "Stun_A"), (11003319, "Talk_A"), (11003388, "Talk_A"),
        (11003553, "Talk_A"), (11003554, "Talk_A"), (11003691, "Talk_A"), (11003718, "Talk_A"), (11003736, "Talk_A"), (11003983, "Talk_A"),
        (11004296, "Talk_A"), (11004297, "Talk_A"), (11004303, "Talk_A"), (11004310, "Bore_B"), (11004740, "Talk_A"),
        (21010221, "FlyTypeD_Run_A"), (21010221, "FlyTypeE_Run_A"), (21800073, "Stun_A"), (21900107, "Talk_A"), (21900109, "Talk_A"),
        (21900110, "Talk_A"), (21900111, "Talk_A"), (29000166, "Talk_A"), (29000388, "Stun_A"), (34000102, "Fly_A"),
    };

    /// <summary>The pair whose kf clamps (cycle 2) where the name rule looped it (the name starts with "Run").</summary>
    static readonly (int Npc, string Seq)[] Once = { (11001579, "RuneBlader_Bore_A") };

    const int WildVulture = 11000423;

    public override void _Ready() => Run();

    async void Run()
    {
        var packs = PackSet.Shared(Settings.DataDir);
        var builder = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs);
        var table = new Ms2.Formats.World.NpcTable(packs);
        var npcs = new NpcLayer(packs, builder, table, this);
        var fails = new System.Collections.Generic.List<string>();
        var skipped = new System.Collections.Generic.List<string>();
        var run = new System.Collections.Generic.List<(int Obj, int Npc, string Seq, short Id, bool Loops)>();
        int obj = 0;
        foreach (var (list, loops) in new[] { (Loops, true), (Once, false) })
            foreach (var (npc, seq) in list)
            {
                if (table.Find(npc) == null) { skipped.Add($"{npc} (no npc row)"); continue; }
                npcs.Add(new NpcAddedEvent(0, new FieldAddNpc { ObjectId = ++obj, NpcId = npc }));
                int id = npcs.SequenceId(obj, seq);
                if (id < 0) { skipped.Add($"{npc} (no {seq})"); continue; }
                run.Add((obj, npc, seq, (short)id, loops));
            }
        if (!run.Exists(r => r.Npc == WildVulture)) fails.Add($"the Wild Vulture {WildVulture} or its Fly_A is missing");

        void Block((int Obj, int Npc, string Seq, short Id, bool Loops) r, short x) =>
            npcs.Move(new NpcMovedEvent(0, new NpcSync { ObjectId = r.Obj, Position = new Vector3S(x, (short)(r.Obj * 300), 0), Velocity = new Vector3S(100, 0, 0), Sequence = r.Id, AnimSpeed = 1f }));
        foreach (var r in run) Block(r, 0);

        // the longest clip of the list, at the speed it plays
        double longest = 0;
        foreach (var r in run)
        {
            var root = npcs.Info(r.Obj)?.root;
            var players = root?.FindChildren("*", "AnimationPlayer", true, false);
            if (players == null || players.Count == 0 || players[0] is not AnimationPlayer p) { fails.Add($"{r.Npc} {r.Seq}: no animation player"); continue; }
            double len = p.CurrentAnimationLength / Mathf.Max(0.01, Mathf.Abs(p.SpeedScale));
            if (len > longest) longest = len;
        }
        double wait = System.Math.Min(longest * 1.5 + 0.2, 30);
        var left = new System.Collections.Generic.Dictionary<int, string>();
        ulong t0 = Time.GetTicksMsec(), last = t0, nextBlock = 500;
        short x = 0;
        while ((Time.GetTicksMsec() - t0) / 1000.0 < wait)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            ulong now = Time.GetTicksMsec();
            npcs.Process((float)((now - last) / 1000.0));
            last = now;
            if (now - t0 >= nextBlock)
            {
                nextBlock += 500;
                x += 50;
                foreach (var r in run) Block(r, x);
            }
            foreach (var r in run)
                if (r.Loops && !left.ContainsKey(r.Obj) && npcs.Motion(r.Obj).Sequence is string s && s != r.Seq)
                    left[r.Obj] = $"{s} after {(now - t0) / 1000.0:0.00} s";
        }
        int held = 0, ended = 0;
        foreach (var r in run)
        {
            string now = npcs.Motion(r.Obj).Sequence;
            if (r.Loops)
            {
                if (left.TryGetValue(r.Obj, out string why)) fails.Add($"{r.Npc} {r.Seq} (looping kf) left for {why}");
                else held++;
            }
            else if (now != "Idle_A") fails.Add($"{r.Npc} {r.Seq} (clamped kf) is on {now} after its clip, want Idle_A");
            else ended++;
        }
        GD.Print($"npc fly: {run.Count} npc sequences over {wait:0.0} s, {held} looping held, {ended} clamped ended in Idle_A, skipped {skipped.Count}"
            + (skipped.Count == 0 ? "" : " [" + string.Join(", ", skipped) + "]") + ", " + (fails.Count == 0 ? "ok" : "FAIL " + string.Join("; ", fails)));
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }
}
