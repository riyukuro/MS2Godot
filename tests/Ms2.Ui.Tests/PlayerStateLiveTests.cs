using Ms2.Net.Packets;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The HUD player from the live own character (<see cref="PlayerStateLive"/>).</summary>
public class PlayerStateLiveTests
{
    [Test]
    public void ChosenEntryFillsTheUserFieldsBeforeTheOwnFieldAddUser()
    {
        var p = new PlayerState();
        Assert.That(p.Apply(new MyCharacter()), Is.Empty, "nothing known");
        var chosen = new UserBlock { Name = "Gdcap", Level = 2, JobCode = 40, Job = 400, HpMax = 0 };
        var changed = p.Apply(null, chosen);
        Assert.That((p.Name, p.Level, p.JobGroup, p.SubJob), Is.EqualTo(("Gdcap", 2, 40, 400)));
        Assert.That(changed, Is.EquivalentTo(new[] { StatusEvent.Name, StatusEvent.Level, StatusEvent.Job }), "no HP from a 0 max");
    }

    [Test]
    public void StatsWinOverTheUserBlockAndOnlyChangesAreSent()
    {
        var me = new MyCharacter { User = new UserBlock { Name = "Gdcap", Level = 3, JobCode = 40, Job = 400, HpMax = 100, HpCurrent = 90 } };
        var p = new PlayerState();
        p.Apply(me);
        Assert.That((p.HpCur, p.HpMax), Is.EqualTo((90L, 100L)), "the user block's HP before a Stat");
        me.Stats0[4] = 250; me.Stats2[4] = 240;
        me.Stats0[7] = 100; me.Stats2[7] = 60;
        me.Exp = 1234;
        var changed = p.Apply(me);
        Assert.That(changed, Is.EquivalentTo(new[] { StatusEvent.Hp, StatusEvent.Sp, StatusEvent.Exp }));
        Assert.That((p.HpCur, p.HpMax, p.SpCur, p.SpMax, p.Exp), Is.EqualTo((240L, 250L, 60L, 100L, 1234L)));
        Assert.That(p.Apply(me), Is.Empty);
        me.User.Level = 4;
        Assert.That(p.Apply(me), Is.EqualTo(new[] { StatusEvent.Level }));
    }
    [Test]
    public void TheFishingSkillIsTheOwnBlocks()
    {
        var p = new PlayerState();
        var me = new MyCharacter();
        p.Apply(me, new UserBlock { Name = "a", Mastery = new int[12] });
        me.User = new UserBlock { Name = "a", Mastery = [0, 2990, 5] };
        p.Apply(me);
        Assert.That(p.FishingMastery, Is.EqualTo(2990));
        me.User.Mastery[1] = 3000;
        Assert.That(p.Apply(me), Is.Empty);
        Assert.That(p.FishingMastery, Is.EqualTo(3000));
    }

    [Test]
    public void AHealthAboveTwoToThe31StaysWhole()
    {
        var me = new MyCharacter { User = new UserBlock { Name = "Gdcap", Level = 3, JobCode = 40, Job = 400, HpMax = 5_000_000_000L, HpCurrent = 4_000_000_000L } };
        var p = new PlayerState();
        p.Apply(me);
        Assert.That((p.HpCur, p.HpMax), Is.EqualTo((4_000_000_000L, 5_000_000_000L)), "the user block's pair is long (the own Stat fills it)");
        me.Stats0[4] = 6_000_000_000L; me.Stats2[4] = 5_500_000_000L;
        p.Apply(me);
        Assert.That((p.HpCur, p.HpMax), Is.EqualTo((5_500_000_000L, 6_000_000_000L)));
    }

    [Test]
    public void TheMesoBalanceIsStatusEventEight()
    {
        var me = new MyCharacter { Meso = 12345, User = new UserBlock { Name = "Gdcap" } };   // ServerEnter's balance
        var p = new PlayerState();
        Assert.That(p.Apply(me), Does.Contain(StatusEvent.Meso));
        Assert.That(p.Mesos, Is.EqualTo(12345L));
        Assert.That(p.Apply(me), Is.Empty);
        me.Meso = 46912;
        Assert.That(p.Apply(me), Is.EqualTo(new[] { StatusEvent.Meso }));
    }
}

/// <summary>The own Job packet's job on the HUD player (<see cref="PlayerStateLive.ApplyJob"/>, CSceneStateGame::OnJob).</summary>
[DataFixture]
public class PlayerStateLiveJobTests
{
    /// <summary>Every job group of the data's job table, at both ranks: after a job change the HUD player has the job system's
    /// group and sub job (JobSystem::GetJobGroupID / GetSubJob) and the change sends status event 4 (Job) once.</summary>
    [Test, GameData]
    public void AJobChangeShowsTheNewJobOnTheHudAtOnce()
    {
        var jobs = GameTables.Shared(TestData.Packs(DataSets.Dir()), "en").Skills.Jobs;
        var groups = Enumerable.Range(0, 200).Where(g => jobs.GetJobData(g) is { SubJob1: > 0 }).ToList();
        Assert.That(groups.Count, Is.GreaterThanOrEqualTo(10), "the job table's groups");
        int checkedRows = 0;
        foreach (int g in groups)
            for (int rank = 1; rank <= 2; rank++)
            {
                int sub = jobs.GetJobData(g).GetSubJob(rank);
                if (sub == 0) continue;
                var me = new MyCharacter { User = new UserBlock { Name = "Gdcap", Level = 60, JobCode = 40, Job = 400 } };
                var p = new PlayerState();
                p.Apply(me);
                int raised = 0;
                me.Changed += () => raised++;
                me.ApplyJob(new SkillBook { JobGroup = g, Rank = rank }, jobs);
                var changed = p.Apply(me);
                Assert.That((p.JobGroup, p.SubJob), Is.EqualTo((g, sub)), $"group {g} rank {rank}");
                if (g == 40 && sub == 400)
                    Assert.That((raised, changed.Count), Is.EqualTo((0, 0)), "the same job sends nothing");
                else
                    Assert.That((raised, changed), Is.EqualTo((1, new[] { StatusEvent.Job })), $"group {g} rank {rank}");
                checkedRows++;
            }
        Assert.That(checkedRows, Is.GreaterThan(groups.Count), "both ranks of the groups that have two");
    }

    /// <summary>A group the table has no row for gives job group and sub job 0, as JobSystem's getters do without job data.</summary>
    [Test, GameData]
    public void AGroupWithoutAJobRowGivesNoJob()
    {
        var jobs = GameTables.Shared(TestData.Packs(DataSets.Dir()), "en").Skills.Jobs;
        var me = new MyCharacter { User = new UserBlock { Name = "Gdcap", JobCode = 40, Job = 400 } };
        me.ApplyJob(new SkillBook { JobGroup = 9999, Rank = 1 }, jobs);
        Assert.That((me.User.JobCode, me.User.Job), Is.EqualTo((0, 0)));
    }
}
