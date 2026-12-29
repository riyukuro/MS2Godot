using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Godot;
using Ms2.Formats.Model;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2.Net.Packets;
using Ms2.Net.Replay;
using Ms2.Ui;
using Ms2.Ui.Skills;
using Ms2Godot.Net;
using Ms2Godot.World;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/thrown_draw.tscn) of what the physics throws (<see cref="StepBlend"/>), at frames limited to 60, 144
/// and 240: a killed mob, a broken object's box and a home ball.
/// - in every picture of the flight each is drawn further by its speed times the frame's step (it stood still in three of four
///   pictures at 240 while it was drawn at the physics' own 60 steps);
/// - each comes to rest at the body's own end, at the same place at every rate and where it did before; the mob after the same number of physics
///   steps, the box within one (its 0.4 s of rest are counted on the client's clock).
/// The time of a frame's drawing with 30 balls in flight is printed. Quits with 0 when all hold, else 1. Needs MS2_DATA.
/// </summary>
public partial class ThrownDrawCheck : Node3D
{
    static readonly int[] Rates = [60, 144, 240];
    const int Balls = 30;
    /// <summary>How far a picture's move may be off speed times step, as a part of one physics step's move (the box brakes a little).</summary>
    const double MaxOff = 0.05;
    /// <summary>How far apart the ends at two rates may lie (units; a cube is 150).</summary>
    const float MaxEndGap = 1f;
    /// <summary>Where the box, and the mob of the Korean data, came to rest at 60 when they were still drawn at the physics' own steps.</summary>
    static readonly Vector3 BoxEnd = new(931.10f, -2.98f, 0.05f), MobEnd = new(209.70f, -0.76f, 7.76f);
    const int MobOfEnd = 21000001;

    /// <summary>One thrown thing at one rate: the level move and the step of each picture in flight, and where it ended.</summary>
    sealed class Track
    {
        public readonly List<(double Move, double Step)> Moves = new();
        public Vector3 Last, End;
        public bool Set;

        public void Add(Vector3 at, double step, bool counts)
        {
            if (Set && counts) Moves.Add((new Vector2(at.X - Last.X, at.Z - Last.Z).Length(), step));
            Last = End = at;
            Set = true;
        }
    }

    readonly List<string> fails = new();
    Action<double> frame;
    void Check(bool ok, string what) { if (!ok) fails.Add(what); }

    public override void _Process(double delta) => frame?.Invoke(delta);

