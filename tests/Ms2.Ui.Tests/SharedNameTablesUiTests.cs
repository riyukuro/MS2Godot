using System.Globalization;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The game tables' npc names, titles and map names, their reserved words (the mouse hover, $npc and $map) and the npc table
/// read the npc name, npc title and map name tables once per data set between them, and give the tables' own rows.
/// </summary>
[DataFixture]
public class SharedNameTablesUiTests
{
    [Test]
    [GameData]
    public void GameTablesAndNpcTableShareOneRead()
    {
        using var packs = new PackSet(DataSets.Dir());
        var t = new GameTables(packs, "en");
        var npcs = NpcTable.For(packs, "en");
        int npc = npcs.Rows.First(r => !string.IsNullOrEmpty(r.Name) && !string.IsNullOrEmpty(r.Title)).Id;
        t.NpcName(npc);
        t.NpcTitle(npc);
        t.NpcFunctionName(npc);
        t.MapName(2000001);
        t.ReservedWords.Lookup("npcname", npc);
        t.ReservedWords.NpcDisplayName(npc);
        t.ReservedWords.Lookup("mapname", 2000001);
        var names = new[] { "npcname", "npctitle", "npcfunctionname", "mapname" };
        TestContext.Out.WriteLine($"{DataSets.Var}: reads {string.Join(", ", names.Select(n => $"{n} {GameStrings.Reads(packs, n)}"))}");
        foreach (var n in names) Assert.That(GameStrings.Reads(packs, n), Is.LessThanOrEqualTo(1), n);

        var strings = new GameStrings(packs, "en");
        var npcNames = strings.Table("npcname", "name");
        var titles = strings.Table("npctitle", "name");
        var maps = strings.Table("mapname", "name");
        foreach (var row in npcs.Rows.Take(3000))
        {
            string key = row.Id.ToString(CultureInfo.InvariantCulture);
            Assert.That(t.NpcName(row.Id), Is.EqualTo(npcNames.GetValueOrDefault(key) ?? ""), $"npc {row.Id}");
            Assert.That(t.NpcTitle(row.Id), Is.EqualTo(titles.GetValueOrDefault(key) ?? ""), $"title {row.Id}");
            Assert.That(row.Name, Is.EqualTo(npcNames.GetValueOrDefault(key)), $"row {row.Id}");
        }
        foreach (var k in maps.Keys)
            if (int.TryParse(k, out int id))
                Assert.That(t.MapName(id), Is.EqualTo(maps.GetValueOrDefault(id.ToString("D8", CultureInfo.InvariantCulture))), $"map {id}");
    }
}
