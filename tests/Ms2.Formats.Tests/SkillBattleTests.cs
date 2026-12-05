using System.Xml.Linq;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>
/// SkillData m_bBattle: true by default (skilloverlapcompare.cpp:672), read from &lt;basic&gt;&lt;stateAttr battle&gt; by XmlGetAttr
/// (QueryBoolAttribute, :855). StateSkill's entry sets the caster's battle emotion when it is set (stateskill.cpp:431-432), so
/// an npc that casts one shows its battle stance before any sync block says so.
/// </summary>
[DataFixture]
public class SkillBattleTests
{
    static SkillTable Of(params (int Id, string StateAttr)[] skills)
    {
        var t = new SkillTable();
        foreach (var (id, attr) in skills)
            t.Add(id, XElement.Parse($"<skill id=\"{id}\"><basic>{attr}</basic><level value=\"1\"><motion sequenceName=\"Attack_01_A\"/></level></skill>"));
        return t;
    }

    [Test]
    public void ASkillIsABattleSkillUnlessItsStateAttrSaysNot()
    {
        var t = Of((1, ""), (2, "<stateAttr/>"), (3, "<stateAttr battle=\"0\"/>"), (4, "<stateAttr battle=\"false\"/>"),
            (5, "<stateAttr battle=\"1\"/>"), (6, "<stateAttr battle=\"x\"/>"));
        Assert.That(new[] { 1, 2, 3, 4, 5, 6, 7 }.Select(t.Battle), Is.EqualTo(new[] { true, true, false, false, true, true, true }));
        t.Add(3, XElement.Parse("<skill id=\"3\"><basic><stateAttr battle=\"1\"/></basic></skill>"));
        Assert.That(t.Battle(3), Is.True, "a replaced row reads its own flag");
    }

    /// <summary>The npc skills of the data and how many of them are not battle skills: none in either set (KMS 4289 npc skills
    /// with motions, GMS2 2152), so every npc cast with a sequence sets the battle emotion.</summary>
    [Test, GameData]
    public void EveryNpcSkillIsABattleSkill()
    {
        using var packs = new PackSet(DataSets.Dir());
        var npcs = new NpcTable(packs);
        var skills = SkillTable.For(packs);
        var ids = npcs.Rows.SelectMany(r => r.SkillIds).Where(id => skills.MotionCount(id, 1) > 0).ToHashSet();
        int quiet = ids.Count(id => !skills.Battle(id));
        int casters = npcs.Rows.Count(r => r.SkillIds.Any(id => skills.MotionCount(id, 1) > 0 && skills.Battle(id)));
        TestContext.Out.WriteLine($"{DataSets.Name}: {ids.Count} npc skills with motions, {quiet} with stateAttr battle off, {casters} npcs with a battle skill");
        Assert.That(ids.Count, Is.GreaterThan(0), "the data has npc skills");
        Assert.That(quiet, Is.Zero, "npc skills with stateAttr battle off");
    }
}