    public override async void _Ready()
    {
        ProcessPriority = int.MaxValue;     // after the ball layer's own frame
        OS.LowProcessorUsageModeSleepUsec = 1;      // without a window a frame waits this long (6.9 ms), which is no more than 145 a second
        try { await Run(); }
        catch (Exception e) { fails.Add($"{e.InnerException ?? e}"); }
        Engine.MaxFps = 0;
        GD.Print($"thrown draw: {(fails.Count == 0 ? "ok" : "FAIL\n  " + string.Join("\n  ", fails))}");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    static FieldEntity Box(string id, int y)
    {
        var flat = new FlatModel { Name = "thrown_draw_box" };
        flat.Mixins.Add(FieldVibrates.Model);
        flat.Props["Enabled"] = "True";
        flat.Props["ShapeDimensions"] = "150, 150, 150";
        var raw = new XEntity { Id = id, ModelName = flat.Name, Name = id };
        raw.Props["Position"] = $"0, {y}, 0";
        raw.Props["brokenDefence"] = "50"; raw.Props["brokenTick"] = "4000"; raw.Props["resetTimer"] = "100000";
        raw.Props["frequency"] = "2"; raw.Props["amp"] = "10"; raw.Props["duration"] = "1"; raw.Props["dampingstarttime"] = "0.5";
        raw.Props["GeneratePhysX"] = "True";
        return new FieldEntity { Raw = raw, Flat = flat };
    }

    async System.Threading.Tasks.Task Run()
    {
        var packs = PackSet.Shared(Settings.DataDir);
        var builder = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs);
        var table = new NpcTable(packs);
        var npcs = new NpcLayer(packs, builder, table, this) { SceneGravity = () => Movement.MoveConfig.SceneGravity };
        var floor = new StaticBody3D { CollisionLayer = 1, CollisionMask = 0 };
        floor.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(40000, 100, 40000) }, Position = new Vector3(0, -50, 0) });
        AddChild(floor);

        // the boxes: one a rate
        var boxes = Rates.Select((_, k) => Box($"thrown{k}", -3000 - 1000 * k)).ToList();
        var model = new FieldVibrates { Random01 = () => 0f, RandomBit = () => 1 };
        model.AttachField(boxes, 0);
        var draws = new FieldVibrateDraws(model, new Dictionary<FieldEntity, List<(MultiMesh Mm, int Index)>>(),
            new Dictionary<FieldEntity, List<FieldBuilder.FadeDraw>>(), new Dictionary<FieldEntity, FieldBuilder.TriggerCollider>());
        AddChild(draws.Fader);
        FieldVibrates.Entry boxEntry = null; Vector3 boxBody = default;
        var read = model.DebrisRead;
        model.DebrisRead = x =>
        {
            var p = read(x);
            if (p is { } q)
            {
                boxEntry = x;
                var foot = q.Centre - System.Numerics.Vector3.Transform(System.Numerics.Vector3.UnitZ, q.Turn) * 75f;
                boxBody = new Vector3(foot.X, foot.Z, -foot.Y);
            }
            return p;
        };
        var balls = new UgcBallLayer(null, null);
        AddChild(balls);

        // the first field mob that is thrown up and back, killed by the first skill that throws
        var skills = GameTables.Shared(packs, "en").Skills.Skills;
        var push = skills.Rows.OrderBy(s => s.Id).SelectMany(s => s.Levels).First(l => l.Push.Up > 0 && l.Push.Back > 0);
        FieldAddNpc Dying(int obj, int id, Vector3 at)
        {
            var n = new FieldAddNpc { ObjectId = obj, NpcId = id, Position = new System.Numerics.Vector3(at.X, -at.Z, at.Y) };
            n.Stats[0].Health = 100;
            n.Stats[2].Health = 0;
            return n;
        }
        int obj = 100, mob = 0;
        foreach (var r in table.Rows.Where(r => !r.IsBoss && r.PushUp > 0 && r.PushBack > 0 && r.DeadUpActions.Length > 0
                     && r.CollisionWidth > 0 && r.CollisionDepth > 0 && r.CollisionHeight > 0).OrderBy(r => r.Id).Take(40))
        {
            npcs.Add(new NpcAddedEvent(0, Dying(++obj, r.Id, new Vector3(-15000, 0, -15000))));
            bool has = r.DeadUpActions.All(a => npcs.HasSequence(obj, a));
            npcs.Remove(obj, false);
            if (has) { mob = r.Id; break; }
        }
        Check(mob != 0, "no field mob with a push and a model holding its up actions");

        var ends = new Dictionary<string, List<Vector3>>();
        double clock = 1000;
        List<int>[] steps = [[], []];
        int boxSteps = 0; ulong boxMade = 0;
        var released = model.DebrisReleased;
        model.DebrisReleased = x => { released(x); boxSteps = (int)(Engine.GetPhysicsFrames() - boxMade); };
        for (int k = 0; k < Rates.Length; k++)
        {
            int rate = Rates[k], id = ++obj;
            Engine.MaxFps = rate;
            for (int i = 0; i < rate / 2; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            var from = new Vector3(0, 0, 2000 * k);      // a removed mob keeps its capsule for a while: each has its own place
            npcs.Add(new NpcAddedEvent(0, Dying(id, mob, from)));
            Track npc = new(), box = new(), ball = new();
            boxEntry = null; boxSteps = 0;
            var ballEntity = 500 + k;
            balls.Manager.Apply(new UgcBallMessage.Add(ballEntity, 1, 0, 3000, 400, 75), 0);
            balls.Manager.Apply(new UgcBallMessage.Update(ballEntity, 1, 0, 3000, 400, 4, 0, 3, 0, 4, 0), 0);
            var ballRoot = balls.GetNode<Node3D>($"UGCBall_{ballEntity}");
            double flown = 0;
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            npcs.Rand = new Random(7);
            npcs.Hit(id, NpcHitKind.Cast, -10, true, HitOwner.Pc, null, new NpcHitPush(push.Push, 3, new System.Numerics.Vector3(1, 0, 0)));
            Check(npcs.PushBodies == 1, $"{rate}: the killing cast threw nothing");
            var outcome = model.Apply(new Vibrate(0, boxes[k].Raw.Id, 1, 70000065, 1, 0, 0, new Vector3S(-100, (short)(-3000 - 1000 * k), 0), k + 1, "", "", 0), 99, (uint)clock);
            Check(outcome == FieldVibrates.Outcome.Broke, $"{rate}: the box gave {outcome}, not a break");
            boxMade = Engine.GetPhysicsFrames();
            frame = delta =>
            {
                clock += delta * 1000; flown += delta;
                npcs.Process((float)delta);
                model.Update((uint)clock);
                bool air = flown is > 0.05 and < 0.12;      // before the first touch of the floor
                if (npcs.RootOf(id) is { } root) { npc.Add(root.Position, delta, air); }
                if (boxEntry != null && draws.Flying > 0)
                {
                    // the middle of the box: it turns about it
                    var o = boxEntry.Offset + System.Numerics.Vector3.Transform(System.Numerics.Vector3.UnitZ, boxEntry.Turn ?? System.Numerics.Quaternion.Identity) * 75f;
                    box.Add(new Vector3(o.X, o.Z, -o.Y), delta, air);
                }
                ball.Add(ballRoot.Position, delta, air);
            };
            ulong until = Time.GetTicksMsec() + 12000;
            while ((npcs.PushBodies > 0 || draws.Flying > 0 || flown < 4) && Time.GetTicksMsec() < until) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            frame = null;
            Check(npcs.PushBodies == 0 && draws.Flying == 0, $"{rate}: {npcs.PushBodies} thrown mobs and {draws.Flying} boxes still fly");
            var off = boxEntry.Offset; var end = new Vector3(off.X, off.Z, -off.Y) + new Vector3(0, 0, 3000 + 1000 * k);
            Check(end.DistanceTo(boxBody) < 0.5f, $"{rate}: the box is drawn at {end}, its body ended at {boxBody}");
            var b = balls.Manager.Find(ballEntity).PositionMs2;
            ball.End = ballRoot.Position;
            Check(ball.End.DistanceTo(new Vector3(b.X, b.Z, -b.Y)) < 0.5f || balls.IsProcessing(), $"{rate}: the ball rests drawn at {ball.End}, not at {b}");
            npc.End = npcs.RootOf(id)?.Position ?? npc.End;
            Report("mob", rate, npc); Report("box", rate, box); Report("ball", rate, ball);
            void End(string what, Vector3 at) { if (!ends.TryGetValue(what, out var l)) ends[what] = l = new(); l.Add(at); }
            End("mob", npc.End - from); steps[0].Add(npcs.PushStepsOf(id)); steps[1].Add(boxSteps); End("box", end - new Vector3(0, 0, 3000 + 1000 * k));
            npcs.Remove(id, false);
            balls.Manager.Apply(new UgcBallMessage.Remove(ballEntity), 0);
        }
        foreach (var (what, l) in ends)
        {
            float gap = l.Max(a => l.Max(c => a.DistanceTo(c)));
            GD.Print($"{what}: ends {string.Join(" ", l.Select(a => $"({a.X:0.00} {a.Y:0.00} {a.Z:0.00})"))}, {gap:0.000} apart");
            Check(gap <= MaxEndGap, $"the {what} ended {gap:0.00} units apart at {string.Join("/", Rates)} fps");
        }
        Check(ends["box"][0].DistanceTo(BoxEnd) <= MaxEndGap, $"the box rests at {ends["box"][0]} at 60, not at {BoxEnd} as before");
        if (mob == MobOfEnd) Check(ends["mob"][0].DistanceTo(MobEnd) <= MaxEndGap, $"the mob {mob} rests at {ends["mob"][0]} at 60, not at {MobEnd} as before");
        if (mob != MobOfEnd) GD.Print($"mob {mob}: no end known to compare with");
        GD.Print($"physics steps to the rest: mob {string.Join(" ", steps[0])}, box {string.Join(" ", steps[1])}");
        Check(steps[0].Min() > 0 && steps[0].Min() == steps[0].Max(), $"the mob rested after {string.Join("/", steps[0])} physics steps at {string.Join("/", Rates)} fps");
        Check(steps[1].Min() > 0 && steps[1].Max() - steps[1].Min() <= 1, $"the box rested after {string.Join("/", steps[1])} physics steps at {string.Join("/", Rates)} fps");
        await Cost(balls);
        npcs.DropPushBodies();
        draws.Detach();
    }

    void Report(string what, int rate, Track t)
    {
        if (t.Moves.Count == 0) { fails.Add($"{rate}: no picture of the {what} in flight"); return; }
        double speed = t.Moves.Sum(m => m.Move) / t.Moves.Sum(m => m.Step), unit = speed / Engine.PhysicsTicksPerSecond;
        int still = t.Moves.Count(m => m.Move < 1e-3);
        double worst = t.Moves.Max(m => Math.Abs(m.Move - speed * m.Step)) / Math.Max(unit, 1e-9);
        GD.Print($"{what,-5} {rate,4} fps ({t.Moves.Count / t.Moves.Sum(m => m.Step):0}): {t.Moves.Count} pictures in flight at {speed:0} units/s, {still} without a move, worst {100 * worst:0.0} % of a step off");
        Check(speed > 50, $"{rate}: the {what} hardly moved ({speed:0} units/s)");
        Check(still == 0, $"{rate}: the {what} stood still in {still} of {t.Moves.Count} pictures of its flight");
        Check(worst <= MaxOff, $"{rate}: the {what}'s move in a picture is {100 * worst:0.0} % of a step off its speed");
    }

    /// <summary>What a frame's drawing of 30 balls in flight takes.</summary>
    async System.Threading.Tasks.Task Cost(UgcBallLayer layer)
    {
        for (int i = 0; i < Balls; i++)
        {
            layer.Manager.Apply(new UgcBallMessage.Add(900 + i, 1, 400 * i, 6000, 3000, 75), 0);
            layer.Manager.Apply(new UgcBallMessage.Update(900 + i, 1, 400 * i, 6000, 3000, 0, 4, 8, 4, 0, 0), 0);
        }
        for (int i = 0; i < 3; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        var us = new List<double>(); long bytes = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 400; i++)
        {
            long a = Stopwatch.GetTimestamp();
            layer._Process(0.004);
            us.Add(Stopwatch.GetElapsedTime(a).TotalMicroseconds);
        }
        bytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
        us.Sort();
        GD.Print($"{Balls} balls in flight: a frame's drawing {us[200]:0.0} us (median), {us[396]:0.0} us (99 %), {bytes} B in 400 frames with the list of times");
    }
}
