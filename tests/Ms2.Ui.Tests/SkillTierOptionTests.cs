using Ms2.Net.Packets;
using Ms2.Quest;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using Ms2.Ui.Skills;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The item skill level-up tiers (needs MS2_DATA): Table/itemOptionSkillTier.xml (LoadItemOptionSkillTier @0x14080bc00), the
/// own PC's CSkillTierOptionManager (Update @0x14080b8e0, Clear @0x14080bb80), JobSystemCli's tier level (vfunc_5), the
/// tooltip's tier text (FUN_140630ea0) and the merge option dialog's tier name.
/// </summary>
[DataFixture]
public class SkillTierOptionTests
{
    static GameTables tables { get => tablesBySet.Value; set => tablesBySet.Value = value; }
    static readonly PerDataSet<GameTables> tablesBySet = new();

    static GameTables Tables()
    {
        if (tables == null) tables = new GameTables(TestData.Packs(DataSets.Dir()), "en");
        return tables;
    }

    /// <summary>The job groups the tooltip walks (DAT_142cf60e0).</summary>
    static readonly int[] TierJobs = { 1, 10, 20, 30, 40, 50, 60, 70, 80, 90, 100, 110 };

    /// <summary>A job group's skill ids start with 100 + group / 10 (10100001 Knight .. 11100011 Striker).</summary>
    static int GroupOfId(uint skill) => (int)(skill / 100000 - 100) * 10;

    [Test]
    [GameData]
    public void EveryTierRowHasOneSkillPerJobGroupUnderItsJobGroup()
    {
        var t = Tables();
        var tiers = t.SkillTiers.Tiers.OrderBy(i => i).ToList();
        Assert.That(tiers, Is.EqualTo(Enumerable.Range(1, 14).Select(i => (uint)i)), "14 tiers, the empty-id row without skills is skipped");
        var all = new List<uint>();
        foreach (uint tier in tiers)
        {
            var skills = new List<uint>();
            Assert.That(t.SkillTiers.TierSkills(tier, skills), Is.True);
            Assert.That(skills, Has.Count.EqualTo(11), $"tier {tier}");
            Assert.That(skills.Select(GroupOfId), Is.EqualTo(new[] { 10, 20, 30, 40, 50, 60, 70, 80, 90, 100, 110 }), $"tier {tier}: by job group");
            foreach (uint s in skills)
            {
                Assert.That(t.Skills.Jobs.GetJobGroupBySkill(s), Is.EqualTo(GroupOfId(s)), $"tier {tier} skill {s}: its job group");
                var one = new List<uint>();
                Assert.That(t.SkillTiers.SkillsOf(tier, GroupOfId(s), one), Is.True);
                Assert.That(one, Is.EqualTo(new[] { s }), $"tier {tier}: the job group's skills");
                Assert.That(t.SkillName(s), Is.Not.Empty, $"skill {s} has a name");
            }
            Assert.That(t.SkillTiers.SkillsOf(tier, 1, new List<uint>()), Is.True, "a tier with a row answers for any group");
            all.AddRange(skills);
        }
        Assert.That(all, Has.Count.EqualTo(154));
        Assert.That(t.SkillTiers.TierSkills(15, new List<uint>()), Is.False, "no tier 15");
        // 10900061 is in tier 2 and tier 4 (the only skill in two tiers)
        Assert.That(all.GroupBy(s => s).Where(g => g.Count() > 1).Select(g => g.Key), Is.EqualTo(new uint[] { 10900061 }));
    }

    [Test]
    [GameData]
    public void EveryMergeTierOptionIsATierAbilityWithAPlainNumber()
    {
        var t = Tables();
        var o = t.ItemOptions;
        for (int n = 1; n <= 14; n++)
        {
            int sa = o.FindSpecialByName("skill_levelup_tier_" + n);
            Assert.That(sa, Is.EqualTo(0x4c + n), $"skill_levelup_tier_{n}");
            Assert.That(SkillTierOptionTable.IsTierAbility(sa), Is.True);
            Assert.That(SkillTierOptionTable.TierOf(sa), Is.EqualTo((uint)n));
            Assert.That(o.IsSpecialNumber(sa), Is.True, $"{sa:x}: value type 1, so the PC's total counts (FUN_141662980)");
            Assert.That(t.SpecialAbilityName(sa), Is.Not.Empty, $"{sa:x}: GetSATypeName");
        }
        Assert.That(SkillTierOptionTable.IsTierAbility(0x4c) || SkillTierOptionTable.IsTierAbility(0x5b), Is.False);
        Assert.That(o.IsSpecialNumber(0xcf), Is.False, "past the table");
        var merged = t.MergeOptions.AllOptions.Where(x => SkillTierOptionTable.IsTierAbility(x.Special)).ToList();
        TestContext.WriteLine($"{DataSets.Name}: {merged.Count} merge tier options");
        Assert.That(merged.Select(x => x.Special).Distinct().OrderBy(x => x), Is.EqualTo(Enumerable.Range(0x4d, 14)),
            "the merge options give every tier");
        Assert.That(merged.All(x => x.FirstMin >= 0 && x.FirstMax > 0 && x.FirstMax <= ushort.MaxValue), Is.True, "levels fit the client's unsigned short");
    }

