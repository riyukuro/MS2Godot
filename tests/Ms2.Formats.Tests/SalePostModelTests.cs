using System.Linq;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>
/// The sale post's model by the plot's state: FUN_1410cf160 (cubemapinformationservice_3.cpp:4026-4032) keeps each MS2SalePost
/// (0xf01a7608) by its group (FUN_1410bbf20, ff8), and LoadCubes mode 1 (OnLoadCubes, scenestategame.cpp:10902-10911) runs
/// FUN_1410bbc00 for each plot it names, whose FUN_1410bbcd0 (@0x1410bbcd0, :3160-3184) sets the post's NifAsset (0x770e5fc6)
/// to its ForSaleAsset (0x2472f50d, state 2, also the default with no sale state), SoldOutAsset (0x811e9044, state 1) or
/// WaitingAsset (0x46fed193, state 4), and to an empty asset for any other state. On the housing maps the posts have no
/// model of their own and all three are empty, so no state draws a post, as ours draws none for a post with no NifAsset.
/// </summary>
[DataFixture]
public class SalePostModelTests
{
    [GameData]
    [DataCase("MS2_DATA")]
    [DataCase("MS2_GMS2_DATA")]
    public void NoStateOfAHousingSalePostDrawsAModel(string env)
    {
        using var packs = new PackSet(DataSets.Dir());
        var flats = new FlatLibrary(packs);
        foreach (var name in new[] { "02000001_tw_tria", "02000064_tw_triatown02", "02000051_tw_perion", "02000062_tw_lith", "02000008_bf" })
        {
            var map = FieldMap.Load(packs, flats, name);
            var posts = map.Entities.Where(e => e.HasMixin("MS2SalePost")).ToList();
            TestContext.Out.WriteLine($"{env} {name}: {posts.Count} sale posts, models {string.Join(", ", posts.Select(e => e.ModelName).Distinct())}");
            Assert.That(posts, Is.Not.Empty, name);
            foreach (var e in posts)
                foreach (var key in new[] { "ForSaleAsset", "SoldOutAsset", "WaitingAsset", "NifAsset" })
                    Assert.That(e.Get(key) ?? "", Is.Empty, $"{name} {e.Name} {key}");
        }
    }
}
