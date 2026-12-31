using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>Which row of stringAdditionalDescription.xml a level of an additional effect reads (CStringTable::FUN_141815160,
/// stringtable.cpp:1216), with the rows packed (<see cref="LevelTexts"/>) and with a string update over them.</summary>
[DataFixture]
public class LevelTextsTests
{
    static SortedDictionary<ushort, Dictionary<string, string>> Rows(params (ushort Level, string Tag, string Text)[] rows)
    {
        var all = new SortedDictionary<ushort, Dictionary<string, string>>();
        foreach (var (level, tag, text) in rows)
        {
            if (!all.TryGetValue(level, out var row)) all[level] = row = new();
            if (tag != null) row[tag] = text;
        }
        return all;
    }

    [Test]
    public void ALevelReadsItsOwnRowElseTheHighestBelowIt()
    {
        var t = new LevelTexts(new()
        {
            [7] = Rows((2, "name", "two"), (2, "tooltipDescription", "tip"), (5, null, null), (9, "name", "nine")),
            [8] = Rows((1, "name", "of eight")),
            [uint.MaxValue] = Rows((ushort.MaxValue, "guideDescription", "last")),
        });
        Assert.Multiple(() =>
        {
            Assert.That(new ushort[] { 0, 1, 2, 4, 5, 8, 9, ushort.MaxValue }.Select(l => t.LevelOf(7, l)), Is.EqualTo(new[] { -1, -1, 2, 2, 5, 5, 9, 9 }));
            Assert.That(t.LevelOf(8, 0), Is.EqualTo(-1), "never the row of the effect before");
            Assert.That(t.LevelOf(6, 9), Is.EqualTo(-1));
            Assert.That(t.LevelOf(uint.MaxValue, ushort.MaxValue), Is.EqualTo(ushort.MaxValue));
            Assert.That((t.Text(7, 2, "name"), t.Text(7, 2, "tooltipDescription")), Is.EqualTo(("two", "tip")));
            Assert.That(t.Text(7, 5, "name"), Is.Null, "a row without texts is the level's row all the same");
            Assert.That(t.Text(7, 2, "guideDescription"), Is.Null);
            Assert.That(t.Text(7, 2, "nothing"), Is.Null);
            Assert.That(t.Text(uint.MaxValue, ushort.MaxValue, "guideDescription"), Is.EqualTo("last"));
        });
    }

    [Test, GameData]
    public void AnUpdatedLevelStandsOverTheFiledOnes()
    {
        // own tables: the shared ones are read by the tests beside these
        var packs = TestData.Packs(DataSets.Dir());
        string lang = new[] { "en", "kr" }.First(l => GameTables.LevelDescFile(packs, l) != null);
        var t = new GameTables(packs, lang);
        const ushort level = 1;
        uint id = GameTables.LevelDescFile(packs, lang)
            .First(e => e.Value.Count == 1 && e.Value.ContainsKey(level) && e.Value[level].TryGetValue("name", out var n) && n.Length > 0 && !n.Contains('$')).Key;
        string filed = t.AdditionalDescription(id, level, "name");
        Assert.That((filed.Length > 0, t.AdditionalDescription(id, 0, "name")), Is.EqualTo((true, "")));
        t.TakeStringUpdate($"<a><additionalDescription><key id=\"{id}\" level=\"500\" name=\"higher\"/></additionalDescription></a>");
        Assert.That((t.AdditionalDescription(id, level, "name"), t.AdditionalDescription(id, 499, "name"), t.AdditionalDescription(id, 600, "name")),
            Is.EqualTo((filed, filed, "higher")));
        t.TakeStringUpdate($"<a><additionalDescription><key id=\"{id}\" level=\"0\" name=\"lower\"/><key id=\"{id}\" level=\"1\" uiDescription=\"only this\"/></additionalDescription></a>");
        Assert.That(t.AdditionalDescription(id, 0, "name"), Is.EqualTo("lower"));
        Assert.That(t.AdditionalDescription(id, level, "name"), Is.Empty, "the updated row replaces the whole filed one");
        Assert.That(t.AdditionalDescription(id, level, "uiDescription"), Is.EqualTo("only this"));
    }
}
