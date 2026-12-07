using Ms2.Formats.Pack;
using Ms2.Ui.Items;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The create request's colour id (CItemExtraData::SetFromColor, itemextradata.cpp:120, writes ItemColorEx.m_nColor = colorSN) against
/// the palette row index the character creation sends: counts, per palette of the data, the rows whose colorSN is not their index.
/// </summary>
[DataFixture]
public class ColorPaletteSerialNumberTests
{
    [Test, GameData]
    public void CountRowsWhoseSerialNumberDiffersFromTheirIndex()
    {
        var packs = TestData.Packs(DataSets.Dir());
        var table = new ColorPaletteTable(packs);
        var palettes = packs.Exists("Xml", "table/na/colorpalette_achieve.xml") ? "table/na/colorpalette_achieve.xml" : "table/colorpalette.xml";
        var ids = Ms2.Formats.Text.PackXml.Parse(packs.Read("Xml", palettes)).Root.Elements("colorPalette")
            .Select(p => int.Parse((string)p.Attribute("id"))).Distinct().ToList();
        int differ = 0, rows = 0, noSn = 0, openDiffer = 0;
        var worst = new List<string>();
        foreach (int id in ids)
        {
            var r = table.Rows(id);
            int d = 0;
            for (int i = 0; i < r.Count; i++)
            {
                rows++;
                if (r[i].ColorSN == -1) noSn++;
                if (r[i].ColorSN != i) { d++; differ++; if (r[i].AchieveId == 0) openDiffer++; }
            }
            if (d > 0 && worst.Count < 12) worst.Add($"{id}: {d} of {r.Count}, first {string.Join(",", r.Select((c, i) => (c, i)).Where(t => t.c.ColorSN != t.i).Take(4).Select(t => $"row{t.i}=sn{t.c.ColorSN}"))}");
        }
        foreach (var f in new[] { "table/colorpalette.xml", "table/na/colorpalette_achieve.xml" })
            if (packs.Exists("Xml", f))
            {
                var pals = Ms2.Formats.Text.PackXml.Parse(packs.Read("Xml", f)).Root.Elements("colorPalette");
                TestContext.WriteLine($"  {f}: " + string.Join(" ", pals.Select(p => $"{(string)p.Attribute("id")}={p.Elements("color").Count()}")));
            }
        TestContext.WriteLine($"{DataSets.Var}: {ids.Count} palettes, {rows} rows, {differ} with colorSN != index, {noSn} without colorSN, {openDiffer} of those not locked by a trophy");
        foreach (var w in worst) TestContext.WriteLine("  palette " + w);
        Assert.That(rows, Is.GreaterThan(0));
        // the create dialog sends the row's index (a base row: ApplyColor(nColor, 0) offers no trophy colour); that is the colorSN
        // everywhere a colour is selectable without a trophy, so the request needs no separate serial number
        Assert.That(openDiffer, Is.Zero, "a freely selectable colour whose colorSN is not its row index");
    }
}
