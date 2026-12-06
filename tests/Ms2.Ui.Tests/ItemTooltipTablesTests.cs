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
    static readonly string[] Languages = { "en", "kr" };   // GameStrings.Languages of "en"

    // the parse GameTables.ItemDescription did before the table (XDocument per language file)
    static Dictionary<int, Dictionary<string, string>> OldItemDescriptions(PackSet packs)
    {
        var built = new Dictionary<int, Dictionary<string, string>>();
        foreach (var lang in Languages)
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
        var table = ItemDescriptionTable.Parse(packs, Languages);
        Assert.That(old, Is.Not.Empty);
        Assert.That(table.Count, Is.EqualTo(old.Count));
        Assert.That(table.Ids, Is.EquivalentTo(old.Keys));
        foreach (var (id, desc) in old)
            for (int t = 0; t < ItemDescriptionTable.Tags.Length; t++)
                Assert.That(table.Text(id, t), Is.EqualTo(desc.GetValueOrDefault(ItemDescriptionTable.Tags[t])), $"item {id} {ItemDescriptionTable.Tags[t]}");
        Assert.That(table.Text(-12345, 0), Is.Null);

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

    [Test]
    [GameData]
    public void CachedItemDescriptionsEqualTheParsedOnes()
    {
        var packs = new PackSet(DataSets.Dir());
        var dir = Path.Combine(Path.GetTempPath(), "ms2-itemdesc-" + Guid.NewGuid().ToString("N"));
        var store = new CacheStore(dir);
        var outcomes = new List<CacheStore.Outcome>();
        var (of, logged) = (CacheStore.Of, CacheStore.Logged);
        try
        {
            var parsed = ItemDescriptionTable.Parse(packs, Languages);
            CacheStore.Of = p => p == packs ? store : null;
            CacheStore.Logged = outcomes.Add;
            Assert.That(ItemDescriptionTable.BuildCache(packs, Languages, store), Is.True);
            Assert.That(ItemDescriptionTable.BuildCache(packs, Languages, store), Is.False, "built once");
            var cached = ItemDescriptionTable.Load(packs, Languages);
            Assert.That(outcomes.Select(o => (o.Piece, o.Source)), Is.EqualTo(new[] { ("itemdescription", "cache") }));
            Assert.That(ItemDescriptionTable.FirstDifference(parsed, cached), Is.Null);
            Assert.That(cached.Count, Is.EqualTo(parsed.Count).And.GreaterThan(0));
            // the setup step builds it with the game tables
            var dir2 = dir + "-gt";
            try
            {
                var store2 = new CacheStore(dir2);
                Assert.That(GameTables.BuildCache(packs, "en", store2), Is.True);
                Assert.That(ItemDescriptionTable.BuildCache(packs, Languages, store2), Is.False, "built by GameTables.BuildCache");
            }
            finally { if (Directory.Exists(dir2)) Directory.Delete(dir2, true); }
        }
        finally
        {
            (CacheStore.Of, CacheStore.Logged) = (of, logged);
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    // the records hold lists, which compare by reference
    static string Show(ItemModelTable.Asset a) =>
        (a with { MaleDummies = [], FemaleDummies = [] }) + "|" + string.Join(";", a.MaleDummies ?? []) + "|" + string.Join(";", a.FemaleDummies ?? []);

    static string Show(ItemModelTable.Model m) => m == null ? "null"
        : (m with { DefaultColors = [], SlotTypes = [] }) + "|" + string.Join(",", m.DefaultColors ?? []) + "|" + string.Join(",", m.SlotTypes ?? []);

    [Test]
    [GameData("gms2")]
    public void PresetRowsAreThePrefixRows()
    {
        var packs = new PackSet(DataSets.Dir());
        var index = PerFileTable.PresetIndex(packs.List("Xml"));
        Assert.That(index, Is.Not.Empty, "GMS2 data has itempreset files");
        int presets = 0;
        foreach (var (prefix, names) in index)
        {
            // a preset in two folders (GMS2: 12200212 and 12200213 under 1/17 and 1/22) is the same file twice, so either is the row
            foreach (var g in names.GroupBy(n => n.Id).Where(g => g.Count() > 1))
                Assert.That(g.Select(n => Convert.ToHexString(packs.Read("Xml", n.Name))).Distinct().Count(), Is.EqualTo(1), $"preset {g.Key}'s files");
            var rows = new Dictionary<long, XElement>();
            foreach (var e in PerFileTable.ItemModels(packs, prefix).Root.Elements("ItemModel")) rows[(long)e.Attribute("id")] = e;   // the table's rule: the later row
            foreach (var (id, _) in names)
            {
                var row = PerFileTable.ItemModel(packs, id);
                Assert.That(row != null, Is.EqualTo(rows.ContainsKey(id)), $"preset {id}");
                if (row != null) Assert.That(XNode.DeepEquals(row, rows[id]), Is.True, $"preset {id}");
                presets++;
            }
        }
        Assert.That(PerFileTable.ItemModel(packs, 999_999_999), Is.Null);

        // the table built per preset gives what it gave from the prefix document
        var table = new ItemModelTable(packs);
        foreach (var (prefix, names) in index)
            foreach (var (id, _) in names)
            {
                var row = PerFileTable.ItemModels(packs, prefix).Root.Elements("ItemModel").First(e => (long)e.Attribute("id") == id);
                var assets = ItemModelTable.ParseAssets(row);
                var got = table.GetAssets((int)id);
                Assert.That(got.Count, Is.EqualTo(assets.Count), $"preset {id} assets");
                for (int i = 0; i < got.Count; i++) Assert.That(Show(got[i]), Is.EqualTo(Show(assets[i])), $"preset {id} asset {i}");
                Assert.That(Show(table.Get((int)id)), Is.EqualTo(Show(ItemModelTable.ModelOf(row))), $"preset {id}");
            }
        TestContext.Out.WriteLine($"{presets} presets");
    }
}
