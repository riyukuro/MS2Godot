using System.Xml.Linq;
using Ms2.Formats.Cache;
using Ms2.Formats.Pack;
using Ms2.Formats.Text;
using Ms2.Formats.World;
using Ms2.Ui.Items;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The tables the first item tooltip reads, read the new way, are the ones the XML parse gave (GitHub issue #12): the item
/// descriptions from their cache file and from the streamed parse, every row and tag; the GMS2 item models read one preset
/// file at a time, every preset.
/// </summary>
[NonParallelizable]   // sets process-wide hooks the product reads
[DataFixture]
public class ItemTooltipTablesTests
{
    static string[] LanguagesOf(PackSet packs) => GameStrings.WithOwnFolder(packs, new[] { "en", "kr" });   // GameStrings.Languages of "en"

    // the parse GameTables.ItemDescription did before the table (XDocument per language file)
    static Dictionary<int, Dictionary<string, string>> OldItemDescriptions(PackSet packs)
    {
        var built = new Dictionary<int, Dictionary<string, string>>();
        foreach (var lang in LanguagesOf(packs))
        {
            string entry = $"string/{lang}/koritemdescription.xml";
            if (!packs.Exists("Xml", entry)) continue;
            var file = new Dictionary<int, Dictionary<string, string>>();
            foreach (var e in GameStrings.Parse(packs.Read("Xml", entry)).Root.Elements("key"))
            {
                if (!FeatureElements.IsAvailable(packs, e)) continue;
                var desc = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (var t in ItemDescriptionTable.Tags)
                    if ((string)e.Attribute(t) is { Length: > 0 } v) desc[t] = v.Replace("\\n", "\n");
                file[ReservedWords.Atoi((string)e.Attribute("id") ?? "")] = desc;
            }
            foreach (var (k, v) in file) built.TryAdd(k, v);
        }
        return built;
    }

    [Test]
    [GameData]
    public void ItemDescriptionsAreTheXmlParse()
    {
        var packs = new PackSet(DataSets.Dir());
        var old = OldItemDescriptions(packs);
        var table = ItemDescriptionTable.Parse(packs, LanguagesOf(packs));
        Assert.That(old, Is.Not.Empty);
        Assert.That(table.Count, Is.EqualTo(old.Count));
        Assert.That(table.Ids, Is.EquivalentTo(old.Keys));
        foreach (var (id, desc) in old)
            for (int t = 0; t < ItemDescriptionTable.Tags.Length; t++)
                Assert.That(table.Text(id, t), Is.EqualTo(desc.GetValueOrDefault(ItemDescriptionTable.Tags[t])), $"item {id} {ItemDescriptionTable.Tags[t]}");
        Assert.That(table.Text(-12345, 0), Is.Null);
        var (held, texts) = table.Size;
        TestContext.Out.WriteLine($"item descriptions: {texts / 1e6:0.0} MB of texts held in {held / 1e6:0.0} MB");
        Assert.That(held, Is.LessThan(texts * 0.6), "packed");

        // GameTables' lookup: the old result (object words replaced), "" without a row or tag
        var tables = new GameTables(packs, "en");
        foreach (var (id, desc) in old)
            foreach (var tag in ItemDescriptionTable.Tags)
            {
                string want = desc.TryGetValue(tag, out var s) ? (s.Contains('$') ? tables.ReservedWords.ReplaceObjectWords(s) : s) : "";
                Assert.That(tables.ItemDescription(id, tag), Is.EqualTo(want), $"item {id} {tag}");
            }
        Assert.That(tables.ItemDescription(old.Keys.First(), "nosuchtag"), Is.EqualTo(""));
    }

    // the records hold lists, which compare by reference
    static string Show(ItemModelTable.Asset a) =>
        (a with { MaleDummies = [], FemaleDummies = [] }) + "|" + string.Join(";", a.MaleDummies ?? []) + "|" + string.Join(";", a.FemaleDummies ?? []);

    static string Show(ItemModelTable.Model m) => m == null ? "null"
        : (m with { DefaultColors = [], SlotTypes = [], ColorDelays = [] }) + "|" + string.Join(",", m.DefaultColors ?? []) + "|" + string.Join(",", m.SlotTypes ?? []) + "|" + string.Join(",", m.ColorDelays ?? []);

    /// <summary>The row without its comments, and with &lt;a&gt;&lt;/a&gt; as &lt;a/&gt;: DeepEquals tells them apart, no reader does.</summary>
    static XElement Plain(XElement e) => e == null ? null
        : new(e.Name, e.Attributes(), e.Nodes().Where(n => n is not XComment).Select(n => n is XElement child ? Plain(child) : n));

    /// <summary>Every model row of the data, read by its id alone, against the XML reader's tree of its file.</summary>
    [Test]
    [GameData]
    public void AModelsRowIsItsFilesRow()
    {
        var packs = new PackSet(DataSets.Dir());
        var rows = new Dictionary<int, XElement>();
        foreach (var name in packs.List("Xml"))
            if (name.StartsWith("itemmodel/", StringComparison.Ordinal))
                foreach (var e in PackXml.Parse(packs.Read("Xml", name)).Root.Elements("ItemModel")) rows[(int)e.Attribute("id")] = e;   // LoadModelFile: the later row
            else if (name.StartsWith("itempreset/", StringComparison.Ordinal))
            {
                // a preset in two folders (GMS2: 12200212 and 12200213 under 1/17 and 1/22) is the same file twice, so either is the row
                if (!int.TryParse(Path.GetFileNameWithoutExtension(name), out int id)) continue;     // empty.xml
                var row = new XElement("ItemModel", new XAttribute("id", id.ToString()), PackXml.Parse(packs.Read("Xml", name)).Root.Elements());
                if (rows.TryGetValue(id, out var other)) Assert.That(XNode.DeepEquals(row, other), Is.True, $"preset {id}'s files");
                rows[id] = row;
            }
        Assert.That(rows.Count, Is.GreaterThan(5000));

        var files = ItemFiles.Of(packs);
        var table = new ItemModelTable(packs);
        var bad = new List<string>();
        foreach (var (id, row) in rows)
        {
            if (!XNode.DeepEquals(Plain(row), Plain(files.Model(id)))) bad.Add($"{id} row");
            var assets = ItemModelTable.ParseAssets(row);
            if (!table.GetAssets(id).Select(Show).SequenceEqual(assets.Select(Show))) bad.Add($"{id} assets");
            if (Show(table.Get(id)) != Show(ItemModelTable.ModelOf(row))) bad.Add($"{id} model");
        }
        Assert.That(bad, Is.Empty);
        Assert.That(files.Model(999_999_999), Is.Null);
        Assert.That(table.Get(999_999_999), Is.Null);
        Assert.That(files.Models(113).Count(), Is.EqualTo(rows.Keys.Count(id => id / 100000 == 113)));
        TestContext.Out.WriteLine($"{rows.Count} models");
    }

    // worn gear both data sets hold (the starter and test items other tests read)
    static readonly int[] GearIds = { 11400001, 13000001, 15000001, 11300451, 11120025, 11300000 };

    /// <summary>
    /// The field's two prefetch workers and a hover ask for the same tables at once: each table is read once, and every
    /// thread gets the rows of that one read (a thread that asks while another reads waits for it).
    /// </summary>
    [Test]
    [GameData]
    public void TablesAskedAtOnceAreReadOnce()
    {
        var packs = new PackSet(DataSets.Dir());
        var probe = new GameTables(packs, "en");
        var ids = GearIds.Where(id => probe.Items.Get(id) != null).ToArray();
        Assert.That(ids.Length, Is.GreaterThanOrEqualTo(3), "gear ids in this data");
        string Row(ItemData d) => d == null ? "null" : $"{d.Id} {d.Rank} {d.TransferType} {d.EquipSubtype} {d.ConstantId}";
        var want = ids.Select(id => Row(probe.Items.Get(id))).ToArray();
        var wantLimit = probe.ItemOptions.EnchantLimitOf(probe.Items.Get(ids[0]));
        var wantGem = probe.GemstoneUpgrades.Find(probe.GemstoneUpgrades.ItemIds.FirstOrDefault());
        int code = probe.Items.Get(ids[0]).ConstantId;
        int wantGrade = probe.ItemOptions.SingleGrade(code);
        var wantConstant = probe.ItemOptions.ConstantOptions(probe.Items.Get(ids[0]), 1);

        for (int round = 0; round < 3; round++)
        {
            var gt = new GameTables(packs, "en");
            var asks = new Action[]
            {
                gt.ReadItemTooltip,
                () => gt.PrefetchItems(ids).Wait(),
                () => Assert.That(ids.Select(id => Row(gt.Items.Get(id))), Is.EqualTo(want)),
                () => Assert.That(gt.ItemOptions.SingleGrade(code), Is.EqualTo(wantGrade)),
                () => Assert.That(gt.ItemOptions.EnchantLimitOf(gt.Items.Get(ids[0])), Is.EqualTo(wantLimit)),
                () => Assert.That(gt.ItemOptions.ConstantOptions(gt.Items.Get(ids[0]), 1)?.Stat, Is.EquivalentTo(wantConstant?.Stat ?? new())),
                () => Assert.That(gt.GemstoneUpgrades.Find(wantGem == null ? 0 : probe.GemstoneUpgrades.ItemIds.First())?.NextItemId, Is.EqualTo(wantGem?.NextItemId)),
                () => Assert.That(gt.IndividualDrops.BoxIds, Is.Not.Empty),
                () => Assert.That(gt.ItemOptions.IsExclusiveOptionName(gt.ItemOptions.StatOptionName(0)), Is.True),
            };
            var barrier = new Barrier(asks.Length);
            var errors = new System.Collections.Concurrent.ConcurrentQueue<Exception>();
            var threads = asks.Select(ask => new Thread(() =>
            {
                barrier.SignalAndWait();
                try { ask(); } catch (Exception e) { errors.Enqueue(e); }
            })).ToArray();
            foreach (var t in threads) t.Start();
            foreach (var t in threads) t.Join();
            Assert.That(errors, Is.Empty, string.Join("\n", errors));
            Assert.That(gt.ItemOptions.Loads, Has.All.LessThanOrEqualTo(1), "option table reads");
            Assert.That(gt.ItemOptions.Loads[(int)ItemOptionTables.Table.SingleGrades], Is.EqualTo(1));
            Assert.That(gt.ItemOptions.Loads[(int)ItemOptionTables.Table.Limits], Is.EqualTo(1));
            Assert.That(gt.GemstoneUpgrades.Loads, Is.EqualTo(1), "gemstone table reads");
            Assert.That(gt.IndividualDrops.Loads, Is.EqualTo(1), "drop table reads");
            Assert.That(gt.Items.FileLoads, Is.EqualTo(ids.Select(id => id / 100000).Distinct().Count()), "itemdata file reads");
            Assert.That(ids.All(gt.Items.HasLoaded), Is.True);
        }
    }

    /// <summary>A window that asks for a table does not wait until a worker has read another one; two that ask for the same get one read.</summary>
    [Test]
    [GameData]
    public void ATableIsNotHeldUpByTheReadOfAnother()
    {
        var gt = new GameTables(new PackSet(DataSets.Dir()), "en");
        string slow = null, quick = null;
        int reads = 0;
        using var started = new ManualResetEventSlim();
        using var go = new ManualResetEventSlim();
        string Slow() { Interlocked.Increment(ref reads); started.Set(); go.Wait(); return "slow"; }
        var one = Task.Factory.StartNew(() => gt.Once(ref slow, Slow), TaskCreationOptions.LongRunning);
        started.Wait();
        var two = Task.Factory.StartNew(() => gt.Once(ref slow, Slow), TaskCreationOptions.LongRunning);
        var other = Task.Factory.StartNew(() => gt.Once(ref quick, () => "quick"), TaskCreationOptions.LongRunning);
        bool free = other.Wait(TimeSpan.FromSeconds(20));
        go.Set();
        Assert.That(free, Is.True, "read while the slow one was still at it");
        Assert.That((one.Result, two.Result, other.Result, reads), Is.EqualTo(("slow", "slow", "quick", 1)));
    }

    /// <summary>The prefetch reads once per tables (each field load calls it), and reads only what the first gear hover reads:
    /// not the constant options, which only a socket's gem line reads (on GMS2 data a second parse of itemoption/constant/).</summary>
    [Test]
    [GameData]
    public void ItemTooltipPrefetchReadsOnce()
    {
        var packs = new PackSet(DataSets.Dir());
        var gt = new GameTables(packs, "en");
        gt.ReadItemTooltip();
        gt.ReadItemTooltip();
        var loads = gt.ItemOptions.Loads;
        Assert.That(loads[(int)ItemOptionTables.Table.Constants], Is.Zero, "constant options");
        Assert.That(loads[(int)ItemOptionTables.Table.SingleGrades], Is.Zero, "GMS2 single grades (the worn items' prefetch reads them)");
        Assert.That(loads[(int)ItemOptionTables.Table.Limits], Is.EqualTo(1));
        Assert.That(loads[(int)ItemOptionTables.Table.Stats], Is.EqualTo(1));
        Assert.That(loads[(int)ItemOptionTables.Table.Specials], Is.EqualTo(1));
        Assert.That(loads[(int)ItemOptionTables.Table.Randoms], Is.EqualTo(gt.Locale == "NA" ? 1 : 0), "random options: the first gear tooltip and the pet window read them on GMS2 data");
        Assert.That(gt.GemstoneUpgrades.Loads, Is.EqualTo(1));
        Assert.That(gt.IndividualDrops.Loads, Is.EqualTo(1), "the places of the boxes");
        gt.IndividualDrops.BoxIds.First();
        Assert.That(gt.IndividualDrops.Loads, Is.EqualTo(1), "a box finds them read");

        // the worn items: read by the first prefetch, then found read
        var ids = GearIds.Where(id => new GameTables(packs, "en").Items.Get(id) != null).ToArray();
        Assert.That(ids.Any(gt.Items.HasLoaded), Is.False);
        gt.PrefetchItems(ids).Wait();
        Assert.That(ids.All(gt.Items.HasLoaded), Is.True);
        int reads = gt.Items.FileLoads;
        gt.PrefetchItems(ids).Wait();
        Assert.That(gt.Items.FileLoads, Is.EqualTo(reads));
        Assert.That(gt.Items.HasLoaded(0), Is.True, "no item, nothing to read");
    }

    /// <summary>After the prefetch the first text of a pet's options reads no big table on the caller's thread (the pet window's first
    /// open): on the GMS2 data the random options took 70 MB of it.</summary>
    [Test]
    [GameData]
    public void TheFirstPetTextAfterThePrefetchReadsNoBigTable()
    {
        var gt = new GameTables(new PackSet(DataSets.Dir()), "en");
        gt.ReadItemTooltip();
        var d = gt.Pets.Ids.Select(gt.Pets.Find).Select(p => gt.Items.Get((int)p.GetItemId())).First(x => x is { IsPetItem: true });
        var it = Item.Create(d, 3);
        it.Record = new Ms2.Net.Packets.EquipItem { Id = d.Id, Uid = 1, Rarity = 3, PetLevel = 5 };
        if (gt.Locale == "NA") it.Record.Options = Ms2.Net.Packets.ItemOptions.ForGms2();
        it.Record.Options.Stat[0][3] = 10;
        it.Record.Options.Stat[2][8] = 5;
        var tooltip = new ItemTooltip(new UiModel(gt), 0);
        // alloc-window: only the first text can read a table, a second finds it kept
        long before = GC.GetAllocatedBytesForCurrentThread();
        string text = tooltip.OptionDescription(it);
        long kb = (GC.GetAllocatedBytesForCurrentThread() - before) / 1024;
        TestContext.Out.WriteLine($"first pet text: {kb} KB");
        Assert.That(text, Is.Not.Empty);
        Assert.That(kb, Is.LessThan(8 * 1024));
    }
}
