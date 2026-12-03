using System.Globalization;
using System.Xml.Linq;
using Ms2.Formats.Pack;
using Ms2.Formats.Text;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>
/// The npc's spawn effects, &lt;additionalEffect codes levels&gt; (CNpcData::LoadXml, npcdata.cpp:1571-1577), against every npc's
/// raw xml: each row holds the codes and levels its environment lists, empty without the element. The raw rows are the oracle
/// (npcdata/*.xml, or GMS2's npc/&lt;aa&gt;/&lt;bb&gt;/&lt;id&gt;.xml). The effect preload lists these effects' files for a field's npcs,
/// so a spawn in play builds none of them.
/// </summary>
[DataFixture]
public class NpcSpawnBuffSweepTests
{
    static List<int> Ints(string s) => (s ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Select(t => int.TryParse(t, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? (int?)v : null).Where(v => v != null).Select(v => v.Value).ToList();

    [Test, GameData]
    public void EveryRowHoldsTheSpawnEffectsOfItsEnvironment()
    {
        using var packs = new PackSet(DataSets.Dir());
        var table = new NpcTable(packs);
        var want = new Dictionary<int, XElement>();
        foreach (var entry in packs.List("Xml").Where(e => (e.StartsWith("npcdata/", StringComparison.OrdinalIgnoreCase) || e.StartsWith("npc/", StringComparison.OrdinalIgnoreCase))
                     && e.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)))
        {
            XDocument x;
            try { x = PackXml.Parse(packs.Read("Xml", entry)); } catch { continue; }
            if (entry.StartsWith("npc/", StringComparison.OrdinalIgnoreCase))
            {
                if (int.TryParse(Path.GetFileNameWithoutExtension(entry), NumberStyles.None, CultureInfo.InvariantCulture, out int fid) && x.Root != null
                    && Ms2.Ui.FeatureElements.SelectEnvironment(packs, x.Root) is { } e1) want[fid] = e1;
                continue;
            }
            foreach (var n in x.Descendants("npc"))
                if (int.TryParse((string)n.Attribute("id"), out int id) && Ms2.Ui.FeatureElements.SelectEnvironment(packs, n) is { } e2) want[id] = e2;
        }
        int rows = 0, effects = 0;
        var failed = new List<string>();
        var some = new List<string>();
        foreach (var (id, env) in want)
        {
            if (table.Find(id) is not { } row) { failed.Add($"{id}: no row"); continue; }
            var ae = env.Element("additionalEffect");
            var codes = Ints((string)ae?.Attribute("codes"));
            var levels = Ints((string)ae?.Attribute("levels"));
            if (!row.BuffIds.SequenceEqual(codes)) failed.Add($"{id}: codes [{string.Join(",", row.BuffIds)}] want [{string.Join(",", codes)}]");
            else if (!row.BuffLevels.SequenceEqual(levels)) failed.Add($"{id}: levels [{string.Join(",", row.BuffLevels)}] want [{string.Join(",", levels)}]");
            for (int i = 0; i < codes.Count; i++)
                if (row.BuffLevel(i) != (i < levels.Count && levels[i] > 0 ? levels[i] : 1)) failed.Add($"{id}: level {i} {row.BuffLevel(i)}");
            if (codes.Count > 0) { rows++; effects += codes.Count; if (row.IsBoss && some.Count < 12) some.Add($"{id}:{string.Join("/", codes)}"); }
        }
        TestContext.Out.WriteLine($"{DataSets.Name}: {want.Count} npcs, {rows} with spawn effects ({effects} effects), {failed.Count} fail; bosses {string.Join(' ', some)}");
        Assert.That(failed, Is.Empty, string.Join("\n", failed.Take(20)));
        Assert.That(rows, Is.GreaterThan(0), "the data has npcs with spawn effects");
    }
}
