using Ms2.Formats.Pack;
using Ms2.Ui.Shop;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// G21: shop category in table/na/ (D27). GMS2 keeps meratmarketcategory.xml only under table/na/; GetXmlPath finds it
/// through the locale folder. The ordinary shopcategory.xml tree is unchanged (KMS category 1 has one tab, name 1003).
/// </summary>
[DataFixture]
public class RcG21ShopCategoryTests
{
    [Test]
    [GameData]
    public void TheOrdinaryShopTreeIsUnchanged()
    {
        using var packs = new PackSet(DataSets.Dir());
        var tabs = new ShopCategoryTable(packs).GetTabs(1);
        Assert.That(tabs, Is.Not.Null, "table/shopcategory.xml category 1");
        Assert.That(tabs.Select(t => t.NameId), Is.EqualTo(new[] { 1003 }));
    }

    [Test]
    [GameData("gms2")]
    public void TheGms2MeratMarketTreeLoads()
    {
        using var packs = new PackSet(DataSets.Dir());
        var tabs = new ShopCategoryTable(packs).GetTabs(100000);
        Assert.That(tabs, Is.Not.Null, "gms table/na/meratmarketcategory.xml category 100000");
        // the base category 100000 has 9 tabs (10, 11, 40000, ...); the MeratMarketNewBM environment's category 100000
        // replaces it (Load :214-232 runs LoadCategories on the selected environment, m_tabs.SetAt :255)
        Assert.That(tabs.Select(t => t.Id), Is.EqualTo(new[] { 40300, 40600 }));
    }
}
