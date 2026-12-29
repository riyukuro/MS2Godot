using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Godot;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2.Net.Packets;
using Ms2.Net.Replay;
using Ms2.Ui.Skills;
using Ms2Godot.Net;
using V3 = System.Numerics.Vector3;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/npc_body_turns.tscn) of npcs that come together in play, whose models are here already
/// (NpcLayer.BodyLater, ArrivedBodies): once a frame's time is spent the bodies of the far ones come in later frames.
/// - Every npc of the burst is in the layer in its add's frame, hidden while it has no body, and at least one body comes per
///   frame, so none waits longer than the burst is long.
/// - One near the own player has its body in its add; one that waits and comes near gets it in that frame.
/// - One that is hit (also by the own player's predicted hit), casts (its block or its skill), takes its battle stance, dies or
///   is named (a talk, a trigger's face) gets its body in that call; an idle move and a friendly stance do not ask for it.
/// - A move and a sequence that came while it waited hold when the body comes; one removed while it waits leaves nothing.
/// - While every frame's time goes to dressing players a body still comes after NpcLayer.BodyTurnMs; those of npcs to fight come
///   one a frame all the same, whole, and before the others.
/// - The pets of other players wait for their turn beside the own player too, the own pet does not; a pet's model is made in
///   pieces over the frames, its pixels are kept meanwhile, and the main thread puts no shader form together for it.
/// - Not spread (a gate run), or under the loading screen, all are built in their adds.
/// Prints what an add without its body and a body cost. MS2_TURNS_NPC names the row (default: the first friendly one; the calls that ask for a body are tried on one to fight).
/// Quits with 0 when all hold, else 1.
/// </summary>
public partial class NpcBodyTurnsCheck : Node3D
{
    readonly List<string> fails = new();
    void Check(bool ok, string what) { if (!ok) fails.Add(what); }

    NpcLayer layer;
    int npcId;
    double dressing;
    bool spreads = true;
    Vector3? own = new Vector3(100_000, 0, 0);

