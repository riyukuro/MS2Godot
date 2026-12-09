using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The npc HP bars over every npc row (<see cref="NpcHpBarRules"/>): the head bar only for rows with hpBar (CNpc::vfunc_80),
/// the top target bar's slot by class and tag 5 (UIUpperHpBar GetEntity), and no stand-in bar on the live field. The
/// "before" column counts the rows that got the stand-in bar over the head on the live field before (every row without
/// hpBar that took a hit below its max), on top of the top target bar.
/// </summary>
[DataFixture]
public class NpcHpBarRulesTests
{
    static string Combo(NpcRow r) =>
        $"friendly {r.Friendly} class {r.Class} hpBar {(r.HpBar ? 1 : 0)}"
        + (r.BigHpBar ? " tag1" : "") + (r.AlwaysDisplayHpBar ? " tag2" : "") + (r.AlwaysDisplayUpperHpBar ? " tag4" : "")
        + (r.HasDamagedHpBarTag ? " tag5" : "") + (r.IsBoss ? " boss" : "");

    [Test, GameData]
    public void EveryRowGetsTheClientsBars()
    {
        var packs = TestData.Packs(DataSets.Dir());
        var table = new NpcTable(packs);
        var combos = new SortedDictionary<string, (int Rows, int Head, int Upper0, int Upper1, int Upper2, int Upper3, int StandIn, int Before)>(StringComparer.Ordinal);
        int rows = 0, bad = 0, before = 0;
        foreach (var r in table.Rows)
        {
            rows++;
            bool head = NpcHpBarRules.HeadBar(r);
            int slot = NpcHpBarRules.UpperSlot(r.Class, r.HasDamagedHpBarTag);
            bool standInLive = NpcHpBarRules.StandInBar(true, r), standInReplay = NpcHpBarRules.StandInBar(false, r);
            if (head != r.HpBar || standInLive || standInReplay != r.HpBar || NpcHpBarRules.HeadBarFromSpawn(r) != (r.HpBar && r.AlwaysDisplayHpBar)) bad++;
            if (!r.HpBar) before++;
            var k = Combo(r);
            var c = combos.GetValueOrDefault(k);
            combos[k] = (c.Rows + 1, c.Head + (head ? 1 : 0), c.Upper0 + (slot == 0 ? 1 : 0), c.Upper1 + (slot == 1 ? 1 : 0),
                c.Upper2 + (slot == 2 ? 1 : 0), c.Upper3 + (slot == 3 ? 1 : 0), c.StandIn + (standInLive ? 1 : 0), c.Before + (r.HpBar ? 0 : 1));
        }
        TestContext.Progress.WriteLine($"npc hp bars ({DataSets.Name}): {rows} rows, {combos.Count} combinations, {bad} off the rule, live stand-in before {before}");
        foreach (var (k, c) in combos)
            TestContext.Progress.WriteLine($"  {k}: {c.Rows} rows, head bar {c.Head}, top slot accum/boss/elite/normal {c.Upper0}/{c.Upper1}/{c.Upper2}/{c.Upper3}, live stand-in {c.StandIn} (before {c.Before})");
        // the field boss Spatoy the Mega-Madron (Healing Forest): class 6, no hpBar, so the top boss bar alone
        var spatoy = table.Find(22000323);
        Assert.That(spatoy, Is.Not.Null);
        Assert.That((spatoy.Class, spatoy.IsBoss, NpcHpBarRules.HeadBar(spatoy), NpcHpBarRules.UpperSlot(spatoy.Class, spatoy.HasDamagedHpBarTag),
            NpcHpBarRules.StandInBar(true, spatoy)), Is.EqualTo((6, true, false, 1, false)));
        Assert.That(bad, Is.Zero);
        Assert.That(rows, Is.GreaterThan(1000));
    }
}
