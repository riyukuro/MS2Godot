using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Godot;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2.Net.Packets;
using Ms2.Net.Replay;
using Ms2Godot.Net;
using Ms2Godot.Ui;
using Ms2Godot.World;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/bird_lerp.tscn, game data) of the bird lerp on plain nif effect parts (CBirdMovement,
/// orbmovement.cpp:110-224; set on the root of every nif part with &lt;lerp type="bird"&gt;, nifeffectparam.cpp:693-702; run
/// by EffectNode::UpdateWorldData @0x1411a3720, effectservice.cpp:967-970). Every effect xml with such a part is kept on
/// another player through the field's effect service, as a buff's keep effect is; after the parts' start delays and a
/// still frame, the player steps 300 units aside and one frame of 1/60 s runs. Each bird part's root must then stand
/// where the bird flies it: from the old place toward the new one at the velocity, faster by the rate times the share
/// past the max length (vfunc_2 @0x141625a40), not on the player's new place. Then it must reach the player within two
/// seconds. A part placed in the world at the player (attach type 0) does not follow the player, so its root stays. A part the service does not make is listed with the count. Needs MS2_DATA and MS2_NIFXML (or local.cfg).
/// Quits with 0 when every made bird part trails (0 bad) and every bird part is made, else 1.
/// </summary>
public partial class BirdLerpCheck : Node3D
{
    const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
    const int Other = Ms2.Audio.SoundMusicEffectState.CasterOtherPc;
    const float Frame = 1f / 60f, Step = 300f;
    readonly List<string> fails = new();

    public override void _Ready()
    {
        try { Run(); }
        catch (System.Exception e) { fails.Add($"{e.GetType().Name}: {e.Message}\n{e.StackTrace}"); }
        foreach (var f in fails) GD.PrintErr("FAIL " + f);
        GD.Print(fails.Count == 0 ? "bird lerp: ok" : $"bird lerp: {fails.Count} FAILED");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    void Run()
    {
        var packs = PackSet.Shared(Settings.DataDir);
        var builder = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs);
        var field = new FieldStub(packs);
        AddChild(field);
        var fx = new RegionSkills(packs, builder);
        field.AddChild(fx);
        var layer = new RemoteLayer(field, builder, 1);
        var user = new FieldAddUser { ObjectId = 5, User = new UserBlock { Name = "r5", CharacterId = 105, Gender = 1, JobCode = 110 } };
        layer.Tracker.Events.Enqueue(new UserAddedEvent(0, user, false));
        layer._Process(0);
        var users = (System.Collections.IDictionary)typeof(RemoteLayer).GetField("users", Private).GetValue(layer);
        var r = users.Contains(5) ? users[5] : null;
        var visual = r != null ? (Node3D)r.GetType().GetField("Visual").GetValue(r) : null;
        if (visual == null) { fails.Add("no other player"); return; }
        var home = visual.GlobalPosition;
        var at = EffectView.Client(home);
        fx.ViewerOf = () => at;

        var table = new EffectTable(packs);
        var seen = new HashSet<EffectInstance>();
        int rows = 0, made = 0, bad = 0, xmls = 0, still = 0;
        var notMade = new List<string>();
        foreach (var entry in packs.List("Xml").Where(e => e.StartsWith("effect/", System.StringComparison.Ordinal) && e.EndsWith(".xml", System.StringComparison.Ordinal)).OrderBy(e => e, System.StringComparer.Ordinal))
        {
            string xml = entry.Substring("effect/".Length);
            var parts = table.Get(xml);
            if (parts == null) continue;
            var birds = parts.Where(p => p.Type == "nif" && p.EffectObjectKfm.Length == 0 && BirdMovement.For(p) != null).ToList();
            if (birds.Count == 0) continue;
            xmls++; rows += birds.Count;
            visual.GlobalPosition = home;
            int h = fx.SpawnOn(xml, visual, Other);
            var mine = new List<EffectInstance>();
            Collect(visual, seen, mine); Collect(fx, seen, mine);
            mine.RemoveAll(i => i.Bird == null);
            if (mine.Count != birds.Count) notMade.Add($"{xml}: {mine.Count} of {birds.Count} made");
            // the start delays, then a still frame: the first update takes the root's place
            foreach (var i in mine) if (i.Delay > 0) i._Process(i.Delay);
            StepAll(mine, Frame);
            var before = mine.Select(Root).ToArray();
            var follows = new float[mine.Count];
            visual.GlobalPosition = home + new Vector3(Step, 0, 0);
            StepAll(mine, Frame);
            for (int k = 0; k < mine.Count; k++)
            {
                var b = mine[k].Bird;
                // a part in the world at the actor's place (attach type 0, nifeffectparam.cpp:1044) does not follow it: its
                // target stays and so does the root
                float moved = visual.IsAncestorOf(mine[k]) ? Step : 0;
                follows[k] = moved;
                float over = Mathf.Max(0, moved - b.MaxLength);
                float speed = b.Velocity + b.Velocity * (over / b.MaxLength) * b.Rate;
                var want = moved / speed <= Frame ? before[k] + new Vector3(moved, 0, 0) : before[k] + new Vector3(speed * Frame, 0, 0);
                if (moved == 0) still++;
                var got = Root(mine[k]);
                made++;
                if (mine[k].Finished || got.DistanceTo(want) > 0.5f)
                {
                    bad++;
                    if (bad <= 20) fails.Add($"{xml}: the root at {got - before[k]} from its place after the step, the bird flies it {want - before[k]}{(mine[k].Finished ? " (ended)" : "")}");
                }
            }
            // two seconds still at the new place: every root reaches it
            for (int s = 0; s < 120; s++) StepAll(mine, Frame);
            for (int k = 0; k < mine.Count; k++)
                if (!mine[k].Finished && Root(mine[k]).DistanceTo(before[k] + new Vector3(follows[k], 0, 0)) > 0.5f)
                { bad++; fails.Add($"{xml}: the root {Root(mine[k]) - before[k]} after two seconds, short of the player's step"); }
            // a root that has reached its target has turned back to it too (a third of the way a frame) with its first
            // scale: the same world as the root's placement without the bird
            for (int k = 0; k < mine.Count; k++)
            {
                if (mine[k].Finished) continue;
                var z = mine[k].GetNode<Node3D>("Z");
                var flown = z.GlobalTransform;
                var b = mine[k].Bird;
                mine[k].Bird = null;
                var placed = z.GlobalTransform;
                mine[k].Bird = b;
                if (!Near(flown.Basis, placed.Basis) || flown.Origin.DistanceTo(placed.Origin) > 0.5f)
                { bad++; fails.Add($"{xml}: the root's world {flown} after two seconds, its placement {placed}"); }
            }
            fx.FadeOut(h, 0);
            foreach (var i in mine) if (!i.Finished) i.SetProcess(false);
            seen.RemoveWhere(e => !IsInstanceValid(e) || e.Finished);   // a finished one is played again (EffectPool)
        }
        GD.Print($"bird lerp: {xmls} xmls, {rows} bird parts, {made} made, {bad} bad, {rows - made} not made, {still} in the world (not following the player)");
        foreach (var n in notMade) GD.Print("bird lerp: not made " + n);
        Delayed(fx, visual, home, seen);
        if (rows == 0) fails.Add("no effect xml has a bird part");
        if (notMade.Count > 0) fails.Add($"{rows - made} bird parts not made");
        Cost(fx, visual, home, seen);
    }

    /// <summary>A delayed root (no bird part in the data has a start delay, so one is restarted with one): the bird takes
    /// its target when the part is made (nifeffectparam.cpp:746-750), so a player that steps 300 aside during the delay is
    /// flown to from the old place, not reached at once.</summary>
    void Delayed(RegionSkills fx, Node3D visual, Vector3 home, HashSet<EffectInstance> seen)
    {
        visual.GlobalPosition = home;
        int h = fx.SpawnOn("ch/skill/heavygunner/eff_heavygunner_satellite_keep_01.xml", visual, Other);
        var got = new List<EffectInstance>();
        Collect(visual, seen, got); Collect(fx, seen, got);
        var i = got.FirstOrDefault(e => e.Bird != null);
        if (i == null) { fails.Add("delayed: no bird root"); return; }
        i.Restart(0.1f);
        StepAll(new List<EffectInstance> { i }, Frame);
        var start = Root(i);
        visual.GlobalPosition = home + new Vector3(Step, 0, 0);
        StepAll(new List<EffectInstance> { i }, 0.1f);
        StepAll(new List<EffectInstance> { i }, Frame);
        var b = i.Bird;
        float over = Mathf.Max(0, Step - b.MaxLength), speed = b.Velocity + b.Velocity * (over / b.MaxLength) * b.Rate;
        var want = Step / speed <= Frame ? start + new Vector3(Step, 0, 0) : start + new Vector3(speed * Frame, 0, 0);
        if (Root(i).DistanceTo(want) > 0.5f) fails.Add($"delayed: the root at {Root(i) - start} from where it was made, the bird flies it {want - start}");
        else GD.Print($"bird lerp: a delayed root flies {Root(i) - start} from where it was made");
        fx.FadeOut(h, 0);
        foreach (var e in got) e.SetProcess(false);
        visual.GlobalPosition = home;
    }

    /// <summary>The bird's cost: 20 bird roots of the Golden Eagle's keep effect on a player that circles 200 units out (so
    /// every root flies), 300 frames with the bird and 300 with it taken off, three times each: the managed bytes the
    /// frames allocate and the wall time. The bird must allocate nothing.</summary>
    void Cost(RegionSkills fx, Node3D visual, Vector3 home, HashSet<EffectInstance> seen)
    {
        const string Eagle = "ch/skill/ranger/eff_ranger_goldeneagle_keep_01.xml";
        visual.GlobalPosition = home;
        var list = new List<EffectInstance>();
        for (int n = 0; n < 40 && list.Count < 20; n++)
        {
            fx.SpawnOn(Eagle, visual, Other);
            var got = new List<EffectInstance>();
            Collect(visual, seen, got); Collect(fx, seen, got);
            foreach (var i in got) if (i.Bird != null && list.Count < 20) list.Add(i); else i.SetProcess(false);
        }
        if (list.Count < 20) { fails.Add($"only {list.Count} bird roots for the cost"); return; }
        var birds = list.Select(i => i.Bird).ToArray();
        foreach (var i in list) if (i.Delay > 0) i._Process(i.Delay);
        float angle = 0;
        (long bytes, double ms) Run(int frames)
        {
            long b0 = System.GC.GetAllocatedBytesForCurrentThread(), t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            for (int f = 0; f < frames; f++)
            {
                angle += 0.05f;
                visual.GlobalPosition = home + new Vector3(Mathf.Cos(angle) * 200, 0, Mathf.Sin(angle) * 200);
                StepAll(list, Frame);
            }
            return (System.GC.GetAllocatedBytesForCurrentThread() - b0, (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency / frames);
        }
        Run(60);   // warm
        long withBytes = long.MaxValue, withoutBytes = long.MaxValue; double withMs = double.MaxValue, withoutMs = double.MaxValue;
        for (int k = 0; k < 3; k++)
        {
            for (int i = 0; i < list.Count; i++) list[i].Bird = birds[i];
            Run(10);
            var a = Run(300);
            foreach (var i in list) i.Bird = null;
            Run(10);
            var b = Run(300);
            withBytes = System.Math.Min(withBytes, a.bytes); withMs = System.Math.Min(withMs, a.ms);
            withoutBytes = System.Math.Min(withoutBytes, b.bytes); withoutMs = System.Math.Min(withoutMs, b.ms);
        }
        int finished = list.Count(i => i.Finished);
        GD.Print($"bird lerp cost: 20 roots, 300 frames: with the bird {withBytes} B, {withMs:0.0000} ms/frame; without {withoutBytes} B, {withoutMs:0.0000} ms/frame; "
            + $"the bird {(withMs - withoutMs) * 1000:0.0} us/frame for 20 ({(withMs - withoutMs) * 1000 / 20:0.00} us each); {finished} ended");
        if (withBytes > withoutBytes) fails.Add($"the bird allocates: {withBytes} B with it, {withoutBytes} B without, over 300 frames");
        if (finished > 0) fails.Add($"{finished} of the 20 looping effects ended during the cost run");
    }

    static bool Near(Basis a, Basis b) =>
        (a.X - b.X).Length() + (a.Y - b.Y).Length() + (a.Z - b.Z).Length() < 1e-3f * (1 + b.X.Length());

    static Vector3 Root(EffectInstance i) => i.GetNode<Node3D>("Z").GlobalPosition;

    /// <summary>One frame for the effects: the hosts that follow their node first (priority 1000), then each effect.</summary>
    static void StepAll(List<EffectInstance> list, float dt)
    {
        foreach (var i in list)
            for (var n = i.GetParent(); n != null; n = n.GetParent())
                if (n is SeparateNode3D || n is EffectDummyNode3D) n._Process(dt);
        foreach (var i in list) i._Process(dt);
    }

    static void Collect(Node n, HashSet<EffectInstance> seen, List<EffectInstance> into)
    {
        if (n is EffectInstance e && seen.Add(e)) into.Add(e);
        foreach (var c in n.GetChildren()) Collect(c, seen, into);
    }
}