    public override async void _Ready()
    {
        var covered = NpcLayer.Covered;
        NpcLayer.Covered = () => false;
        try { await Run(); }
        catch (Exception e) { fails.Add($"{e.InnerException ?? e}"); }
        NpcLayer.Covered = covered;
        foreach (var f in fails.Take(20)) GD.PrintErr("npc body turns: " + f);
        GD.Print($"npc body turns: {(fails.Count == 0 ? "OK" : "FAIL")}");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    async System.Threading.Tasks.Task Frame() => await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

    async System.Threading.Tasks.Task Run()
    {
        var packs = PackSet.Shared(Settings.DataDir);
        var table = new NpcTable(packs);
        int foeId = 21000001;
        if (table.Find(foeId) is not { Friendly: 0, Kfm.Length: > 0 }) { fails.Add($"no npc to fight {foeId} in this data"); return; }
        npcId = int.TryParse(System.Environment.GetEnvironmentVariable("MS2_TURNS_NPC"), out int named) ? named
            : table.Rows.Where(static r => r is { Friendly: > 0, Kfm.Length: > 0 }).Select(static r => r.Id).DefaultIfEmpty(0).Min();
        if (table.Find(npcId) is not { } row || string.IsNullOrEmpty(row.Kfm)) { fails.Add($"no row {npcId} in this data"); return; }
        var gate = new World.OffscreenAnimation();
        AddChild(gate);
        layer = new NpcLayer(packs, new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs), table, this)
        {
            GateOf = () => gate, Viewer = () => own, SpreadsBodies = () => spreads, DressedMs = () => dressing,
        };
        Add(1);   // not on workers: the model is here from now on
        Check(!layer.BodyPending(1), "the first npc has no body");
        layer.BodiesOnWorkers = () => true;
        await Frame();

        // the burst: every npc is here at once, the bodies come over the frames
        const int N = 12;
        dressing = 5;   // the frame's time is spent, whatever this machine is
        long t = Stopwatch.GetTimestamp();
        for (int i = 0; i < N; i++) Add(100 + i);
        double bare = Stopwatch.GetElapsedTime(t).TotalMilliseconds / N;
        Check(Pending(100, N) == N, $"{N - Pending(100, N)} of {N} far npcs were built in a frame whose time was spent");
        for (int i = 0; i < N; i++) Check(layer.FollowPoseOf(100 + i) != null, $"npc {100 + i} is not here in its add's frame");
        Check(layer.ModelOf(100)?.Body?.GetParent() is Node3D { Visible: false }, "an npc without its body is shown");
        layer.Process(0.016f);
        Check(Pending(100, N) == N, "a body was built in the frame whose time was spent");
        dressing = 0;
        int frames = 0;
        for (int left = N; left > 0 && frames < 3 * N; frames++)
        {
            await Frame();
            layer.Process(0.016f);
            int now = Pending(100, N);
            Check(now < left, $"no body came in a frame ({now} wait)");
            left = now;
        }
        Check(Pending(100, N) == 0 && frames <= N, $"{Pending(100, N)} of {N} bodies wait after {frames} frames");
        Check(layer.ModelOf(100)?.Body?.GetParent() is Node3D { Visible: true }, "an npc with its body is hidden");
        await Frame();
        spreads = false;
        t = Stopwatch.GetTimestamp();
        for (int i = 0; i < N; i++) Add(150 + i);
        double full = Stopwatch.GetElapsedTime(t).TotalMilliseconds / N;
        dressing = 5;
        Add(170);
        Check(Pending(150, 21) == 0, "npcs wait although nothing is to be spread (a gate run)");
        spreads = true;
        var cover = NpcLayer.Covered;
        NpcLayer.Covered = () => true;
        Add(171);
        NpcLayer.Covered = cover;
        Check(!layer.BodyPending(171), "an npc waits under the loading screen");
        GD.Print($"npc body turns: {N} bodies in {frames} frames; an add without its body {bare:0.00} ms, with it {full:0.00} ms");

        // near, or coming near
        await Frame();
        own = new Vector3(0, 0, 0);
        Add(200, 1000);
        Check(!layer.BodyPending(200), "an npc near the own player waits");
        Add(201, 5000);
        Add(202, 9000);
        Check(layer.BodyPending(201) && layer.BodyPending(202), "a far npc does not wait");
        own = new Vector3(8000, 0, 0);
        layer.Process(0.016f);
        Check(!layer.BodyPending(202), "an npc the own player comes near to still waits");
        Check(layer.BodyPending(201), "a far npc in front of it was built with it");
        own = new Vector3(100_000, 0, 0);

        // what needs the body has it in its call; what does not leaves the npc waiting
        int friend = npcId;
        npcId = foeId;
        spreads = false;
        Add(299);          // its model is here from now on
        spreads = true;
        for (int k = 0; k < 600 && layer.BodyPending(299); k++) { await Frame(); layer.Process(0.016f); }
        Check(!layer.BodyPending(299), "the first npc to fight has no body");
        int obj = 300;
        void AtOnce(string what, Action<int> call, bool body = true)
        {
            int id = obj++;
            Add(id);
            Check(layer.BodyPending(id), $"{what}: the npc did not wait before it");
            call(id);
            Check(layer.BodyPending(id) != body, body ? $"{what}: the npc still has no body" : $"{what}: it asked for the body");
        }
        AtOnce("a hit", id => layer.Hit(id, NpcHitKind.Cast, 1, false, default, SkillAttackDamage.None));
        AtOnce("the own player's predicted hit", id => layer.PredictHit(id, SkillAttackDamage.None));
        AtOnce("a cast block", id => Move(id, 0x10, 0, 0));
        AtOnce("a battle block", id => Move(id, 1, 2, 0));
        AtOnce("the battle stance", id => layer.Stance(id, true));
        AtOnce("a skill's sequence", id => layer.PlayCastSequence(id, new Ms2.Formats.World.SkillMotion { SequenceName = "Attack_01_A" }, false));
        AtOnce("a death", id => layer.Die(id, true));
        AtOnce("a talk", id => layer.BodyNow(id));
        AtOnce("an idle move", id => Move(id, 1, 0, 0), body: false);
        AtOnce("the friendly stance", id => layer.Stance(id, false), body: false);

        // what came while it waited holds
        Add(400);
        Move(400, 1, 0, 700);
        layer.PlaySequence(400, "Walk_A");
        layer.BodyNow(400);
        Check(layer.ModelOf(400) is { Placeholder: false }, "the named npc has no body");
        Check(layer.StunViewOf(400)?.Playing == "Walk_A", $"a sequence asked while it waited: {layer.StunViewOf(400)?.Playing} plays, want Walk_A");
        Add(401);
        layer.Remove(401, false);
        Check(!layer.BodyPending(401) && layer.FollowPoseOf(401) == null, "an npc removed while it waits is still here");
        layer.Process(0.016f);
        Check(layer.FollowPoseOf(401) == null, "a removed npc came back with its body");

        // every frame dresses players: a body comes all the same, one a frame
        npcId = friend;
        foreach (int id in new[] { 201, 308, 309 }) layer.Remove(id, false);
        t = Stopwatch.GetTimestamp();
        Add(500);
        Add(501);
        while (layer.BodyPending(500) && Stopwatch.GetElapsedTime(t).TotalSeconds < 5) { await Frame(); layer.Process(0.016f); }
        double waited = Stopwatch.GetElapsedTime(t).TotalMilliseconds;
        Check(layer.BodyPending(501), "a frame without time built two bodies");
        await Frame();
        layer.Process(0.016f);
        Check(!layer.BodyPending(501), "the second body did not come in the frame after");
        Check(!layer.BodyPending(500) && waited >= NpcLayer.BodyTurnMs - 1, $"behind a crowd that dresses, the body came after {waited:0} ms (limit {NpcLayer.BodyTurnMs:0})");
        await Foes(foeId);
        await Pets(table);
    }