    [Test]
    [GameData]
    public void TheManagerKeepsTheLastChangedTierPerSkillAndClears()
    {
        var t = Tables();
        var m = new SkillTierOptionManager();
        var totals = new Dictionary<int, int>();
        int Total(int sa) => totals.GetValueOrDefault(sa);

        Assert.That(m.Update(t.SkillTiers, Total, 90), Is.False, "all zero, nothing changed");
        totals[0x4e] = 2;                                                    // tier 2: 10900061 for the group 90
        Assert.That(m.Update(t.SkillTiers, Total, 90), Is.True);
        Assert.That(m.GetSkillLevel(10900061), Is.EqualTo(2));
        Assert.That(m.GetSkillLevel(10100011), Is.EqualTo(0), "the Knight's tier 2 skill is not the player's group");
        Assert.That(m.Update(t.SkillTiers, Total, 90), Is.False, "same totals");

        totals[0x50] = 5;                                                    // tier 4 has 10900061 too: the changed tier wins
        Assert.That(m.Update(t.SkillTiers, Total, 90), Is.True);
        Assert.That(m.GetSkillLevel(10900061), Is.EqualTo(5));
        totals[0x4e] = 3;                                                    // now tier 2 changes again and wins
        Assert.That(m.Update(t.SkillTiers, Total, 90), Is.True);
        Assert.That(m.GetSkillLevel(10900061), Is.EqualTo(3));
        totals[0x4e] = 3; totals[0x50] = 0;                                  // tier 4 drops to 0: its skills get 0
        Assert.That(m.Update(t.SkillTiers, Total, 90), Is.True);
        Assert.That(m.GetSkillLevel(10900061), Is.EqualTo(0));

        totals[0x4d] = 0x1_0004;                                             // the total as an unsigned short
        Assert.That(m.Update(t.SkillTiers, Total, 90), Is.True);
        Assert.That(m.GetSkillLevel(10900031), Is.EqualTo(4));

        m.Clear();
        Assert.That(m.GetSkillLevel(10900031), Is.EqualTo(0));
        Assert.That(m.Update(t.SkillTiers, Total, 90), Is.True, "after Clear every non-zero tier is a change again");
        Assert.That(m.GetSkillLevel(10900031), Is.EqualTo(4));
        Assert.That(m.GetSkillLevel(10900061), Is.EqualTo(3), "tier 2 again");
        Assert.That(m.GetSkillLevel(10900001), Is.EqualTo(0), "tier 3 (0x4f) is 0");
    }

    [Test]
    [GameData]
    public void ThePlayersJobSystemReadsTheTierLevel()
    {
        var t = Tables();
        var model = new UiModel(t);
        model.Player.JobGroup = 10;
        var jobs = JobSystem.ForPlayer(model, null);
        Assert.That(jobs.BonusLevel(10100011), Is.EqualTo(0));
        Assert.That(model.SkillTiers.Update(t.SkillTiers, sa => sa == 0x4e ? 3 : 0, 10), Is.True);
        Assert.That(jobs.BonusLevel(10100011), Is.EqualTo(3), "JobSystemCli::vfunc_5: the tier level of the skill");
        Assert.That(jobs.BonusLevel(10100001), Is.EqualTo(0), "tier 1 is 0");
    }

    static UiModel TooltipModel(int jobGroup)
    {
        var model = new UiModel(Tables()) { HasLocalPlayer = true };
        model.Player.JobGroup = jobGroup;
        foreach (int f in new[] { 0xe7, 8, 0x12, 0x25 }) model.Features.Add(f);   // every job group offered (FUN_1402226b0)
        return model;
    }

