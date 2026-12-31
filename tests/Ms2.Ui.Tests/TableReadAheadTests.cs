using Ms2.Formats.Pack;
using Ms2.Formats.Text;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The skills and additional effects one npc brings, read ahead together (SkillTable.Ahead, AdditionalTable.Ahead): one pass
/// over each file that holds some of them, and the rows are those a read of each alone gives. It counts the passes of the process,
/// so nothing runs beside it.</summary>
[DataFixture, NonParallelizable]
public class TableReadAheadTests
{
    [Test]
    [GameData]
    public void ABosssRowsTakeOnePassOverEachFile()
    {
        var dir = DataSets.Dir();
        // tables of their own, no row read yet; the second pair reads each row alone
        PackSet packs = new(dir), other = new(dir);
        GameTables tables = GameTables.Shared(packs, "en"), alone = GameTables.Shared(other, "en");
        SkillTable skills = SkillTable.For(packs), skillsAlone = SkillTable.For(other);
        var boss = new NpcTable(packs).Rows.Where(r => r.IsBoss && r.BuffIds.Length > 0).OrderByDescending(r => r.SkillIds.Distinct().Count()).ThenBy(r => r.Id).First();
        var ids = boss.SkillIds.Distinct().ToArray();
        var buffs = boss.BuffIds.Where(id => id > 0).Distinct().Select(id => (uint)id).ToArray();
        Assert.That(ids, Has.Length.GreaterThan(2));
        Assert.That(buffs, Is.Not.Empty);
        // the tables find their files and rows here, with one row of each read
        skills.MotionCount(1, 1);
        tables.Additional.GetLevel(1, 1);
        skillsAlone.MotionCount(1, 1);
        alone.Additional.GetLevel(1, 1);
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();      // the files' bytes, kept while something holds them

        int before = RowFiles.Passes;
        skills.Ahead(ids);
        tables.Additional.Ahead(buffs);
        int ahead = RowFiles.Passes - before;
        // a skill or effect number's file is its first digits: no more passes than files
        Assert.That(ahead, Is.LessThanOrEqualTo(ids.Select(id => id / 100000).Distinct().Count() + buffs.Select(id => id / 100000).Distinct().Count()));
        foreach (int id in ids) Assert.That(skills.MotionCount(id, 1), Is.EqualTo(skillsAlone.MotionCount(id, 1)), $"skill {id}");
        foreach (uint id in buffs)
        {
            var (a, b) = (tables.Additional.GetLevel(id, 1), alone.Additional.GetLevel(id, 1));
            Assert.That(a == null, Is.EqualTo(b == null), $"effect {id}");
            if (a != null) Assert.That((a.KeepEffect, a.StartEffect, a.Skills.Count(), a.Additionals.Count()), Is.EqualTo((b.KeepEffect, b.StartEffect, b.Skills.Count(), b.Additionals.Count())), $"effect {id}");
        }
        int reads = RowFiles.Passes;
        skills.Ahead(ids);
        tables.Additional.Ahead(buffs);
        foreach (int id in ids) skills.MotionCount(id, 1);
        Assert.That(RowFiles.Passes, Is.EqualTo(reads), "rows that are read are not read ahead again");
        TestContext.Out.WriteLine($"boss {boss.Id}: {ids.Length} skills and {buffs.Length} effects in {ahead} passes");
    }
}
