using System.Diagnostics;
using System.Globalization;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>
/// The npc name, npc title and map name tables (string tables 2, 19 and 3) are read once per data set: the npc table's row
/// names, the reserved words of every surface that makes its own (the guide, the loading tips) and the minimap all get the
/// same rows (<see cref="GameStrings.Shared"/>), and the rows are the ones <see cref="GameStrings.Table"/> reads.
/// </summary>
[DataFixture]
public class SharedNameTablesTests
{
    static readonly string[] Names = { "npcname", "npctitle", "mapname" };

    [Test]
    [GameData]
    public void EveryReaderSharesOneRead()
    {
        using var packs = new PackSet(DataSets.Dir());
        var npcs = new NpcTable(packs, "en");
        var words = new ReservedWords(new GameStrings(packs, "en"), null);
        var icons = new MinimapIcons(packs, npcs, new GameStrings(packs, "en"), new Dictionary<int, List<int>>(), new HashSet<int>());
        var other = new ReservedWords(new GameStrings(packs, "en"), null);   // a surface's own words (the guide, the loading tips)
        int npc = npcs.Rows.First(r => !string.IsNullOrEmpty(r.Name)).Id;
        foreach (var w in new[] { words, other })
        {
            w.Lookup("npcname", npc);
            w.NpcDisplayName(npc);
            w.Lookup("mapname", 2000001);
        }
        icons.MapName(2000001);
        var reads = Names.Select(n => $"{n} {GameStrings.Reads(packs, n)}").ToList();
        TestContext.Out.WriteLine($"{DataSets.Var}: reads {string.Join(", ", reads)}");
        foreach (var n in Names) Assert.That(GameStrings.Reads(packs, n), Is.EqualTo(1), n);
    }

    [Test]
    [GameData]
    public void SharedRowsAreTheTableRows()
    {
        using var packs = new PackSet(DataSets.Dir());
        var strings = new GameStrings(packs, "en");
        foreach (var n in Names)
        {
            strings.Table(n, "name");   // warm: the archive index
            long b0 = GC.GetAllocatedBytesForCurrentThread();
            var sw = Stopwatch.StartNew();
            var table = strings.Table(n, "name");
            double ms = sw.Elapsed.TotalMilliseconds;
            long bytes = GC.GetAllocatedBytesForCurrentThread() - b0;
            TestContext.Out.WriteLine($"{DataSets.Var}: {n} {table.Count} rows, one read {bytes / 1048576.0:F2} MB {ms:F1} ms");
            var shared = strings.Shared(n);
            Assert.That(shared, Is.EquivalentTo(table), n);
            Assert.That(new GameStrings(packs, "en").Shared(n), Is.SameAs(shared), n + ": one rows object per data set");
            // the int view ReservedWords.Lookup built from the table itself before
            var ids = new Dictionary<int, string>();
            foreach (var (k, v) in table)
                if (int.TryParse(k, out int id) && !ids.ContainsKey(id)) ids[id] = v ?? "";
            Assert.That(strings.SharedIds(n), Is.EquivalentTo(ids), n);
            var words = new ReservedWords(new GameStrings(packs, "en"), null);
            foreach (var id in ids.Keys.Take(500)) Assert.That(words.Lookup(n, id), Is.EqualTo(ids[id]), $"{n} {id}");
        }
        var npcs = new NpcTable(packs, "en");
        var names = strings.Table("npcname", "name");
        var icons = new MinimapIcons(packs, npcs, new GameStrings(packs, "en"), new Dictionary<int, List<int>>(), new HashSet<int>());
        var maps = strings.Table("mapname", "name");
        int checkedMaps = 0;
        foreach (var k in maps.Keys)
            if (int.TryParse(k, out int id))
            {
                string want = maps.TryGetValue(id.ToString(CultureInfo.InvariantCulture), out var s) || maps.TryGetValue(id.ToString("D8", CultureInfo.InvariantCulture), out s) ? s : null;
                Assert.That(icons.MapName(id), Is.EqualTo(want), $"map {id}");
                checkedMaps++;
            }
        foreach (var row in npcs.Rows)
            Assert.That(row.Name, Is.EqualTo(names.GetValueOrDefault(row.Id.ToString(CultureInfo.InvariantCulture))), $"npc {row.Id}");
        Assert.That(checkedMaps, Is.GreaterThan(0));
    }
}
