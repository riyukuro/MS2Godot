using System.Xml.Linq;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>
/// An npc's skills are (id, level) pairs: CNpcData::LoadXml reads &lt;skill ids&gt; and &lt;skill levels&gt; (npcdata.cpp:1564-1569)
/// and Unk_NpcSkill::GetSkill (@0x1406c8f20, npcdata.cpp:286-293) gives the i-th id with the i-th level, 1 past the levels'
/// end. PreloadNpcData (@0x1410917a0) preloads each pair's skill at that level; the field's effect preload took level 1
/// for every one, so a skill whose level names other effect files than level 1 was not preloaded.
/// </summary>
[DataFixture]
public class NpcSkillLevelTests
{
    static NpcRow Row(string skill) => NpcTable.ParseRow(XElement.Parse(
        $"<npc id=\"99000001\"><environment>{skill}<model kfm=\"x\"/></environment></npc>"), Array.Empty<EffectDummy>());

    [Test]
    public void EachSkillTakesItsLevelAndOnePastTheList()
    {
        var row = Row("<skill ids=\"100,200,300\" levels=\"3,7\"/>");
        Assert.That(row.SkillIds, Is.EqualTo(new[] { 100, 200, 300 }));
        Assert.That(new[] { row.SkillLevel(0), row.SkillLevel(1), row.SkillLevel(2) }, Is.EqualTo(new[] { 3, 7, 1 }));
        var none = Row("<skill ids=\"100\"/>");
        Assert.That(none.SkillLevel(0), Is.EqualTo(1), "no levels: level 1");
    }

    /// <summary>The data's npc skills above level 1, and how many of those name an effect file their level 1 does not.</summary>
    [Test, GameData]
    public void TheDataListsSkillsAboveLevelOne()
    {
        using var packs = new PackSet(DataSets.Dir());
        var npcs = new NpcTable(packs);
        var skills = SkillTable.For(packs);
        int above = 0, other = 0;
        var seen = new HashSet<(int, int)>();
        foreach (var row in npcs.Rows)
            for (int i = 0; i < row.SkillIds.Length; i++)
            {
                int level = row.SkillLevel(i);
                if (level <= 1 || !seen.Add((row.SkillIds[i], level))) continue;
                above++;
                if (!Files(skills, row.SkillIds[i], level).IsSubsetOf(Files(skills, row.SkillIds[i], 1))) other++;
            }
        TestContext.Out.WriteLine($"{DataSets.Name}: {above} npc (skill, level) pairs above level 1, {other} name effect files their level 1 lacks");
        Assert.That(above, Is.GreaterThan(0), "the data lists npc skills above level 1");
    }

    static HashSet<string> Files(SkillTable skills, int id, int level)
    {
        var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0, n = skills.MotionCount(id, level); i < n; i++)
        {
            if (skills.Motion(id, level, i) is not { } mo) continue;
            foreach (var f in new[] { mo.MotionEffect, mo.SplashInvokeEffect, mo.LoopEffect, mo.EndEffect, mo.SplashEndEffect,
                         mo.SplashDurationCastEffect, mo.LoopKeepEffect, mo.LoopEndEffect })
                if (!string.IsNullOrEmpty(f)) files.Add(f);
            if (mo.TagEffects != null) foreach (var f in mo.TagEffects.Values) if (!string.IsNullOrEmpty(f)) files.Add(f);
            foreach (var f in mo.HitEffects) if (!string.IsNullOrEmpty(f)) files.Add(f);
        }
        return files;
    }
}
