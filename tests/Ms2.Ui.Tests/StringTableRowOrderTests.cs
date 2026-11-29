using Ms2.Formats.Pack;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The client's string table loader SetAts every row it keeps, in file order, so the last available row of an id wins, and
/// it skips a row with no text (customValue loader FUN_141814310, stringtable.cpp:1076-1106: IsElementAvailable at 1096,
/// IsEmpty at 1102, SetAt at 1105). The race name loader (LoadRaceNames @0x141813f10) has no empty check. A table read
/// here keeps that order inside a language and then falls back to the next language only for ids the first one lacks.
/// </summary>
public class StringTableRowOrderTests
{
    static bool Available(PackSet packs, System.Xml.XmlReader r) =>
        FeatureElements.IsAvailable(packs, r.GetAttribute("locale") ?? "", r.GetAttribute("feature") ?? "");

    /// <summary>Per language, the rows of one table the client keeps (available, with a text), in file order: the table file, then its parts.</summary>
    static List<List<(string Id, string Text)>> KeptRows(PackSet packs, GameStrings strings, string name, string attr, bool skipEmpty)
    {
        var result = new List<List<(string, string)>>();
        foreach (var lang in strings.Languages)
        {
            var files = new List<string>();
            if (packs.Exists("Xml", $"string/{lang}/{name}.xml")) files.Add($"string/{lang}/{name}.xml");
            files.AddRange(strings.Parts(lang, name));
            var rows = new List<(string, string)>();
            foreach (var f in files)
                foreach (var r in Ms2.Formats.Text.XmlRows.Elements(packs.Read("Xml", f), "key"))
                {
                    if (r.GetAttribute("id") is not { } id || !Available(packs, r)) continue;
                    var text = r.GetAttribute(attr);
                    if (skipEmpty && string.IsNullOrEmpty(text)) continue;
                    rows.Add((id, text));
                }
            result.Add(rows);
        }
        return result;
    }

    /// <summary>What the table gives an id: the first language with a text for it, its last row (a marker only when no language has a real text).</summary>
    static string Expected(List<List<(string Id, string Text)>> perLanguage, string id)
    {
        string marker = null;
        foreach (var rows in perLanguage)
        {
            var own = rows.Where(r => r.Id == id).Select(r => r.Text).ToList();
            if (own.Count == 0) continue;
            var real = own.LastOrDefault(t => !GameStrings.IsUntranslated(t));
            if (real != null) return real;
            marker ??= own[^1];
        }
        return marker;
    }

