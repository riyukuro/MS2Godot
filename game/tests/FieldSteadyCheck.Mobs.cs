using System;
using System.Collections.Generic;
using Godot;
using Ms2.Formats.Model;
using Ms2.Formats.World;
using Ms2.Net.Packets;
using Ms2.Net.Replay;

namespace Ms2Godot.Tests;

/// <summary>
/// field_steady's server npcs (--mobs id[xN],...): a remote layer on the loaded field, as a live session's, given the npcs a
/// server sends (FieldAddNpc near the PC, in battle stance), which then walk a circle (an NpcSync every 6 frames with their walk
/// sequence), and every --cast-every frames stop and cast their row's next skill (SkillUse at the row's level) and lose hp
/// (NpcHp). So their movement, animation blends, skill sequences and effects, name tags and hp bars all run in the sampled
/// frames. The warm-up holds until every npc has cast each of its skills once (the first cast of a skill builds what later
/// casts reuse). Each cast's frame is logged with its process time and the bytes allocated in it, the first cast of a
/// skill apart from its repeats.
/// </summary>
public partial class FieldSteadyCheck
{
    sealed class Mob
    {
        public int Oid, Walk = -2, Next, Phase;
        public NpcRow Row;
        public System.Numerics.Vector3 Home;
        public long Hp = 1_000_000;
        public float Angle;
    }

    string mobsArg;
    int castEvery = 120, castUid;
    string mobMode = "both";
    Net.RemoteLayer mobLayer;
    readonly List<Mob> mobList = new();
    readonly HashSet<(int, int)> castOnce = new(), mobSkills = new();
    bool mobsQuiet;
    /// <summary>The frames at the end of the run with no casts (the run's end waits for <see cref="MobQuietSeconds"/> too).</summary>
    const int MobQuiet = 300;
    /// <summary>The seconds of frame time with no casts before the end sample, so the last sample and the last floor see the
    /// field after the effects ended, whatever the frame rate: the longest a boss row's effect plays is Eff_BlueLuke_Attack_D
    /// (the Rook's 50003030/31/35/36), whose last Fire part starts at 7.6 s and plays 2.6 s, so it ends 10.2 s after the cast;
    /// the parts outlive the skill state (RegionSkills.ReleaseFromState, effectservice.cpp:1510-1528). Plus the cast's motion.</summary>
    const double MobQuietSeconds = 12;
    double mobQuietFor;
    /// <summary>The seconds the warm-up holds after the last first cast: its effects end.</summary>
    const double MobDrain = 4;
    // the frame a cast was sent in, read in the next frame (the process time Performance reports is the last frame's)
    (string Label, bool First) castPending;
    long frameAlloc;
    ulong frameTicks;
    double firstWorst, againWorst, firstSum, againSum;
    int firstCount, againCount;

    const float MobRadius = 150, MobStep = 6;

