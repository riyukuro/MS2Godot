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
/// Headless check (res://tests/moving_breakable_actors.tscn) of the moving breakables' drawn models against their boxes:
/// CBreakableObject::Update (breakableobject.cpp:359-445) moves the entity with SetPosition / SetRotation (:538-559), whose
/// Position and Rotation properties move the entity's scene graph node (ecr SceneGraphService::OnPropertyUpdate,
/// scenegraphservice.cpp:782-797), and puts the box actor at the same position (setGlobalPosition, :435-444). So the drawn
/// model and its box share one transform at every step, whether the model is an actor (the Actor mixin: the lifts with the
/// bird head, gulls, the bulbul props, MS2BreakableActor) or NIF mesh instances.
/// One field per kind of moving breakable (the census of every moving breakable on KMS and GMS2 data is in the commit):
/// each is built, its markers stepped <see cref="Steps"/> times on a fixed 33 ms clock, and after every step each moving
/// marker's drawn model is checked: an actor's root at the box's bottom centre with the box's z turn, a mesh instance at
/// its rest transform moved by the marker's offset and turn; and each moving model must have moved.
/// What the player should see: a lift's deck, posts and bird head rise and fall with the box the pc stands on.
/// Quits with 0 when it holds, else 1. Needs MS2_DATA and MS2_NIFXML (or local.cfg). Fields: --fields=a,b (default below).
/// </summary>
public partial class MovingBreakableActorsCheck : Node
{
    /// <summary>One field per moving kind: the lift (pe_fi_funct_elevator_A01_) of Red Wall, its sw_ twin, the gulls,
    /// MS2BreakableActor, the bulbul props, and NIF movers (el_move_woodbox_B04_, MS2BreakableNIF, the ke_move_elevator_A01 lifts).</summary>
    static readonly string[] DefaultFields =
    {
        "02000094_bf", "03000094_bf", "02000389_bf", "52000068_qd", "02000050_tw_periontown01", "02000142_bf", "02000275_bf",
    };
    const int Steps = 400, FrameMs = 33;
    const float Tolerance = 0.05f;

    readonly List<string> fails = new();
    readonly Dictionary<string, int> kinds = new();
    string[] fields;
    int next;

    public override void _Ready()
    {
        var arg = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--fields=", StringComparison.Ordinal));
        fields = arg != null ? arg["--fields=".Length..].Split(',', StringSplitOptions.RemoveEmptyEntries) : DefaultFields;
    }

    public override void _Process(double delta)
    {
        if (next >= fields.Length) { Done(); return; }
        try { Run(fields[next]); }
        catch (Exception e) { fails.Add($"{fields[next]}: {e}"); }
        next++;
    }

    void Run(string xblock)
    {
        var packs = PackSet.Shared(Settings.DataDir);
        var builder = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs);
        FieldMap map;
        try { map = FieldMap.Load(packs, new FlatLibrary(packs), xblock); }
        catch (Exception e) when (e is System.IO.FileNotFoundException or KeyNotFoundException) { GD.Print($"moving breakables check: {xblock} not in this data set"); return; }
        var fb = new FieldBuilder(packs, AssetIndex.For(packs), builder);
        foreach (var _ in fb.BuildSteps(map)) { }
        var root = new Node3D { Name = "Field_" + xblock };
        AddChild(root);
        root.AddChild(fb.World);
        var people = new Node3D { Name = "Characters" };
        root.AddChild(people);
        var markers = new BreakableObjects { Pick = _ => 0 };
        markers.AttachField(map.Entities);
        var fnpcs = new FieldNpcs(packs, AssetIndex.For(packs), builder);
        fnpcs.PlaceActors(people, map);
        var colliders = fb.Colliders;
        var draws = new FieldBreakables(markers, fb.BreakableMeshDraws, fb.BreakableFadeDraws, colliders);
        root.AddChild(draws.Fader);
        draws.BindActors(fnpcs.BreakableActors);

        var moving = markers.Moving.Where(m => m.Entity != null).ToList();
        var rest = new Dictionary<BreakableObjects.Marker, Transform3D[]>();
        var start = new Dictionary<BreakableObjects.Marker, Vector3>();
        var travel = new Dictionary<BreakableObjects.Marker, float>();
        var markerTravel = new Dictionary<BreakableObjects.Marker, float>();
        int actorsDrawn = 0, meshDrawn = 0, undrawn = 0, turning = 0;
        foreach (var m in moving)
        {
            string kind = (m.HasAnim ? "actor/" : "nif/") + m.Entity.ModelName;
            kinds[kind] = kinds.GetValueOrDefault(kind) + 1;
            if (m.MoveMode == 2) turning++;
            if (fnpcs.BreakableActors.TryGetValue(m.Entity, out var a)) { actorsDrawn++; start[m] = a.Root.GlobalPosition; }
            else if (draws.Instances(m.Entity) is { Count: > 0 } d)
            {
                meshDrawn++;
                rest[m] = d.Select(x => x.Xf).ToArray();
            }
            else undrawn++;
            travel[m] = 0;
            markerTravel[m] = 0;
        }
        GD.Print($"moving breakables check: {xblock}: {moving.Count} moving ({actorsDrawn} actors, {meshDrawn} mesh, {undrawn} not drawn, {turning} turning)");
        if (moving.Count == 0) fails.Add($"{xblock}: no moving breakable");
        if (ActorsWithKfm(moving) != actorsDrawn) fails.Add($"{xblock}: {ActorsWithKfm(moving) - actorsDrawn} moving actor breakables not drawn");

