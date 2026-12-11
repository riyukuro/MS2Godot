using Ms2.Ui.Items;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// ItemProperty::Load reads &lt;property blackMarketCategory&gt; as text (itemdatastruct.cpp:1130); <see cref="ItemData.BlackMarketCategory"/>
/// keeps it. The client's one reader is the table exporter (tableexporter.cpp:543), so nothing else here uses the text: the whole-list
/// test only holds that every item with the attribute carries it unchanged.
/// </summary>
[DataFixture]
public class ItemMarketCategoryTests
{
    [Test]
    public void AnItemWithoutTheAttributeHasNoCategory()
        => Assert.That(new ItemData().BlackMarketCategory, Is.EqualTo(""));

    [Test, GameData]
    public void EveryItemKeepsItsBlackMarketCategoryText()
    {
        var packs = TestData.Packs(DataSets.Dir());
        var tables = GameTables.Shared(packs, "en");
        int withCategory = 0, without = 0, checkedItems = 0;
        var bad = new List<string>();
        foreach (var (id, env) in ItemSweep.Environments(packs))
        {
            var d = tables.Items.Get(id);
            if (d == null) { bad.Add($"{id}: no ItemData"); continue; }
            checkedItems++;
            string raw = (string)env.Element("property")?.Attribute("blackMarketCategory");
            if (raw != null) withCategory++; else without++;
            if (d.BlackMarketCategory != (raw ?? "")) bad.Add($"{id}: '{d.BlackMarketCategory}' != '{raw}'");
        }
        TestContext.Out.WriteLine($"items {checkedItems}, with category {withCategory}, without {without}");
        Assert.That(bad, Is.Empty, string.Join("\n", bad.Take(10)));
        Assert.That(withCategory, Is.GreaterThan(1000), "the data set has items with a category");
    }
}
