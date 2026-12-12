using System.Linq;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The house marks are made from the field's kept map on entry (HudScene's UIHouseMark, AddHouseMark per MS2SalePost,
/// cubemapinformationservice_3.cpp:4027-4032): every sale post of the housing maps outlives the build's trim
/// (<see cref="FieldKeptEntities"/>), with its group.
/// </summary>
[DataFixture]
public class SalePostKeptTests
{
    [GameData]
    [DataCase("MS2_DATA")]
    [DataCase("MS2_GMS2_DATA")]
    public void EverySalePostIsKeptAfterTheBuild(string env)
    {
        var packs = TestData.Packs(DataSets.Dir());
        var flats = new FlatLibrary(packs);
        foreach (var name in new[] { "02000001_tw_tria", "02000064_tw_triatown02", "02000051_tw_perion", "02000062_tw_lith", "02000008_bf" })
        {
            var map = FieldMap.Load(packs, flats, name);
            var posts = map.Entities.Where(e => e.HasMixin("MS2SalePost")).Select(e => (e.Name, e.Get("CubeSalableGroup"))).ToList();
            var kept = map.Entities.Where(FieldKeptEntities.Kept).Where(e => e.HasMixin("MS2SalePost"))
                .Select(e => (e.Name, e.Get("CubeSalableGroup"))).ToList();
            Assert.That(posts, Is.Not.Empty, name);
            Assert.That(kept, Is.EqualTo(posts), name);
        }
    }
}
