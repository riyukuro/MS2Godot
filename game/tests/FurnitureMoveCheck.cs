using System;
using System.Collections.Generic;
using Godot;
using Ms2.Formats.Pack;
using Ms2.Formats.Model;
using Ms2.Formats.World;
using Ms2.Net.Packets;
using Ms2.Ui;
using Ms2Godot.World;

namespace Ms2Godot.Tests;

/// <summary>
/// Check (res://tests/furniture_move.tscn) of what the "end" text key of a sequence does to placed furniture, on the house map
/// (62000000_UGC) as Field builds it:
/// <list type="bullet">
/// <item>CFunctionCubeObject::EndOfSequence (functioncubeobject.cpp:742-758): a switch told to open is in its move state for as
/// long as the opening sequence lasts, then in its open state; told to close, the same back to its closed one. Told to close
/// while it opens, the closing sequence lasts its whole length. A switch without a closing sequence is closed at once.</item>
/// <item>The furniture's node works per frame only while a move runs, and a cube taken away in its move leaves nothing running.</item>
/// <item>StateIdleSpawnObject::EndOfSequence (statenurturing.cpp:585): a nest's pet grows for as long as its growing sequence
/// lasts, then turns to its full one.</item>
/// </list>
/// Needs MS2_DATA and MS2_NIFXML (or local.cfg). Quits with 0 when every check holds, else 1.
/// </summary>
public partial class FurnitureMoveCheck : Node3D
{
    const string MapName = "62000000_UGC";
    // a door (Closed, Opened, Closing, Opening); the others are taken from the data's items (First)
    const int Door = 50400044, FirstItem = 50000000, LastItem = 50999999;
    const int ToClosed = 3, ToOpen = 4, NestKind = 0xd;

    readonly List<string> fails = new();
    readonly Node3D people = new() { Name = "Characters" };
    CubeCellMap cells;
    FieldCubes cubes;
    FieldNpcs spawner;
    NurturingPetLayer pets;
    Player viewer;
    IEnumerator<object> run;
    double now, last;   // the summed frame time, and the last frame's

