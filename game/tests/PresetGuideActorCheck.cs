using System.Collections.Generic;
using Godot;
using Ms2.Formats.Model;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2Godot.World;

namespace Ms2Godot.Tests;

/// <summary>
/// Check (res://tests/preset_guide_actor.tscn) of the construction guide model of an actor-preset item
/// (CKfmCubeGuide::LoadAsset's MS2Actor, cubecraft_3.cpp:328-338, <see cref="FieldCubes.PresetGuideModel"/>): on the house map
/// (62000000_UGC) with the field's actor spawner bound, 50400040 (a game table) and 50400322 (the pink bean dancer), both
/// actor presets whose KfmAsset is an asset catalog id, give an unparented actor root at the origin with its body's
/// AnimationPlayer. Needs MS2_DATA and MS2_NIFXML (or local.cfg). Quits with 0 when every check holds, else 1.
/// </summary>
public partial class PresetGuideActorCheck : Node3D
{
    const string MapName = "62000000_UGC";
    static readonly int[] Items = { 50400040, 50400322 };
    static readonly NodePath PlayerPath = "Body/Model/AnimationPlayer";
    readonly List<string> fails = new();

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
        var cells = Movement.CubeGrid.From(map).Cells;
        cells.InstallObjectOf = Net.LiveSession.InstallObjectOf;
        var cubes = new FieldCubes(fb, cells, flats, Net.LiveSession.ItemDataOf);
        AddChild(cubes);
        var people = new Node3D { Name = "Characters" };
        AddChild(people);
        cubes.BindSpawner(new FieldNpcs(packs, assets, builder), people);
        foreach (int item in Items)
        {
            var model = cubes.PresetGuideModel(item);
            Expect(model != null, $"{item} has a guide model");
            if (model == null) continue;
            Expect(model.GetParent() == null, $"{item} model is unparented");
            Expect(model.Position == Vector3.Zero, $"{item} model at the origin");
            Expect(model.GetNodeOrNull<AnimationPlayer>(PlayerPath) != null, $"{item} model is an actor (AnimationPlayer)");
            model.Free();
        }
        GD.Print($"preset guide actor: {(fails.Count == 0 ? "ok" : "FAIL\n  " + string.Join("\n  ", fails))}");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    void Expect(bool ok, string what)
    {
        if (!ok) fails.Add(what);
        else GD.Print($"preset guide actor:   ok {what}");
    }
}
