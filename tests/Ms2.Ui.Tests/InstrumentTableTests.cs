using System.Xml.Linq;
using Ms2.Formats.Pack;
using Ms2.Ui.Items;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The instrument, instrument category and music score tables load on the restored data (MS2_DATA) and the GMS2 data (MS2_GMS2_DATA).</summary>
[DataFixture]
public class InstrumentTableTests
{
    static readonly PerDataSet<InstrumentTable> tableBySet = new();

    static InstrumentTable Table()
    {
        if (tableBySet.Value == null) tableBySet.Value = InstrumentTable.Load(TestData.Packs(DataSets.Dir()));
        return tableBySet.Value;
    }

    [Test, GameData]
    public void Rows_load()
    {
        var t = Table();
        Assert.That(t.InstrumentCount, Is.GreaterThan(0), "instruments");
        Assert.That(t.CategoryCount, Is.GreaterThan(0), "categories");
    }

    [Test, GameData]
    public void Every_instrument_has_a_category_with_a_program()
    {
        var t = Table();
        int missing = 0;
        for (int id = 1; id < 400; id++)
            if (t.FindInstrument(id) is { } i && t.FindCategory(i.Category) == null) missing++;
        Assert.That(missing, Is.Zero);
    }

    /// <summary>CInstrumentCategoryData m_strDefaultOctave is a CString (unit_14072bdc0_instrumenttable.cpp:106): the data's text is kept
    /// as written; an int parse of it gave 0 for every category.</summary>
    [Test, GameData]
    public void The_default_octave_is_the_category_text()
    {
        var t = Table();
        var texts = new List<string>();
        for (int id = 0; id < 1000; id++)
            if (t.FindCategory(id) is { } c && c.DefaultOctave.Length > 0) texts.Add(c.DefaultOctave);
        TestContext.Out.WriteLine(string.Join(",", texts.Distinct()));
        Assert.That(texts, Is.Not.Empty);
        Assert.That(texts.Any(x => !int.TryParse(x, out _)), Is.True, "the data holds note-name text, not a number");
    }

    /// <summary>
    /// Every score item carries its music score row (CItemDataTable::LoadMusicScore @0x14055ad50, itemdatatable.cpp:1186; ItemMusicScore::LoadElement,
    /// itemdatastruct.cpp:1883): table/musicscore.xml where the data has it (KMS keeps the rows only there), else the item file's own &lt;MusicScore&gt;.
    /// Before the table was read, a KMS blank score had noteLengthMax 0 and the write dialog took no melody.
    /// </summary>
    [Test, GameData]
    public void Every_score_item_carries_its_music_score_row()
    {
        var packs = TestData.Packs(DataSets.Dir());
        var rows = new List<XElement>();
        if (TablePath.Resolve(packs, "musicscore.xml") is { } table)
            rows.AddRange(Ms2.Formats.Text.PackXml.Read(packs, "Xml", table).Root!.Elements("MusicScore"));
        else
            foreach (var entry in packs.List("Xml"))
                if (entry.StartsWith("item/3/50/") || entry.StartsWith("item/3/51/"))
                    foreach (var ms in Ms2.Formats.Text.PackXml.Read(packs, "Xml", entry).Descendants("MusicScore").Take(1))
                    {
                        var row = new XElement(ms);
                        row.SetAttributeValue("id", Path.GetFileNameWithoutExtension(entry));
                        rows.Add(row);
                    }
        Assert.That(rows, Is.Not.Empty, "score rows");
        var items = new ItemDataTable(packs);
        int custom = 0, bad = 0;
        foreach (var r in rows)
        {
            int id = int.Parse((string)r.Attribute("id")!);
            if (items.Get(id) is not { } d) continue;
            int Attr(string n) => int.TryParse((string?)r.Attribute(n), out int v) ? v : 0;
            bool isCustom = ((string?)r.Attribute("isCustomNote"))?.ToLowerInvariant() is "true" or "1";
            if (isCustom) custom++;
            if (d.MusicNoteLengthMax != Attr("noteLengthMax") || d.MusicPlayTime != Attr("playTime") || d.CustomNote != isCustom
                || d.MusicRecommendCategory != Attr("recommendCategoryId") || d.MusicFileName != ((string?)r.Attribute("fileName") ?? ""))
                if (bad++ < 5) TestContext.Out.WriteLine($"{id}: noteLengthMax {d.MusicNoteLengthMax} playTime {d.MusicPlayTime} custom {d.CustomNote}");
        }
        Assert.That(bad, Is.Zero, "score items whose row was not applied");
        Assert.That(custom, Is.GreaterThan(0), "blank scores");
        Assert.That(items.Get(35100001)?.MusicNoteLengthMax, Is.EqualTo(3000), "a blank score takes 3000 notes");
    }

    [Test]
    public void Percussion_is_a_percussion_id_above_zero()
    {
        var t = InstrumentTable.Of(new[] { new InstrumentTable.Instrument(1, 2, 0, 3) }, new[] { new InstrumentTable.Category(2, 40, 5, "o4") });
        Assert.That(t.CategoryOfInstrument(1)!.Value.IsPercussion, Is.True);
        Assert.That(t.CategoryOfInstrument(2), Is.Null);
    }
}