    public override void _Ready()
    {
        var packs = PackSet.Shared(Settings.DataDir);
        var builder = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs);
        var flats = new FlatLibrary(packs);
        var map = FieldMap.Load(packs, flats, MapName);
        var assets = AssetIndex.For(packs);
        var fb = new FieldBuilder(packs, assets, builder) { IndexCubes = true };
        foreach (var _ in fb.BuildSteps(map)) { }
        AddChild(fb.World);
        var grid = Movement.CubeGrid.From(map);
        cells = grid.Cells;
        cells.InstallObjectOf = Net.LiveSession.InstallObjectOf;
        AddChild(cubes = new FieldCubes(fb, cells, flats, Net.LiveSession.ItemDataOf));
        AddChild(people);
        cubes.BindSpawner(spawner = new FieldNpcs(packs, assets, builder), people);
        viewer = new Player { Cubes = grid };
        AddChild(pets = new NurturingPetLayer(packs) { Viewer = viewer, Spawner = spawner, ActorParent = people, TermTagRunning = _ => true });
        run = Run();
    }

    public override void _Process(double delta)
    {
        if (run == null) return;
        now += delta;
        last = delta;
        bool more;
        try { more = run.MoveNext(); }
        catch (Exception e) { fails.Add($"{e.InnerException ?? e}"); more = false; }
        if (more) return;
        run = null;
        viewer.Free();
        GD.Print($"furniture move: {(fails.Count == 0 ? "ok" : $"FAIL {fails.Count}\n  " + string.Join("\n  ", fails))}");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    IEnumerator<object> Run()
    {
        for (int i = 0; i < 3; i++) yield return null;
        int at = CubeCell.Key(-5, -5, 1);

        var door = Place(at, Door);
        if (door != null)
        {
            Expect(door.State == 0 && !cubes.IsProcessing(), $"door placed: state {door.State}, node works {cubes.IsProcessing()}");
            foreach (var (flagTo, move) in new[] { (1, ToOpen), (0, ToClosed) })
            {
                Tell(door, flagTo);
                for (var w = Move(door, at, move, flagTo); w.MoveNext();) yield return null;
            }
            // closed again while it still opens
            Tell(door, 1);
            for (int i = 0; i < 5; i++) yield return null;
            Expect(door.State == ToOpen, $"door opening: state {door.State}");
            Tell(door, 0);
            for (var w = Move(door, at, ToClosed, 0); w.MoveNext();) yield return null;
            // taken away in its move
            Tell(door, 1);
            yield return null;
            Expect(cubes.IsProcessing(), "door opening: the node works");
            cells.RemoveCube(at, keep: false);
            yield return null;
            Expect(!cubes.IsProcessing(), "door taken away in its move: nothing runs");
        }

        // furniture that only has an opening move, a game desk in the KMS data
        FunctionCubes.Cube desk = null;
        for (int item; (item = First("furniture with an opening move only", o => AnimatedFunctionCubeTracker.IsAnimatedFunctionCube(o) && o.Sequences[ToOpen] != "" && o.Sequences[ToClosed] == "", 50201170)) != 0;)
        {
            desk = Place(at, item);
            if (desk == null || SequenceLength(at, desk.Data.Sequences[ToOpen]) > 0) break;
            // the data names a sequence its model does not have: no move to look at
            without.Add(item);
            desk = null;
            cells.RemoveCube(at, keep: false);
            yield return null;
        }
        if (desk != null)
        {
            Tell(desk, 1);
            for (var w = Move(desk, at, ToOpen, 1); w.MoveNext();) yield return null;
            Tell(desk, 0);
            yield return null;
            Expect(desk.State == 0 && !cubes.IsProcessing(), $"desk off, no sequence for it: state {desk.State}, node works {cubes.IsProcessing()}");
            cells.RemoveCube(at, keep: false);
            yield return null;
        }

        // a pet grows only in a nest of the running nurturing event (CubeSpawnObject::FUN_140a4f690); the layer takes every tag as running here
        static bool Nest(ObjectData.FunctionCube o) => o.ControlType == NestKind && o.Nurture is { RequiredGrowth.Count: >= 3 } n && n.PluralNpcIds.ContainsKey(1);
        string tag = FieldContents.Constants(PackSet.Shared(Settings.DataDir)).String("NurturingQuestTag", "");
        if (tag == "") { GD.Print("furniture move: this data has no nurturing event"); yield break; }
        int nestItem = First("nest of the event", o => Nest(o) && o.Nurture.QuestTag == tag, 0);
        if (nestItem == 0)
        {
            nestItem = First("nest, given the event's tag here", Nest, 0);
            if (nestItem == 0) yield break;
            Net.LiveSession.InstallObjectOf(nestItem).Value.Object.Cube.Nurture.QuestTag = tag;
        }
        var nest = Place(at, nestItem);
        if (nest?.Nurture?.Pet == null) { fails.Add("nest: no pet"); yield break; }
        for (int i = 0; i < 3 && pets.PetCount == 0; i++) yield return null;
        AnimationPlayer anim = null;
        foreach (var n in people.FindChildren("*", "AnimationPlayer", true, false))
            if (n is AnimationPlayer p && p.HasAnimation("Grow_A")) anim = p;
        if (anim == null) { fails.Add("nest: no growing pet"); yield break; }
        double length = anim.GetAnimation("Grow_A").Length, start = now, slack = 0;
        while (anim.CurrentAnimation == "Grow_A" && now - start < length + 3) { slack = Math.Max(slack, last); yield return null; }
        // a clip that does not loop is no longer the current one from its end on: the state may need a frame more
        for (int i = 0; i < 2 && !anim.HasAnimation("Full_A"); i++) yield return null;
        double took = now - start;
        Expect(anim.HasAnimation("Full_A") && anim.CurrentAnimation != "Grow_A", $"pet full after its growing: plays {anim.CurrentAnimation}");
        Expect(Math.Abs(took - length) < 4 * Math.Max(slack, last) + 0.05, $"pet grew {took:0.000} s of {length:0.000} s");
    }

    readonly HashSet<int> without = new();   // items passed over: their model lacks the sequence

    /// <summary>The known item (0: none) when the data has it so, else the data's first one; 0 when it has none (said in the output).</summary>
    int First(string what, Func<ObjectData.FunctionCube, bool> fits, int known)
    {
        bool Fits(int id) => !without.Contains(id) && Net.LiveSession.InstallObjectOf(id)?.Object.Cube is { Enabled: true } o && fits(o);
        int item = known != 0 && Fits(known) ? known : 0;
        for (int id = FirstItem; item == 0 && id <= LastItem; id++) if (Fits(id)) item = id;
        GD.Print(item == 0 ? $"furniture move: this data has no {what}" : $"furniture move: {what}: item {item}");
        return item;
    }

    FunctionCubes.Cube Place(int at, int item)
    {
        cells.Place(at, new CubeItemInfo { ItemId = item }, _ => true, 0);
        foreach (var c in cells.Functions.All) if (c.CellKey == at) return c;
        fails.Add($"{item}: not placed");
        return null;
    }

    void Tell(FunctionCubes.Cube cube, int state) => cells.Functions.Apply(new FunctionCubeState(cube.Id, state, true));

    /// <summary>The move lasts its sequence's length, to a few of the frames it was in, and then the node rests.</summary>
    IEnumerator<object> Move(FunctionCubes.Cube cube, int at, int move, int still)
    {
        string what = $"{cube.Data.Sequences[move]}";
        Expect(cube.State == move, $"{what}: state {cube.State}, want {move}");
        double length = SequenceLength(at, cube.Data.Sequences[move]), start = now, slack = 0;
        while (cube.State == move && now - start < length + 3) { yield return null; slack = Math.Max(slack, last); }
        double took = now - start;
        Expect(cube.State == still, $"{what}: then state {cube.State}, want {still}");
        Expect(length > 0.05 && Math.Abs(took - length) <= 2 * slack + 0.001, $"{what}: {took:0.000} s, the sequence has {length:0.000} s (longest frame {slack:0.000})");
        Expect(!cubes.IsProcessing(), $"{what}: the node rests after it");
    }

    double SequenceLength(int at, string sequence)
    {
        foreach (var n in cubes.NodeAt(at).FindChildren("*", "AnimationPlayer", true, false))
            if (n is AnimationPlayer p && p.HasAnimation(sequence)) return p.GetAnimation(sequence).Length;
        return 0;
    }

    void Expect(bool ok, string what)
    {
        if (!ok) fails.Add(what);
        else GD.Print($"furniture move:   ok {what}");
    }
}
