using Ms2.Formats.Pack;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The skills of another player's job are read by a worker when the first of that job comes into view
/// (<see cref="GameTables.ReadJobAhead"/>): the damage event of their first hit then reads no file.</summary>
[DataFixture]
[NonParallelizable]
public class JobSkillReadAheadTests
{
    /// <summary>The entries one thread reads.</summary>
    sealed class Mine : PackSet.IReadWatch
    {
        readonly int thread = Environment.CurrentManagedThreadId;
        public readonly List<string> Entries = new();
        public void Begin(string archive, string entry) { if (Environment.CurrentManagedThreadId == thread) Entries.Add(entry); }
        public void End() { }
    }

    [TearDown]
    public void NoWatch() => PackSet.Watch = null;

    /// <summary>What the first hits of a job's skills ask.</summary>
    static int Hits(GameTables t, int job)
    {
        int rows = 0;
        foreach (var s in t.Skills.Jobs.GetJobData(job).Skills)
            foreach (uint id in s.SubSkillIds.Prepend(s.SkillId))
            {
                if (t.SkillDamage.Get((int)id, 1, 0, 0) != null) rows++;
                t.Skills.Skills.GetSkillData(id);
            }
        return rows;
    }

    [Test]
    [GameData]
    public void TheFirstHitsOfAJobReadAheadReadNoFile()
    {
        using var packs = new PackSet(DataSets.Dir());
        var t = new GameTables(packs);
        // the own job, as the field's entry reads it
        var jobs = t.Skills.Jobs.AllJobs.Select(j => j.JobGroupId).Where(j => j > 1).ToArray();
        Assert.That(jobs, Has.Length.GreaterThan(5));
        t.PrefetchSkillDamage(jobs[0]).Wait();
        long before = GC.GetTotalMemory(true);

        var seen = new Mine();
        PackSet.Watch = seen;
        // a job not read ahead reads its files on the first hits
        int first = Hits(t, jobs[1]);
        int without = seen.Entries.Count;
        PackSet.Watch = null;

        foreach (int job in jobs.Skip(2)) t.ReadJobAhead(job);
        long after = GC.GetTotalMemory(true);

        seen = new Mine();
        PackSet.Watch = seen;
        int rows = jobs.Skip(2).Sum(j => Hits(t, j));
        PackSet.Watch = null;
        TestContext.WriteLine($"{DataSets.Name}: a job not read ahead read {without} files for {first} rows; {jobs.Length - 1} jobs keep {(after - before) / 1048576.0:F1} MB; {rows} rows");
        Assert.That(rows, Is.GreaterThan(20), "damage rows");
        Assert.That(seen.Entries, Is.Empty, "read on the hit's thread after the read ahead");
        Assert.That(without, Is.Positive, "the reads the worker takes over");
        GC.KeepAlive(t);
    }

    [Test]
    [GameData]
    public void AJobIsReadAheadOnce()
    {
        using var packs = new PackSet(DataSets.Dir());
        var t = new GameTables(packs);
        t.ReadJobAhead(10);
        var seen = new Mine();
        PackSet.Watch = seen;
        t.ReadJobAhead(10);
        t.ReadJobAhead(0);
        Assert.That(seen.Entries, Is.Empty);
    }
}
