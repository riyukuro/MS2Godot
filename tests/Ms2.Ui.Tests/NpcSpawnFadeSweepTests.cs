using Ms2.Formats.World;
using Ms2.Net.Replay;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// Every npc row's &lt;model spawnAlphaAnimation&gt; (npcdata.cpp:1522, 1 without it): the rows with a body that fade in at
/// their creation and out at their removal (<see cref="NpcSpawnFade.Fades"/>), and those whose 0 keeps them from it.
/// </summary>
[DataFixture]
public class NpcSpawnFadeSweepTests
{
    [Test, GameData]
    public void EveryNpcRowsSpawnFadeIsRead()
    {
        var npcs = NpcTable.For(TestData.Packs(DataSets.Dir()));
        int rows = 0, bodies = 0, fades = 0, off = 0;
        var values = new SortedDictionary<int, int>();
        foreach (var r in npcs.Rows)
        {
            rows++;
            values[r.SpawnAlphaAnimation] = values.GetValueOrDefault(r.SpawnAlphaAnimation) + 1;
            if (string.IsNullOrEmpty(r.Kfm)) continue;
            bodies++;
            if (NpcSpawnFade.Fades(r.SpawnAlphaAnimation)) fades++; else off++;
        }
        TestContext.WriteLine($"{DataSets.Var}: npc rows {rows}, with a model {bodies}: fading {fades}, spawnAlphaAnimation 0 {off}; values " +
            string.Join(", ", values.Select(kv => $"{kv.Key}: {kv.Value}")));
        Assert.That(rows, Is.GreaterThan(1000));
        Assert.That(fades + off, Is.EqualTo(bodies));
        Assert.That(fades, Is.GreaterThan(off), "most npcs fade (the default)");
    }
}
