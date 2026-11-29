using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2.Ui;
using Ms2Godot.World;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/breakable_actor_move.tscn) of the moving breakable actors on 02000062_tw_lith, whose four
/// flying gulls are MS2BreakableActor entities with moveDirection / moveDistance / moveDuration and a 180 degree turn at the
/// end of each leg (CBreakableObject::Update, breakableobject.cpp:359-445). The marker's move moves the model: after a few
/// seconds each gull's root is away from its rest place along its direction by speed times the time, and after the first
/// leg its body is turned half a circle.
/// Quits with 0 when it holds, else 1. Needs MS2_DATA and MS2_NIFXML (or local.cfg).
/// </summary>
public partial class BreakableActorMoveCheck : Node
{
    const string XBlock = "02000062_tw_lith";
    readonly List<string> fails = new();
    BreakableObjects markers;
    FieldNpcs fnpcs;
    readonly Dictionary<FieldEntity, (Vector3 Pos, float Yaw)> rest = new();
    int frame;
    bool done;

    public override void _Ready()
    {
        try
        {
            var packs = PackSet.Shared(Settings.DataDir);
            var builder = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs);
            var map = FieldMap.Load(packs, new FlatLibrary(packs), XBlock);
            var fb = new FieldBuilder(packs, AssetIndex.For(packs), builder);
            foreach (var _ in fb.BuildSteps(map)) { }
            AddChild(fb.World);
            var people = new Node3D { Name = "Characters" };
            AddChild(people);
            markers = new BreakableObjects { Pick = _ => 0 };
            markers.AttachField(map.Entities);
            fnpcs = new FieldNpcs(packs, AssetIndex.For(packs), builder);
            fnpcs.PlaceActors(people, map);
            var draws = new FieldBreakables(markers, fb.BreakableMeshDraws, fb.BreakableFadeDraws, fb.Colliders);
            AddChild(draws.Fader);
            draws.BindActors(fnpcs.BreakableActors);
            var movers = fnpcs.BreakableActors.Where(kv => markers.Find(kv.Key.Raw?.Id) is { Moves: true }).ToList();
            if (movers.Count != 4) fails.Add($"{XBlock}: {movers.Count} moving breakable actors, expected the 4 gulls");
            foreach (var (e, a) in fnpcs.BreakableActors)
                rest[e] = (a.Root.Position, a.Root.GetNode<Node3D>("Body").Rotation.Y);
        }
        catch (Exception e) { fails.Add(e.ToString()); }
    }

    void At(long ms, string what)
    {
        foreach (var (e, a) in fnpcs.BreakableActors)
        {
            var m = markers.Find(e.Raw?.Id);
            if (m == null || !m.Moves) continue;
            var (r0, yaw0) = rest[e];
            var d = a.Root.Position - r0;
            float want = m.Speed * (ms / 1000f);
            float got = d.Length();
            if (what == "out" && MathF.Abs(got - want) > want * 0.2f + 20f)
                fails.Add($"{e.Name}: {ms} ms: moved {got:F0} from its rest place, expected about {want:F0}");
            if (what == "turn" && MathF.Abs(MathF.Abs(Mathf.AngleDifference(yaw0, a.Root.GetNode<Node3D>("Body").Rotation.Y)) - Mathf.Pi) > 0.1f)
                fails.Add($"{e.Name}: {ms} ms: body not turned half a circle after the first leg");
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        if (markers == null || fails.Count > 0) { Done(); return; }
        frame++;
        // a simulated clock, 30 steps a second, local time = server time (the dev field's own feed)
        long ms = frame * 33L;
        markers.UpdateOnce((ulong)frame, ms, unchecked((int)ms));
        if (frame == 90) At(ms, "out");           // about 3 s into the first leg
        if (frame == 640) { At(ms, "turn"); Done(); }   // past the 20 s of the first leg
    }

    void Done()
    {
        if (done) return;
        done = true;
        GD.Print($"breakable actor move check: {(fails.Count == 0 ? "OK" : "FAIL\n  " + string.Join("\n  ", fails))}");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
        SetPhysicsProcess(false);
    }
}
