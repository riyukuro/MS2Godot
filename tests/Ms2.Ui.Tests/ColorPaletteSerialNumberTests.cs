using Ms2.Formats.Pack;
using Ms2.Ui.Items;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The create request's colour id (CItemExtraData::SetFromColor, itemextradata.cpp:120, writes ItemColorEx.m_nColor = colorSN) against
/// the palette row index the character creation picks: counts, per palette of the data, the rows whose colorSN is not their index
/// (the GMS2 hair palette 100000000 has 140 of them, which the picker lists all of: buildColors, uicameraeditdialog.cpp:2001-2020,
/// has no lock test), and checks the colour the picker's row gives the request carries the colorSN.
/// </summary>
[DataFixture]
public class ColorPaletteSerialNumberTests
{
    [Test, GameData]
    public void CountRowsWhoseSerialNumberDiffersFromTheirIndex()
    {
        var packs = TestData.Packs(DataSets.Dir());
        var table = new ColorPaletteTable(packs);
        var ids = table.Ids.OrderBy(i => i).ToList();
        int differ = 0, rows = 0, noSn = 0;
        var worst = new List<string>();
        foreach (int id in ids)
        {
            var r = table.Rows(id);
            int d = 0;
            for (int i = 0; i < r.Count; i++)
            {
                rows++;
                if (r[i].ColorSN == -1) noSn++;
                if (r[i].ColorSN != i) { d++; differ++; }
            }
            if (d > 0 && worst.Count < 12) worst.Add($"{id}: {d} of {r.Count}, first {string.Join(",", r.Select((c, i) => (c, i)).Where(t => t.c.ColorSN != t.i).Take(4).Select(t => $"row{t.i}=sn{t.c.ColorSN}"))}");
        }
        foreach (var f in new[] { "table/colorpalette.xml", "table/na/colorpalette_achieve.xml" })
            if (packs.Exists("Xml", f))
            {
                var pals = Ms2.Formats.Text.PackXml.Parse(packs.Read("Xml", f)).Root.Elements("colorPalette");
                TestContext.WriteLine($"  {f}: " + string.Join(" ", pals.Select(p => $"{(string)p.Attribute("id")}={p.Elements("color").Count()}")));
            }
        TestContext.WriteLine($"{DataSets.Var}: {ids.Count} palettes, {rows} rows, {differ} with colorSN != index, {noSn} without colorSN");
        foreach (var w in worst) TestContext.WriteLine("  palette " + w);
        Assert.That(rows, Is.GreaterThan(0));
        // the create request sends the picked row's colorSN, not its index: the colour a row gives is its colorSN (ColorPalettes.Equip)
        var look = new Ms2Godot.Look.ColorPalettes(packs);
        foreach (int id in ids)
            for (int i = 0; i < table.Rows(id).Count; i++)
            {
                var c = table.Rows(id)[i];
                Assert.That(look.Equip(id, i)?.Index, Is.EqualTo(c.ColorSN != -1 ? c.ColorSN : i), $"palette {id} row {i}");
            }
    }
}
