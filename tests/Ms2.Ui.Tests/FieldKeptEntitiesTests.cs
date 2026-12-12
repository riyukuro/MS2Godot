using System.Linq;
using Ms2.Formats.World;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The map entities the field keeps once it is built (<see cref="FieldKeptEntities"/>): every later reader of the
/// trimmed map finds the entities it takes. The house marks read the MS2SalePost entities (HudScene.HouseMarksOnEntry), the
/// billboard and reactor installs the <see cref="BillboardInstallEnv.RestrictedEntityModels"/> models.</summary>
[DataFixture]
public class FieldKeptEntitiesTests
{
    static FieldEntity Make(string model, params string[] mixins)
    {
        var flat = new FlatModel { Name = model };
        foreach (var m in mixins) flat.Mixins.Add(m);
        return new FieldEntity { Raw = new XEntity { Id = model, ModelName = model, Name = model }, Flat = flat };
    }

    [Test]
    public void TheSalePostsAndTheInstallRefusalModelsAreKept()
    {
        Assert.That(FieldKeptEntities.Kept(Make("MS2SalePostNIF", "MS2SalePost", "MS2CubeProp", "Mesh")), Is.True, "sale post");
        foreach (var (_, model) in BillboardInstallEnv.RestrictedEntityModels)
            Assert.That(FieldKeptEntities.Kept(Make(model + "Thing", model, "Mesh")), Is.True, model);
        Assert.That(FieldKeptEntities.Kept(Make("MS2TaxiStation")), Is.True, "taxi station by model name");
        Assert.That(FieldKeptEntities.Kept(Make("MS2MapProperties", "MS2Minimap")), Is.True, "minimap");
        Assert.That(FieldKeptEntities.Kept(Make("MS2TriggerMesh", "MS2TriggerMesh", "Mesh")), Is.True, "trigger mark");
        Assert.That(FieldKeptEntities.Kept(Make("MS2InteractMesh", "MS2InteractObject", "Mesh")), Is.True, "interact object");
        Assert.That(FieldKeptEntities.Kept(Make("MS2MapProp", "MS2CubeProp", "Mesh")), Is.False, "a plain prop goes");
    }

    // the three Tria plot towns (2000001 22 sale posts, 2000002 56, 2000064 48 in the restore data)
    [GameData]
    [DataCase("MS2_DATA")]
    [DataCase("MS2_GMS2_DATA")]
    public void ThePlotTownsKeepEverySalePostAndEveryInstallRefusal(string variable)
    {
        var packs = TestData.Packs(DataSets.Dir());
        var flats = new FlatLibrary(packs);
        int posts = 0, maps = 0;
        foreach (var field in new[] { "02000001_tw_tria", "02000002_tw_triatown01", "02000064_tw_triatown02" })
        {
            if (!packs.Exists(XBlock.Archive, $"xblock/{field}.xblock")) continue;
            var map = FieldMap.Load(packs, flats, field);
            maps++;
            var kept = map.Entities.Where(FieldKeptEntities.Kept).ToList();
            int all = map.Entities.Count(e => e.HasMixin("MS2SalePost"));
            posts += all;
            Assert.That(kept.Count(e => e.HasMixin("MS2SalePost")), Is.EqualTo(all), field + " sale posts");
            Assert.That(BillboardInstallEnv.RestrictedPositionsOf(kept),
                Is.EqualTo(BillboardInstallEnv.RestrictedPositionsOf(map.Entities)), field + " install refusals");
        }
        Assert.That(maps, Is.GreaterThan(0));
        Assert.That(posts, Is.GreaterThan(0));
    }
}
