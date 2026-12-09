using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The npc HP bars over every npc row (<see cref="NpcHpBarRules"/>). The top target bar's slot is checked against the client's
/// GetEntity written out inline (UIUpperHpBar::GetEntity @0x141b4d170, uiupperhpbar.cpp:375-378), so the census does not call
/// the rule it checks. The head-bar column restates CNpc::vfunc_80 (a head bar only with m_bHpBar) and is the coverage count;
/// the test that fails on the old stand-in code is the npc_head_bar scene (NpcHeadBarCheck). The "before" column counts the
/// rows that got the stand-in bar over the head on the live field before (every row without hpBar that took a hit below its
/// max), on top of the top target bar.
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
            // UIUpperHpBar::GetEntity @0x141b4d170 (uiupperhpbar.cpp:375-378), written out here so the census does not call the rule it checks
            int clientSlot = r.HasDamagedHpBarTag ? 0 : r.Class is 4 or 6 ? 1 : r.Class is 3 or 7 ? 2 : 3;
            if (slot != clientSlot) bad++;
            // CNpc::vfunc_80: head bar only with m_bHpBar; the live field never draws the replay stand-in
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