    void SpawnMobs(Field f)
    {
        var player = FindPlayer(f);
        var g = player?.GlobalPosition ?? Vector3.Zero;
        var mb = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), f.Packs);
        mobLayer = new Net.RemoteLayer(f, mb, -1) { Viewer = () => player?.GlobalPosition ?? g };
        var table = World.FieldContents.Npcs(f.Packs);
        var ids = new List<int>();
        foreach (var part in mobsArg.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            var kv = part.Split('x');
            int n = kv.Length > 1 ? int.Parse(kv[1], System.Globalization.CultureInfo.InvariantCulture) : 1;
            for (int i = 0; i < n; i++) ids.Add(int.Parse(kv[0], System.Globalization.CultureInfo.InvariantCulture));
        }
        var home = new System.Numerics.Vector3(g.X, -g.Z, g.Y);
        for (int k = 0; k < ids.Count; k++)
        {
            var row = table.Find(ids[k]);
            // a boss one data set lacks (one row runs on every data set the list runs on): said, and nothing measured
            if (row == null) { GD.Print($"field steady: SKIP npc {ids[k]} is not in this data"); GetTree().Quit(0); return; }
            float a = k * MathF.Tau / ids.Count;
            var m = new Mob { Oid = 0x4000 + k, Row = row, Home = home + new System.Numerics.Vector3(450 * MathF.Cos(a), 450 * MathF.Sin(a), 0), Phase = k * 17 % castEvery };
            var add = new FieldAddNpc { ObjectId = m.Oid, NpcId = row.Id, Position = m.Home, Level = 50 };
            add.Stats[0].Health = add.Stats[1].Health = add.Stats[2].Health = m.Hp;
            mobLayer.Tracker.Events.Enqueue(new NpcAddedEvent(0, add));
            mobLayer.Tracker.Events.Enqueue(new NpcStanceEvent(0, m.Oid, true));
            mobList.Add(m);
            foreach (var id in row.SkillIds) mobSkills.Add((row.Id, id));
            GD.Print($"field steady: mob {m.Oid} npc {row.Id} {row.Kfm} skills {string.Join(",", row.SkillIds)}");
        }
        // every skill cast once before the first sample, and the last cast's effects ended (MobsWarming)
        warm = Math.Max(warm, MobDrain);
        GD.Print($"field steady: {mobList.Count} mobs, cast every {castEvery} frames, warm-up {warm:0.#} s");
    }

    void StepMobs()
    {
        ulong now = Time.GetTicksUsec();
        long alloc = GC.GetTotalAllocatedBytes(false);
        if (castPending.Label != null)
        {
            double ms = Performance.GetMonitor(Performance.Monitor.TimeProcess) * 1000, wall = (now - frameTicks) / 1000.0;
            GD.Print($"field steady: cast {castPending.Label} {(castPending.First ? "first" : "again")} process {ms:0.0} ms frame {wall:0.0} ms alloc {(alloc - frameAlloc) / 1024} KB");
            if (castPending.First) { firstWorst = Math.Max(firstWorst, ms); firstSum += ms; firstCount++; }
            else { againWorst = Math.Max(againWorst, ms); againSum += ms; againCount++; }
            castPending = default;
            StallRecorder.Step = "";
        }
        frameTicks = now; frameAlloc = alloc;
        var events = mobLayer.Tracker.Events;
        foreach (var m in mobList)
        {
            if (m.Walk == -2) { int w = mobLayer.NpcSequenceId(m.Oid, q => q.StartsWith("Walk", StringComparison.OrdinalIgnoreCase) || q.StartsWith("Run", StringComparison.OrdinalIgnoreCase)); if (w >= 0) m.Walk = w; }
            int t = (frames + m.Phase) % castEvery;
            if (t == 0 && m.Row.SkillIds.Length > 0 && mobMode != "walk" && !mobsQuiet)
            {
                int s = m.Next++ % m.Row.SkillIds.Length, id = m.Row.SkillIds[s];
                var p = Pos(m);
                bool first = castOnce.Add((m.Row.Id, id));
                events.Enqueue(new SkillUsedEvent(0, new SkillUse(++castUid, castUid, m.Oid, id, (short)m.Row.SkillLevel(s), 0,
                    new Vector3S((short)p.X, (short)p.Y, (short)p.Z), new System.Numerics.Vector3(MathF.Cos(m.Angle), MathF.Sin(m.Angle), 0),
                    new System.Numerics.Vector3(0, 0, Yaw(m)), 1f, false, false, 0, null)));
                m.Hp = m.Hp > 20_000 ? m.Hp - 10_000 : 1_000_000;
                events.Enqueue(new NpcHpEvent(0, m.Oid, m.Hp, 1_000_000));
                castPending = ($"{m.Row.Id}/{id}", first || castPending.First);
                StallRecorder.Step = $"cast {(castPending.First ? "first" : "again")} {castPending.Label}";
            }
            else if (t > castEvery / 2 && t % (int)MobStep == 0 && mobMode != "cast")
            {
                // walk half the cycle, stand through the cast's half
                m.Angle += 60f * MobStep / 60f / MobRadius;
                var p = Pos(m);
                events.Enqueue(new NpcMovedEvent(0, new NpcSync
                {
                    ObjectId = m.Oid, Flags = 1, Position = new Vector3S((short)p.X, (short)p.Y, (short)p.Z), RotationZ = Yaw(m),
                    Velocity = new Vector3S((short)(-60 * MathF.Sin(m.Angle)), (short)(60 * MathF.Cos(m.Angle)), 0), AnimSpeed = 1,
                    Sequence = (short)Math.Max(m.Walk, -1),
                }));
            }
        }
    }

    /// <summary>Counts the casts' quiet frame time; true while it is shorter than <see cref="MobQuietSeconds"/> with server npcs
    /// (the run's end waits).</summary>
    bool MobsDraining(double delta)
    {
        if (mobsQuiet) mobQuietFor += delta;
        return mobList.Count > 0 && mobQuietFor < MobQuietSeconds;
    }

    /// <summary>A server npc's skill not yet cast once: the warm-up holds.</summary>
    bool MobsWarming() => mobList.Count > 0 && mobMode != "walk" && castOnce.Count < mobSkills.Count;

    void PrintMobCasts()
    {
        if (mobList.Count == 0) return;
        GD.Print($"field steady: casts first {firstCount} worst {firstWorst:0.0} ms mean {(firstCount == 0 ? 0 : firstSum / firstCount):0.0} ms, again {againCount} worst {againWorst:0.0} ms mean {(againCount == 0 ? 0 : againSum / againCount):0.0} ms, then {mobQuietFor:0.0} s with no casts");
    }

    static System.Numerics.Vector3 Pos(Mob m) => m.Home + new System.Numerics.Vector3(MobRadius * MathF.Cos(m.Angle), MobRadius * MathF.Sin(m.Angle), 0);
    static float Yaw(Mob m) => (m.Angle * 180 / MathF.PI + 90) % 360;

    static Node3D FindPlayer(Node n)
    {
        if (n is Player p) return p;
        foreach (var c in n.GetChildren()) if (FindPlayer(c) is { } r) return r;
        return null;
    }
}