        int clock = 0, worstStep = -1;
        float worst = 0;
        string worstWhat = null;
        for (int step = 1; step <= Steps; step++)
        {
            clock += FrameMs;
            markers.UpdateOnce((ulong)step, clock, clock);
            foreach (var m in moving)
            {
                markerTravel[m] = Math.Max(markerTravel[m], (float)Math.Sqrt(Sq(m.Position.X - m.PosBase.X) + Sq(m.Position.Y - m.PosBase.Y) + Sq(m.Position.Z - m.PosBase.Z)));
                if (fnpcs.BreakableActors.TryGetValue(m.Entity, out var a))
                {
                    // the collider's bottom centre in the scene (the box's centre less half its height along field z), or the
                    // marker's point when it has no box; the model's turn against the marker's z turn
                    var box = draws.Box(m);
                    var bottom = box != null
                        ? colliders.ToGlobal(box.Position - new Vector3(0, 0, (float)m.Size.Z * 0.5f))
                        : colliders.ToGlobal(new Vector3((float)m.Position.X, (float)m.Position.Y, (float)m.Position.Z));
                    float off = a.Root.GlobalPosition.DistanceTo(bottom);
                    float turnOff = Mathf.RadToDeg(Mathf.Abs(Mathf.AngleDifference(a.Root.GetChild<Node3D>(0).Rotation.Y, Mathf.DegToRad((float)m.Rotation.Z))));
                    if (turnOff > 0.01f) off = Math.Max(off, 1000f + turnOff);
                    if (off > worst) { worst = off; worstStep = step; worstWhat = $"{m.Name} ({m.Entity.ModelName}) model at {a.Root.GlobalPosition}, collider bottom {bottom}, turn off {turnOff:0.00} deg"; }
                    travel[m] = Math.Max(travel[m], a.Root.GlobalPosition.DistanceTo(start[m]));
                }
                else if (rest.TryGetValue(m, out var at))
                {
                    // each instance at its rest transform moved by the marker's offset and turn, as the box is
                    var move = FieldBreakables.Displacement(m);
                    var all = draws.Instances(m.Entity);
                    for (int i = 0; i < at.Length; i++)
                    {
                        var want = move * at[i];
                        float off = all[i].Xf.Origin.DistanceTo(want.Origin) + (all[i].Xf.Basis.X - want.Basis.X).Length() * 1000f;
                        if (off > worst) { worst = off; worstStep = step; worstWhat = $"{m.Name} ({m.Entity.ModelName}) instance {i} at {all[i].Xf.Origin}, not {want.Origin}"; }
                        travel[m] = Math.Max(travel[m], all[i].Xf.Origin.DistanceTo(at[i].Origin));
                    }
                }
            }
        }
        // a drawn model whose marker moved must have moved with it (a long cycle may not start its move within the steps)
        var drawn = travel.Keys.Where(m => fnpcs.BreakableActors.ContainsKey(m.Entity) || rest.ContainsKey(m)).ToList();
        int moved = drawn.Count(m => markerTravel[m] >= 1f);
        int still = drawn.Count(m => markerTravel[m] >= 1f && travel[m] < 1f);
        GD.Print($"moving breakables check: {xblock}: {Steps} steps, {moved} of {drawn.Count} drawn moved their marker, worst drawn-vs-collider {worst:0.000}{(worstWhat != null ? $" at step {worstStep}: {worstWhat}" : "")}; {still} drawn models left behind");
        if (worst > Tolerance) fails.Add($"{xblock}: drawn model off its collider by {worst:0.000} at step {worstStep}: {worstWhat}");
        if (still > 0) fails.Add($"{xblock}: {still} drawn models stayed while their marker moved");
        if (moved == 0) fails.Add($"{xblock}: no drawn moving breakable moved in {Steps} steps");
        draws.Detach();
        root.QueueFree();
    }

    static int ActorsWithKfm(List<BreakableObjects.Marker> moving) => moving.Count(m => m.HasAnim && !string.IsNullOrEmpty(m.Entity.Get("KfmAsset")));

    static double Sq(double v) => v * v;

    bool done;

    void Done()
    {
        if (done) return;
        done = true;
        GD.Print($"moving breakables check: kinds {string.Join(", ", kinds.OrderBy(k => k.Key).Select(k => $"{k.Key} {k.Value}"))}");
        GD.Print($"moving breakables check: {(fails.Count == 0 ? "OK" : "FAIL\n  " + string.Join("\n  ", fails))}");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
        SetProcess(false);
    }
}
