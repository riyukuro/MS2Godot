using Ms2.Formats.Pack;
using Ms2.Ui.Items;
using Ms2.Ui.Shop;
using Ms2.Ui.Skills;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The first open of the shop, market, character and skill windows parses no table: the field's loading step has read them on a
/// worker (GameTables.ReadWindowTables). A parse of the smallest of these files allocates far more than the limit here.
/// </summary>
[DataFixture]
public class WindowTablesReadAheadTests
{
    const long Limit = 16 * 1024;

    static (string Name, Action Read)[] Reads(PackSet packs, GameTables t) => new (string, Action)[]
    {
        ("ShopCategoryTable", () => ShopCategoryTable.Of(packs)),
        ("ShopTitle", () => t.ShopTitle(1)),
        ("CategoryName", () => t.CategoryName(1)),
        ("TextColor", () => t.Items.TextColor(1)),
        ("TagItemId", () => t.Items.TagItemId("Meso")),
        ("BlackMarket", () => _ = t.BlackMarket),
        ("BlackMarketSearchable", () => _ = t.BlackMarketSearchable),
        ("ColorPalettes", () => _ = t.ColorPalettes),
        ("NpcTitle", () => t.NpcTitle(1)),
        ("NametagSymbolTitle", () => t.NametagSymbolTitle(1)),
        ("AutoDistributeTable", () => AutoDistributeTable.Load(packs)),
        ("DungeonMissions", () => _ = t.DungeonMissions),
        ("DungeonCategories", () => _ = t.DungeonCategories),
        ("NumberLanguageFor", () => t.NumberLanguageFor(0)),
    };

    /// <summary>The rewards of one boss or one room: neither the other file nor the items of the other rows are made for it.</summary>
    [Test]
    [GameData]
    public void OnePreviewIsReadWithoutTheOthers()
    {
        var packs = new PackSet(DataSets.Dir());
        var all = new RewardPreviewTable(packs);
        foreach (var (what, ids, get) in new (string, IEnumerable<int>, Func<RewardPreviewTable, int, object>)[]
                 { ("boss", all.BossIds, static (t, id) => t.GetBoss(id)), ("room", all.DungeonIds, static (t, id) => t.GetDungeon(id)) })
        {
            if (!ids.Any()) continue;    // the global data has no bosses
            int id = ids.First();
            var one = new RewardPreviewTable(packs);
            // alloc-window: a table's first read happens only once; the limit is 2 MiB
            long at = GC.GetAllocatedBytesForCurrentThread();
            Assert.That(get(one, id), Is.Not.Null);
            long took = GC.GetAllocatedBytesForCurrentThread() - at;
            TestContext.Out.WriteLine($"{what}: {took / 1024} KB");
            Assert.That(took, Is.LessThan(2 * 1024 * 1024), what);
            Assert.That(get(one, id), Is.SameAs(get(one, id)), "made once");
        }
    }

    [Test]
    [GameData]
    public void AWindowsFirstOpen_ParsesNoTable()
    {
        var packs = new PackSet(DataSets.Dir());
        var tables = new GameTables(packs, "en");
        var failed = new List<string>();
        var worker = new Thread(() => tables.ReadWindowTables((what, read) =>
        {
            try { read(); }
            catch (Exception e) { failed.Add($"{what}: {e.Message}"); }
        }));
        worker.Start();
        worker.Join();
        Assert.That(failed, Is.Empty);
        Assert.Multiple(() =>
        {
            foreach (var (name, read) in Reads(packs, tables))
            {
                long at = GC.GetAllocatedBytesForCurrentThread();
                read();
                Assert.That(GC.GetAllocatedBytesForCurrentThread() - at, Is.LessThan(Limit), name);
            }
        });
    }
}
