using System.Collections.Generic;
using Godot;
using Ms2.Formats.Model;
using Ms2.Formats.Pack;
using Ms2Godot.Net;

namespace Ms2Godot.Tests;

/// <summary>
/// Check (res://tests/guide_doll.tscn) of a fitting doll item's construction guide doll (CFittingDollCubeGuide::CreateDoll,
/// cubecraft_3.cpp:274-277, <see cref="FittingDollLayer.BuildGuideDoll"/>): 50400016, a fitting doll item on both data sets,
/// gives an unparented root at the origin holding a dressed body with meshes; an item without item data gives none
/// (InitFromItem returns 0, fittingdollslot_1.cpp:267-269). Which items get a doll is the craft's check
/// (CubeCraftState.ConstructionGuide.ModelOf). Needs MS2_DATA and MS2_NIFXML (or local.cfg). Quits with 0 when every check holds, else 1.
/// </summary>
public partial class GuideDollCheck : Node3D
{
    const int Doll = 50400016, NoData = 0;
    readonly List<string> fails = new();

    public override void _Ready()
    {
        var packs = PackSet.Shared(Settings.DataDir);
        var builder = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs);
        var model = FittingDollLayer.BuildGuideDoll(builder, Doll);
        Expect(model != null, $"{Doll} has a guide doll");
        if (model != null)
        {
            Expect(model.GetParent() == null, $"{Doll} doll is unparented");
            Expect(model.Position == Vector3.Zero, $"{Doll} doll at the origin (no hover)");
            int meshes = Meshes(model);
            Expect(meshes > 0, $"{Doll} doll body has meshes ({meshes})");
            model.Free();
        }
        var none = FittingDollLayer.BuildGuideDoll(builder, NoData);
        Expect(none == null, "an item without data has no guide doll");
        none?.Free();
        GD.Print($"guide doll: {(fails.Count == 0 ? "ok" : "FAIL\n  " + string.Join("\n  ", fails))}");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    static int Meshes(Node n)
    {
        int c = n is MeshInstance3D { Mesh: not null } ? 1 : 0;
        for (int i = 0; i < n.GetChildCount(); i++) c += Meshes(n.GetChild(i));
        return c;
    }

    void Expect(bool ok, string what)
    {
        if (!ok) fails.Add(what);
        else GD.Print($"guide doll:   ok {what}");
    }
}
