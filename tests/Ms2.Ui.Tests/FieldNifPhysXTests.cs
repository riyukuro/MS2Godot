using Ms2.Formats.World;
using Ms2Godot.Tests;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// Field models without PhysXProp that are not breakables: ecrPhysX PropService::HandleSceneGraphAddedMessage
/// (PropService.cpp:445-452) gives their NIFs no PhysX prop, so <see cref="FieldCollision.NifPhysX"/> must leave them out.
/// The Tria flag decal (co_fi_funct_flag_C01, an MS2InteractObject the server never sends) stood in the way of a magic
/// arrow's per-step ray (magicdata.cpp:1017): ours stopped there and asked for the splash, the client's flew on to its
/// nonTargetMoveDistance end and played the remain effect.
/// </summary>
[DataFixture]
public class FieldNifPhysXTests
{
    [TestCase("02000001_tw_tria", "ID_P_50000004_0")]
    [TestCase("02000001_tw_tria", "50000013")]
    [GameData("kms")]
    public void AFieldModelWithoutPhysXPropHasNoNifCollision(string field, string name)
    {
        using var packs = new Ms2.Formats.Pack.PackSet(DataSets.Dir());
        var map = FieldMap.Load(packs, new FlatLibrary(packs), field);
        var e = map.Entities.FirstOrDefault(x => x.Name == name);
        Assert.That(e, Is.Not.Null, name);
        Assert.That(e.HasMixin("Mesh") && !string.IsNullOrEmpty(e.Get("NifAsset")), Is.True, "a mesh with a NIF");
        Assert.That(e.HasMixin("MS2InteractObject") && !e.HasMixin("PhysXProp") && !e.HasMixin("MS2Breakable"), Is.True);
        Assert.That(FieldCollision.NifPhysX(e), Is.False);
    }

    [TestCase("02000001_tw_tria")]
    [GameData("kms")]
    public void TheFieldsOwnMeshesKeepTheirs(string field)
    {
        using var packs = new Ms2.Formats.Pack.PackSet(DataSets.Dir());
        var map = FieldMap.Load(packs, new FlatLibrary(packs), field);
        int kept = map.Entities.Count(x => x.HasMixin("Mesh") && FieldCollision.NifPhysX(x));
        Assert.That(kept, Is.GreaterThan(100));
    }
}