    /// <summary>
    /// Whole list: every table of table/string.xml. Each id has the text of the last available row of the first language that
    /// has one. Counts the ids with two available rows of different text (the ones the old first-row rule got wrong).
    /// </summary>
    [TestCase("MS2_GMS2_DATA")]
    [TestCase("MS2_DATA")]
    public void EveryClientStringTableKeepsTheLastAvailableRow(string variable)
    {
        string data = variable == "MS2_DATA" ? RcGap.KmsData() : RcGap.Data(variable);
        using var packs = new PackSet(data);
        var strings = new GameStrings(packs, "en");
        var path = TablePath.Resolve(packs, "string.xml");
        Assert.That(path, Is.Not.Null);
        var tables = Ms2.Formats.Text.XmlRows.Elements(packs.Read("Xml", path), "key")
            .Where(k => k.GetAttribute("name") != null && Available(packs, k))
            .Select(k => k.GetAttribute("name").ToLowerInvariant()).Distinct().ToList();
        int checkedTables = 0, ids = 0, duplicated = 0, filled = 0, dropped = 0;
        var dupExamples = new List<string>();
        foreach (var name in tables)
        {
            string attr = null;
            foreach (var lang in strings.Languages)
            {
                if (!packs.Exists("Xml", $"string/{lang}/{name}.xml")) continue;
                attr = GameStrings.Parse(packs.Read("Xml", $"string/{lang}/{name}.xml")).Descendants("key")
                    .SelectMany(r => r.Attributes().Select(a => a.Name.LocalName)).FirstOrDefault(a => a is not ("id" or "locale" or "feature" or "class"));
                if (attr != null) break;
            }
            if (attr == null) continue;
            bool skipEmpty = name != "racename";
            var perLanguage = KeptRows(packs, strings, name, attr, skipEmpty);
            var table = strings.Table(name, attr);
            var allIds = perLanguage.SelectMany(l => l.Select(r => r.Id)).Distinct().ToList();
            if (allIds.Count == 0) continue;
            foreach (var id in allIds)
            {
                Assert.That(table.TryGetValue(id, out var got), Is.True, $"{name} {id}");
                Assert.That(got, Is.EqualTo(Expected(perLanguage, id)), $"{name} {id}");
            }
            foreach (var rows in perLanguage)
                foreach (var g in rows.GroupBy(r => r.Id).Where(g => g.Select(r => r.Text).Distinct().Count() > 1))
                {
                    duplicated++;
                    dupExamples.Add($"{name} {g.Key}");
                }
            if (skipEmpty)
            {
                // ids a row with no text used to hide: filled from another language, or with no text at all (no entry)
                var withEmpty = KeptRows(packs, strings, name, attr, false);
                foreach (var id in allIds)
                {
                    bool emptyFirst = withEmpty.Any(l => l.Any(r => r.Id == id) && l.Where(r => r.Id == id).All(r => string.IsNullOrEmpty(r.Text)));
                    if (emptyFirst) filled++;
                }
                // an id whose every available row has no text gets no entry (a lookup gives "", stringtable.cpp:711)
                var kept = allIds.ToHashSet();
                foreach (var id in withEmpty.SelectMany(l => l.Select(r => r.Id)).Distinct().Where(id => !kept.Contains(id)))
                {
                    Assert.That(table.ContainsKey(id), Is.False, $"{name} {id} has only rows with no text");
                    dropped++;
                }
            }
            ids += allIds.Count;
            checkedTables++;
        }
        TestContext.Out.WriteLine($"{variable}: {checkedTables} tables, {ids} ids, {duplicated} ids with two available rows of different text ({string.Join(", ", dupExamples)}), {filled} ids with an empty row in a language that now take another language's text, {dropped} with no text left");
        Assert.That(checkedTables, Is.GreaterThan(20));
        if (variable == "MS2_GMS2_DATA") Assert.That(duplicated, Is.GreaterThan(0), "the GMS2 data has ids with two available rows");
    }

    /// <summary>The ids the issue names, by literal text (the GMS2 data's second row).</summary>
    [Test]
    public void TheGms2DuplicateRowsGiveTheLaterText()
    {
        using var packs = new PackSet(RcGap.Data("MS2_GMS2_DATA"));
        var strings = new GameStrings(packs, "en");
        Assert.That(strings.Table("stringfieldenterance", "name")["23006003"], Is.EqualTo("Hard Shadow Altar"));
        Assert.That(strings.Table("npcfunctionname", "name")["11003405"], Is.EqualTo("Lucky Pig Coin Shop"));
    }

    /// <summary>A row with no text does not hide the next language's text: no entry of a client table is empty (race names excepted).</summary>
    [TestCase("MS2_GMS2_DATA")]
    [TestCase("MS2_DATA")]
    public void NoClientTableEntryIsEmpty(string variable)
    {
        string data = variable == "MS2_DATA" ? RcGap.KmsData() : RcGap.Data(variable);
        using var packs = new PackSet(data);
        var strings = new GameStrings(packs, "en");
        foreach (var name in new[] { "mapname", "npcname", "itemname", "skillname", "npcfunctionname", "stringfieldenterance" })
            if (packs.Exists("Xml", $"string/en/{name}.xml") || packs.Exists("Xml", $"string/kr/{name}.xml"))
                Assert.That(strings.Table(name, "name").Where(kv => string.IsNullOrEmpty(kv.Value)).Select(kv => kv.Key), Is.Empty, name);
    }
}
