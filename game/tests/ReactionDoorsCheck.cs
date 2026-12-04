using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Ms2.Formats.Model;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2.Ui;
using Ms2Godot.World;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/reaction_doors.tscn) of the reaction props' enter pass (WorldService update, worldservice_1.cpp:
/// 10684-10776; src/Ms2.Ui/ReactionDoors, FieldNpcs.ReactionActors) on 02000134_bf, a field of sliding doors.
/// What the player should see: every door drawn at the load, shut (its InitialSequence); a player standing in a door's box
/// opens it (its reactionSequenceName plays); the box empty again, it shuts (InitialSequence plays again).
/// Quits with 0 when it holds, else 1. Needs MS2_DATA and MS2_NIFXML (or local.cfg).
/// </summary>
public partial class ReactionDoorsCheck : Node
{
    const string XBlock = "02000134_bf";
    readonly List<string> fails = new();

    public override void _Ready()
    {
        try { Run(); }
        catch (Exception e) { fails.Add(e.ToString()); }
        GD.Print($"reaction doors check: {(fails.Count == 0 ? "OK" : "FAIL\n  " + string.Join("\n  ", fails))}");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    void Run()
    {
        var packs = PackSet.Shared(Settings.DataDir);
        var builder = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs);
        var map = FieldMap.Load(packs, new FlatLibrary(packs), XBlock);
        var people = new Node3D { Name = "Characters" };
        AddChild(people);
        var fnpcs = new FieldNpcs(packs, AssetIndex.For(packs), builder);
        fnpcs.PlaceActors(people, map);
        var pass = new ReactionDoors();
        int n = pass.AttachField(map.Entities);
        pass.Play = (d, s) => { if (fnpcs.ReactionActors.TryGetValue(d.Entity, out var a)) a.PlayAnimation(s); };
        int drawn = pass.Doors.Count(d => fnpcs.ReactionActors.ContainsKey(d.Entity));
        GD.Print($"reaction doors check: {XBlock} {n} doors, {drawn} drawn");
        if (n == 0) { fails.Add("the field has no reaction door"); return; }
        if (drawn != n) fails.Add($"{n - drawn} doors not drawn");
        foreach (var d in pass.Doors.Where(d => fnpcs.BreakableActors.ContainsKey(d.Entity) && !d.Entity.HasMixin("MS2Breakable")))
            fails.Add($"{d.Entity.Raw.Id}: a plain door filed with the breakables");
        foreach (var d in pass.Doors.Where(d => fnpcs.ReactionActors.ContainsKey(d.Entity)))
        {
            var a = fnpcs.ReactionActors[d.Entity];
            if (!a.Visible) fails.Add($"{d.Entity.Raw.Id}: hidden at the load");
            if (d.RestSequence != null && a.Sequence != d.RestSequence) fails.Add($"{d.Entity.Raw.Id}: plays {a.Sequence ?? "nothing"} at the load, not {d.RestSequence}");
        }
        var far = new Vec3(1e6, 1e6, 1e6);
        double t = 100;
        int opened = 0;
        foreach (var d in pass.Doors.Where(d => fnpcs.ReactionActors.ContainsKey(d.Entity)))
        {
            var a = fnpcs.ReactionActors[d.Entity];
            t += 10;
            pass.Step(t, new[] { far });
            if (a.Sequence != d.RestSequence && d.RestSequence != null) fails.Add($"{d.Entity.Raw.Id}: left rest with nobody near ({a.Sequence})");
            t += 10;
            pass.Step(t, new[] { far, d.Position });
            if (d.Enabled || a.Sequence != d.OpenSequence)
            {
                // a few shipped sequence names are not the model's (the client's PlayAnimation changes nothing for them)
                if (a.Sequence == d.OpenSequence || d.Enabled) fails.Add($"{d.Entity.Raw.Id}: a player in the box: enabled={d.Enabled}, plays {a.Sequence}, not {d.OpenSequence}");
                else GD.Print($"reaction doors check: {d.Entity.Raw.Id} opens but the model has no {d.OpenSequence} (plays {a.Sequence})");
            }
            else opened++;
            t += 10;
            pass.Step(t, new[] { far });
            if (!d.Enabled) fails.Add($"{d.Entity.Raw.Id}: still open with the box empty");
            else if (d.RestSequence != null && a.Sequence != d.RestSequence && a.Sequence != d.OpenSequence) fails.Add($"{d.Entity.Raw.Id}: shut plays {a.Sequence}");
        }
        GD.Print($"reaction doors check: {opened} of {drawn} doors played their open sequence for a player in the box");
        if (opened == 0) fails.Add("no door opened");
    }
}