    static string Line(GameTables t, int job, uint tier, int value)
    {
        var skills = new List<uint>();
        t.SkillTiers.SkillsOf(tier, job, skills);
        string list = " " + string.Join(", ", skills.Select(t.SkillName));
        return "\n   -" + ClientFormat.Format(t.Common("s_item_opt_sa_skill_levelup_tier_v"), t.JobNameOrEmpty(t.Skills.Jobs.GetSubJob1(job)), list, value);
    }

    [Test]
    [GameData]
    public void TheTooltipTierTextListsEachAllowedJobAndMarksTheOwnOne()
    {
        var t = Tables();
        Assert.That(t.Common("s_item_opt_sa_skill_levelup_tier_v"), Is.Not.Empty);
        Assert.That(t.Common("s_item_opt_sa_skill_levelup_tier_v_active"), Is.Not.Empty);
        var tip = new ItemTooltip(TooltipModel(20), 0);

        string text = tip.SkillTierText(0x4e, 3, null);
        string expected = t.SpecialAbilityName(0x4e);
        foreach (int job in TierJobs.Skip(1))                                // the beginner has no tier skill
        {
            string line = Line(t, job, 2, 3);
            expected += job == 20 ? ClientFormat.Format(t.Common("s_item_opt_sa_skill_levelup_tier_v_active"), line) : line;
        }
        Assert.That(text, Is.EqualTo(expected));
        Assert.That(text.Split('\n'), Has.Length.EqualTo(12), "the name line and 11 job lines");
        Assert.That(tip.SkillTierText(0x4e, 0x1_0003, null), Is.EqualTo(expected), "the value as an unsigned short");

        // the item data's job limit (IsJobAllowed): a Knight-only item gives the Knight's line alone, not the own one
        var knightOnly = new ItemData { Id = 1 };
        knightOnly.JobLimit.Add(10);
        Assert.That(tip.SkillTierText(0x4e, 3, knightOnly), Is.EqualTo(t.SpecialAbilityName(0x4e) + Line(t, 10, 2, 3)));

        // a job group the server does not offer (feature 0x25 off: Striker, 110) is left out
        var noStriker = TooltipModel(20);
        noStriker.Features.Remove(0x25);
        string withoutStriker = new ItemTooltip(noStriker, 0).SkillTierText(0x4e, 3, null);
        Assert.That(withoutStriker, Is.EqualTo(expected.Replace(Line(t, 110, 2, 3), "")));

        var away = TooltipModel(20);
        away.HasLocalPlayer = false;
        Assert.That(new ItemTooltip(away, 0).SkillTierText(0x4e, 3, null), Is.Empty, "no local player");
    }

    [Test]
    [GameData]
    public void AnItemWithATierOptionShowsTheTierTextInItsOptionBlocks()
    {
        var t = Tables();
        var model = TooltipModel(10);
        var e = new EquipItem { Id = 15000001, Uid = 10, Rarity = 4, Amount = 1 };
        e.Options.Special[4][0x4e] = 2;                                      // a merge option, tier 2 (SetItemMerge)
        e.Options.Special[0][0x4f] = 1;                                      // a group 0 option, tier 3 (SetItemStatusOptions)
        var tip = new ItemTooltip(model, 0x200);
        Assert.That(tip.Fill(InventoryController.ToItem(e, t.Items)), Is.True);
        var data = t.Items.Get(15000001);
        int job = data.IsJobAllowed(10) ? 10 : TierJobs.Skip(1).First(data.IsJobAllowed);
        string Lines(uint tier, int v) => job == 10
            ? ClientFormat.Format(t.Common("s_item_opt_sa_skill_levelup_tier_v_active"), Line(t, 10, tier, v)) : Line(t, job, tier, v);

        Assert.That(tip.Data.TryGetValue("itemMerge", out var merge), Is.True, "the merge block (FUN_1409cd5b0)");
        Assert.That((string)merge, Does.Contain(t.SpecialAbilityName(0x4e) + Lines(2, 2)), "the tier lines for the item's jobs");
        Assert.That(tip.Data.TryGetValue("itemStatus", out var status), Is.True, "the option block is not given up (FUN_1409c9170)");
        Assert.That((string)status, Does.Contain(t.SpecialAbilityName(0x4f) + Lines(3, 1)));
    }
}
