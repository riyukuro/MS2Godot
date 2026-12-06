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
/// descriptions from their cache file and from the streamed parse, every row and tag.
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
}
