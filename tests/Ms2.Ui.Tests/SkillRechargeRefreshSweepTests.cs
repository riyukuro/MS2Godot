using Ms2.Formats.World;
using Ms2.Ui.Skills;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// Every charge skill of the data set (&lt;stateAttr rechargeMaxCount&gt; above 0) against CSkillSystem::OnRechargeSkillUsed
/// (skillslot.cpp:2722-2734): one use counts and queues the quick slots' refresh with FUN_1419f37f0's flags 5; a skill without
/// charges returns first and queues none.
/// </summary>
[DataFixture]
public class SkillRechargeRefreshSweepTests
{
    [Test, GameData]
    public void EveryChargeSkillsUseQueuesTheSlotRefresh()
    {
        var skills = GameTables.Shared(TestData.Packs(DataSets.Dir()), "en").Skills.Skills;
        var c = new SkillCooltimes(skills.GetSkillData);
        var flags = new List<int>();
        c.SlotRefresh += flags.Add;
        int charge = 0, plain = 0;
        foreach (var s in skills.Rows)
        {
            flags.Clear();
            int before = c.RechargeUses(s);
            c.OnRechargeSkillUsed(s, 1000);
            if (s.RechargeMaxCount > 0)
            {
                charge++;
                Assert.That((flags, c.RechargeUses(s)), Is.EqualTo((new List<int> { SkillCooltimes.RefreshFlags }, before + 1)), $"skill {s.Id}");
            }
            else
            {
                plain++;
                Assert.That(flags, Is.Empty, $"skill {s.Id}");
            }
        }
        TestContext.Progress.WriteLine($"charge skills ({DataSets.Name}): {charge} of {charge + plain}");
        Assert.That(SkillCooltimes.RefreshFlags, Is.EqualTo(5));
        Assert.That(charge, Is.GreaterThan(0), "the data set has charge skills");
    }
}
