using System.Diagnostics;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>
/// The $script:N$ texts are kept as one block (<see cref="NpcScriptTable.ScriptStrings"/>), UTF-8 or UTF-16 by size: every id
/// gives back the text it was loaded with, in either form, and on the data every scriptnpc / scriptquest row reads as the
/// first row of its id wrote it.
/// </summary>
[DataFixture]
public class NpcScriptStringsTests
{
    static void Same(Dictionary<long, string> all, bool wide)
    {
        var s = new NpcScriptTable.ScriptStrings(all);
        Assert.That(s.Wide, Is.EqualTo(wide));
        Assert.That(s.Count, Is.EqualTo(all.Count));
        foreach (var (id, v) in all)
        {
            Assert.That(s.TryGetValue(id, out var got), Is.True, $"{id}");
            Assert.That(got, Is.EqualTo(v ?? ""), $"{id}");
        }
        Assert.That(s.TryGetValue(12345, out var none), Is.False);
        Assert.That(none, Is.Null);
    }

    [Test]
    public void EveryTextComesBackInTheNarrowAndTheWideForm()
    {
        Same(new() { [831180104000004] = "Hello, $npcName:11000064$.", [5] = "", [-3] = null, [7] = "Ä é \\n two" }, wide: false);
        Same(new() { [831180104000004] = "\uC548\uB155\uD558\uC138\uC694, \uBAA8\uD5D8\uAC00\uB2D8.", [5] = "", [9] = "\uB9C8\uC744\uB85C \uAC00 \uBCF4\uC138\uC694", [2] = "a" }, wide: true);
        Same(new(), wide: false);
    }

    [Test, GameData]
    public void EveryScriptTextReadsAsItsFirstRow()
    {
        using var packs = new PackSet(DataSets.Dir());
        var text = new GameStrings(packs, "en");
        var sw = Stopwatch.StartNew();
        var table = new NpcScriptTable(packs, text);
        long load = sw.ElapsedMilliseconds;
        var plain = new Dictionary<long, string>();
        foreach (var prefix in new[] { "scriptnpc", "scriptquest" })
            foreach (var k in text.Rows(prefix, "key", available: true))
            {
                // the load's rule: a real text wins over an untranslated marker, a marker alone is no text
                if (!long.TryParse((string)k.Attribute("id"), out long id)) continue;
                string name = (string)k.Attribute("name");
                if (!plain.TryGetValue(id, out var had) || (GameStrings.IsUntranslated(had) && !GameStrings.IsUntranslated(name))) plain[id] = name;
            }
        foreach (long id in plain.Where(kv => GameStrings.IsUntranslated(kv.Value)).Select(kv => kv.Key).ToList()) plain.Remove(id);
        Assert.That(plain.Count, Is.GreaterThan(1000));
        Assert.That(table.StringCount, Is.EqualTo(plain.Count));
        var bad = new List<long>();
        foreach (var (id, v) in plain)
            if (!table.TryScriptText(id, out var got) || got != (v ?? "")) bad.Add(id);
        Assert.That(bad, Is.Empty, string.Join(", ", bad.Take(20)));
        Assert.That(table.ScriptTexts.Count(), Is.EqualTo(plain.Count));
        Assert.That(table.ScriptTexts.Any(GameStrings.IsUntranslated), Is.False);

        var (held, texts) = new NpcScriptTable.ScriptStrings(plain).Size;
        TestContext.Out.WriteLine($"talk texts: {texts / 1e6:0.0} MB held in {held / 1e6:0.0} MB");
        Assert.That(held, Is.LessThan(texts * 0.7), "packed");

        // a page's lookups: one decode of the text asked for, no table walk
        var ids = plain.Keys.ToArray();
        var rnd = new Random(1);
        double us = double.MaxValue;
        for (int round = 0; round < 10; round++)        // the best round: other suites on the machine are not the lookup's cost
        {
            sw.Restart();
            for (int i = 0; i < 1000; i++) table.TryScriptText(ids[rnd.Next(ids.Length)], out _);
            us = Math.Min(us, sw.Elapsed.TotalMilliseconds);     // ms for 1000 = us for one
        }
        TestContext.Out.WriteLine($"{plain.Count} texts, table load {load} ms, {us:F2} us a lookup");
        Assert.That(us, Is.LessThan(50), "a lookup stays far under a frame");
    }
}
