using Ms2.Ui.Skills;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The whole list of item skills over the data of MS2_DATA (KMS2_DEV or KMS2) and MS2_GMS2_DATA (GMS2): every item with a skill
/// whose level 1 lists &lt;actionAdditional&gt; effects (CSkillSystem skillslot.cpp:3061-3081) reads each effect's &lt;Recovery&gt;
/// (additionalactionadditional.cpp:1257-1268), and the full-pool refusal gives 8 / 9 / 10 for it once its pool is full.
/// </summary>
[DataFixture]
[NonParallelizable]   // walks every item of GameTables.Shared, whose lazy per-item rows (ItemDataTable) are not safe across threads
public class PotionRecoverySweepTests
{
    [GameData]
    [DataCase("MS2_DATA")]
    [DataCase("MS2_GMS2_DATA")]
    public void EveryRecoveringItemSkillRefusesAtItsFullPool(string variable)
    {
        var packs = TestData.Packs(RcGap.Data(variable));
        var tables = GameTables.Shared(packs, "en");
        int items = 0, withList = 0, hp = 0, sp = 0, ep = 0, wrong = 0;
        string firstWrong = null;
        foreach (int id in ItemFunctionSweepTests.ItemIds(packs))
        {
            if (tables.Items.Get(id) is not { SkillId: > 0 } item) continue;
            items++;
            if (tables.Skills.Skills.GetSkillLevelData((uint)item.SkillId, 1) is not { } level || level.Additional.Count == 0) continue;
            withList++;
            var w = new SlotWorld { Tables = tables.Skills, Level = 10, Field = new SlotField(), AdditionalLevel = tables.Additional.GetLevel };
            // each pool in turn full: the refusal is the one of the first recovering effect's pool, never another reason
            foreach (var (pool, why) in new[] { (4, 8), (7, 9), (10, 10) })
            {
                w.MaxHp = w.MaxSp = w.MaxEp = 100; w.Hp = w.Sp = w.Ep = 50;
                if (pool == 4) w.Hp = 100; else if (pool == 7) w.Sp = 100; else w.Ep = 100;
                int expect = 0;
                foreach (var (aid, alv) in level.Additional)
                {
                    if (tables.Additional.GetLevel(aid, alv) is not { } e) continue;
                    int p = e.RecoveryHpValue != 0 || e.RecoveryHpRate != 0f ? 4
                        : e.RecoverySpValue != 0 || e.RecoverySpRate != 0f ? 7
                        : e.RecoveryEpValue != 0 || e.RecoveryEpRate != 0f ? 10 : 0;
                    if (p == pool) { expect = why; break; }
                }
                int got = SkillCast.RecoveryFull(w, level) ?? 0;
                if (got != expect) { wrong++; firstWrong ??= $"item {id} pool {pool}: {got} != {expect}"; }
                if (expect != 0) { if (pool == 4) hp++; else if (pool == 7) sp++; else ep++; }
            }
        }
        TestContext.Out.WriteLine($"{variable}: item skills {items}, with additional effects {withList}, refusing at full hp {hp}, sp {sp}, ep {ep}");
        Assert.That(firstWrong, Is.Null);
        Assert.That(hp, Is.GreaterThan(0), "the data has potions that heal hp");

        // an anchor that does not mirror the walk above: item 20000004 casts 90000010, whose one effect heals hpRate 0.5 in both
        // data sets (additional 90000010's Recovery / RecoveryProperty): refused with 8 at a full hp only
        var potion = tables.Items.Get(20000004);
        Assert.That(potion?.SkillId, Is.EqualTo(90000010));
        var pl = tables.Skills.Skills.GetSkillLevelData(90000010, 1);
        Assert.That(pl.Additional.Count > 0 && tables.Additional.GetLevel(pl.Additional[0].Id, pl.Additional[0].Level)?.RecoveryHpRate == 0.5f, Is.True);
        var at = new SlotWorld { Tables = tables.Skills, Level = 10, Field = new SlotField(), AdditionalLevel = tables.Additional.GetLevel,
            MaxHp = 100, Hp = 100, MaxSp = 100, Sp = 100, MaxEp = 100, Ep = 100 };
        Assert.That(SkillCast.RecoveryFull(at, pl), Is.EqualTo(8));
        at.Hp = 99;
        Assert.That(SkillCast.RecoveryFull(at, pl), Is.Null, "a full sp and ep do not refuse an hp potion");
    }
}