    /// <summary>Three npcs to fight come far off behind three to look at, while every frame's time goes to a crowd.</summary>
    async System.Threading.Tasks.Task Foes(int foeId)
    {
        int friend = npcId;
        dressing = 5;
        await Frame();
        npcId = friend;
        for (int i = 0; i < 3; i++) Add(530 + i);
        npcId = foeId;
        for (int i = 0; i < 3; i++) Add(540 + i);
        int left = Pending(540, 3), frames = 0;
        Check(left == 3, $"{3 - left} of three npcs to fight were built in a frame whose time was spent");
        for (; left > 0 && frames < 9; frames++)
        {
            await Frame();
            layer.Process(0.016f);
            int now = Pending(540, 3);
            Check(now < left, "a frame without time brought no npc to fight");
            left = now;
        }
        Check(Pending(530, 3) == 3, "npcs to look at came before those to fight");
        Check(left == 0, $"{left} npcs to fight wait after {frames} frames");
        for (int i = 0; i < 3; i++) { layer.Remove(530 + i, false); layer.Remove(540 + i, false); }
        npcId = friend;
    }

    const int Self = 5, Stranger = 6;

    async System.Threading.Tasks.Task Pets(NpcTable table)
    {
        var rows = new List<int>();
        for (int id = 61000001; id < 61000200 && rows.Count < 10; id++) if (table.Find(id) is { Kfm.Length: > 0 }) rows.Add(id);
        Check(rows.Count > 2, $"{rows.Count} pets in this data");
        rows.Add(21430201);   // its model has a heat shimmer mesh, whose shader is another one
        Check(table.Find(21430201) is { Kfm.Length: > 0 }, "no npc 21430201 in this data");
        layer.SelfObjectId = () => Self;
        own = Vector3.Zero;
        await Frame();
        layer.Process(0.016f);
        ShaderStore.MainMade.Clear();
        ModelBuilder.LaterHeld = true;   // the bodies are built before the later forms' work
        int reads0 = NpcLayer.MainThreadModelReads, decodes0 = NpcLayer.SpawnDecodes, pieces0 = NpcLayer.BodyPiecesPutOff, atOnce0 = NpcLayer.BodiesAtOnce;
        int cold0 = ModelBuilder.ColdInstanceForms, fading = rows.Count(id => Ms2.Net.Replay.NpcSpawnFade.Fades(table.Find(id).SpawnAlphaAnimation));
        NpcLayer.BodyStepMaxMs = 0;
        for (int i = 0; i < rows.Count; i++) Pet(600 + i, rows[i], Stranger);
        Check(Pending(600, rows.Count) == rows.Count, $"{rows.Count - Pending(600, rows.Count)} pets were built in their adds");
        // no frame has time: each gives one step once a pet has waited long enough
        dressing = 5;
        int frames = 0, two = 0;
        long t = Stopwatch.GetTimestamp();
        for (int left = rows.Count; left > 0 && Stopwatch.GetElapsedTime(t).TotalSeconds < 60; frames++)
        {
            await Frame();
            layer.Process(0.016f);
            int now = Pending(600, rows.Count);
            if (now < left - 1) two++;
            left = now;
        }
        ModelBuilder.LaterHeld = false;
        int pieces = NpcLayer.BodyPiecesPutOff - pieces0;
        GD.Print($"npc body turns: {rows.Count} pets after {Stopwatch.GetElapsedTime(t).TotalMilliseconds:0} ms in {frames} frames, {pieces} steps left to the next frame, the longest step {NpcLayer.BodyStepMaxMs:0.00} ms");
        Check(Pending(600, rows.Count) == 0, $"{Pending(600, rows.Count)} pets never had their body");
        Check(two == 0, $"{two} frames without time built two pets");
        Check(!NativePoses.On || pieces > 0, "every pet's model was made in one go");
        Check(NpcLayer.BodiesAtOnce == atOnce0, "a pet was built before its turn");
        Check(ShaderStore.MainMade.Count == 0, $"the main thread put {ShaderStore.MainMade.Count} shader forms together, first {ShaderStore.MainMade.FirstOrDefault()?.Replace("\n", " ")}");
        Check(fading > 0, "none of these pets fades in");
        Check(ModelBuilder.ColdInstanceForms == cold0, $"{ModelBuilder.ColdInstanceForms - cold0} shader forms of a fade in were translated by the main thread ({fading} pets fade in)");
        int decodes = NpcLayer.SpawnDecodes - decodes0, reads = NpcLayer.MainThreadModelReads - reads0;
        Check(decodes == 0 && reads == 0, $"the main thread decoded {decodes} textures and read {reads} models (0 expected)");

        // the model is here now: in its frame, but not in its add; the own pet in its add
        dressing = 0;
        await Frame();
        Pet(650, rows[0], Stranger);
        Check(layer.BodyPending(650), "another player's pet was built in its add");
        layer.Process(0.016f);
        Check(!layer.BodyPending(650), "a pet alone did not come in its frame");
        Pet(651, rows[0], Self);
        Check(!layer.BodyPending(651), "the own pet waits");
    }

    void Pet(int obj, int row, int owner)
    {
        var p = new FieldAddPet(obj, row, row, new V3(100, 0, 0), default, 1f, owner) { Stats = [(1000, 0), (1000, 0), (1000, 0)] };
        layer.Add(new NpcAddedEvent(0, p.AsNpc()) { Pet = p });
    }

    int Pending(int first, int n) { int c = 0; for (int i = 0; i < n; i++) if (layer.BodyPending(first + i)) c++; return c; }

    void Move(int id, byte state, byte flags, float x) =>
        layer.Move(new NpcMovedEvent(0, new NpcSync { ObjectId = id, State = state, Flags = flags, Sequence = -1, Position = new Vector3S((short)x, 0, 0) }));

    void Add(int obj, float x = 0)
    {
        var n = new FieldAddNpc { ObjectId = obj, NpcId = npcId, Position = new V3(x, 0, 0) };
        n.Stats[0] = (1000, 0); n.Stats[1] = (1000, 0); n.Stats[2] = (1000, 0);
        layer.Add(new NpcAddedEvent(0, n));
    }
}
